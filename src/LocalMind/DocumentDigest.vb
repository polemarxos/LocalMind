Imports System
Imports System.Collections.Generic
Imports System.Linq
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' 📄 Long documents (a book, a long report) that don't fit in what the chat model can read at once: the document is
''' read in parts that fit, notes are taken on each part with the user's request in mind, and the answer is written
''' from the notes of every part, so the end of the document counts as much as its beginning.
''' </summary>
Public Module DocumentDigest

    ' "[Attached document: name]" … "[End of document]", as the chat writes attachments into the message
    Private ReadOnly DocBlock As New Regex("\[Attached document: ([^\]\r\n]+)\]\r?\n([\s\S]*?)\r?\n\[End of document\]", RegexOptions.Compiled)

    ''' <summary>Rough tokens for text: Greek and other non-Latin scripts take more tokens per letter.</summary>
    Public Function EstimateTokens(text As String) As Integer
        If String.IsNullOrEmpty(text) Then Return 0
        Dim nonLatin = text.Count(Function(c) c > ChrW(&H24F) AndAlso Char.IsLetter(c))
        ' (without the model's own count: a careful guess; Greek often takes a token for every one or two letters)
        Dim perToken = If(nonLatin > text.Length * 0.3, 1.0, 3.2)
        Return CInt(Math.Ceiling(text.Length / perToken))
    End Function

    Private Function PayloadTokens(payload As List(Of ChatMessage)) As Integer
        Return payload.Sum(Function(m) EstimateTokens(m.Content) + 8)
    End Function

    ''' <summary>The text in pieces of about <paramref name="size"/> characters, cut at paragraph or sentence ends.</summary>
    Public Function Split(text As String, size As Integer) As List(Of String)
        Dim parts As New List(Of String)()
        Dim pos = 0
        size = Math.Max(1000, size)
        While pos < text.Length
            Dim len = Math.Min(size, text.Length - pos)
            If pos + len < text.Length Then
                ' (end the piece at a paragraph, else a sentence, in its last fifth)
                Dim window = text.Substring(pos, len)
                Dim cut = window.LastIndexOf(vbLf & vbLf, StringComparison.Ordinal)
                If cut < len * 0.8 Then cut = Math.Max(window.LastIndexOf(". ", StringComparison.Ordinal), window.LastIndexOf(vbLf, StringComparison.Ordinal))
                If cut >= len * 0.8 Then len = cut + 1
            End If
            parts.Add(text.Substring(pos, len).Trim())
            pos += len
        End While
        Return parts.Where(Function(p) p <> "").ToList()
    End Function

    ''' <summary>
    ''' Makes the payload fit in <paramref name="contextTokens"/>. Documents attached to earlier messages are left out
    ''' (their notes were used then); a document in the latest message that is too long is read in parts by
    ''' <paramref name="ask"/> (one question to the model, returning its answer) and replaced by the notes of every part.
    ''' Returns True when something was changed.
    ''' </summary>
    Public Async Function FitAsync(payload As List(Of ChatMessage), contextTokens As Integer,
                                   ask As Func(Of String, String, Task(Of String)),
                                   status As Action(Of String), ct As CancellationToken,
                                   Optional countTokens As Func(Of String, Task(Of Integer)) = Nothing) As Task(Of Boolean)
        If payload Is Nothing OrElse payload.Count = 0 Then Return False
        Dim reserve = Math.Max(1536, contextTokens \ 6)            ' room for the answer
        Dim budget = Math.Max(2048, contextTokens - reserve)
        ' (the model's own count when it can give one, else a careful guess)
        Dim total = PayloadTokens(payload)
        Dim joined = String.Join(vbLf, payload.Select(Function(m) m.Content))
        If countTokens IsNot Nothing AndAlso joined.Length <= 800000 Then
            Dim real = Await countTokens(joined)
            If real > 0 Then total = real + payload.Count * 8
        End If
        If total <= budget Then Return False

        Dim lastUser = payload.FindLastIndex(Function(m) m.Role = "user")
        Dim changed = False
        ' 1. documents of earlier messages: not sent again in full
        For i = 0 To payload.Count - 1
            If i = lastUser Then Continue For
            Dim m = payload(i)
            If m.Content Is Nothing OrElse Not DocBlock.IsMatch(m.Content) Then Continue For
            m.Content = DocBlock.Replace(m.Content, Function(x) $"[Attached document: {x.Groups(1).Value} — attached earlier, not repeated here]")
            changed = True
        Next
        If lastUser < 0 OrElse PayloadTokens(payload) <= budget Then Return changed

        ' 2. the latest message's documents, read in parts with the user's request in mind
        Dim msg = payload(lastUser)
        Dim question = DocBlock.Replace(If(msg.Content, ""), "").Trim()
        If question = "" Then question = "Summarize the document."
        Dim docs = DocBlock.Matches(msg.Content).Cast(Of Match)().ToList()
        If docs.Count = 0 Then Return changed
        ' (what the rest of the conversation already takes, then the room left for one part plus the instructions)
        Dim others = PayloadTokens(payload) - docs.Sum(Function(d) EstimateTokens(d.Value))
        Dim noteTokens = Math.Min(1200, Math.Max(400, contextTokens \ 12))
        Dim partTokens = Math.Max(1000, contextTokens - noteTokens - 900)
        Dim result = msg.Content
        For Each d In docs
            Dim name = d.Groups(1).Value
            Dim text = d.Groups(2).Value
            ' (letters per token for this document: measured by the model's own count on a few samples, the
            '  worst one used; a careful guess without it)
            Dim perToken = text.Length / Math.Max(1.0, EstimateTokens(text))
            If countTokens IsNot Nothing Then
                Dim measured As New List(Of Double)()
                For Each at In {0.0, 0.45, 0.85}
                    Dim start = CInt(Math.Min(Math.Max(0, text.Length - 1), text.Length * at))
                    Dim sample = text.Substring(start, Math.Min(12000, text.Length - start))
                    If sample.Length < 500 Then Continue For
                    Dim n = Await countTokens(sample)
                    If n > 0 Then measured.Add(sample.Length / n)
                Next
                If measured.Count > 0 Then perToken = measured.Min()
            End If
            Dim parts = Split(text, CInt(partTokens * perToken * 0.85))
            Dim notes As New List(Of String)()
            Dim p = 0
            While p < parts.Count
                ct.ThrowIfCancellationRequested()
                status?.Invoke(String.Format(Localizer.T("📄 Reading the document: part {0}/{1}…"), p + 1, parts.Count))
                Dim answer As String = Nothing
                Dim tooBig = False
                Try
                    answer = Await ask("You read one part of a long document and take notes that will be used later to answer the user's request about the whole document. " &
                                       "Write the notes in the language of the document. Notes only, no introduction.",
                                       $"Document: {name}, part {p + 1} of {parts.Count}." & vbLf & vbLf &
                                       "The user's request about the whole document:" & vbLf & question & vbLf & vbLf &
                                       "Write notes on this part that serve that request: the main points and events in order, names, places, numbers. " &
                                       "If this part contains anything that answers the request directly, copy those sentences word for word, starting the line with ANSWER:. " &
                                       "Keep the notes short." & vbLf & vbLf & "--- Part " & (p + 1) & " ---" & vbLf & parts(p))
                Catch ex As Exception When Not ct.IsCancellationRequested AndAlso parts(p).Length > 2000 AndAlso
                                           Regex.IsMatch(ex.Message, "context|exceed|too long|too many tokens|n_ctx|prompt is too", RegexOptions.IgnoreCase)
                    tooBig = True       ' (still too big for the model: this part is read as two halves)
                End Try
                If tooBig Then
                    Dim halves = Split(parts(p), parts(p).Length \ 2 + 1)
                    parts.RemoveAt(p)
                    parts.InsertRange(p, halves)
                    Continue While
                End If
                notes.Add($"(Part {p + 1}/{parts.Count}) " & If(answer, "").Trim())
                p += 1
            End While
            ' 3. notes that are still too long together: combined in groups until they fit
            Dim room = Math.Max(1500, budget - others - 300)
            Dim round = 0
            While EstimateTokens(String.Join(vbLf & vbLf, notes)) > room AndAlso notes.Count > 1 AndAlso round < 4
                round += 1
                Dim groups As New List(Of String)()
                Dim cur As New List(Of String)()
                For Each n In notes
                    If cur.Count > 0 AndAlso EstimateTokens(String.Join(vbLf & vbLf, cur) & n) > partTokens Then
                        groups.Add(String.Join(vbLf & vbLf, cur))
                        cur.Clear()
                    End If
                    cur.Add(n)
                Next
                If cur.Count > 0 Then groups.Add(String.Join(vbLf & vbLf, cur))
                If groups.Count = notes.Count Then Exit While      ' (nothing more to combine)
                Dim combined As New List(Of String)()
                For g = 0 To groups.Count - 1
                    ct.ThrowIfCancellationRequested()
                    status?.Invoke(String.Format(Localizer.T("📄 Putting the notes together: {0}/{1}…"), g + 1, groups.Count))
                    Dim merged = Await ask("You combine notes taken from consecutive parts of a long document into one shorter set of notes. Keep the order, names and numbers. " &
                                           "Copy every line that starts with ANSWER: word for word.",
                                           "The user's request about the whole document:" & vbLf & question & vbLf & vbLf & groups(g))
                    ' (the passages that answer the request survive even if the model left them out)
                    For Each line In groups(g).Split({vbCr, vbLf}, StringSplitOptions.RemoveEmptyEntries).Where(Function(l) l.TrimStart().StartsWith("ANSWER:", StringComparison.OrdinalIgnoreCase))
                        If Not merged.Contains(line.Trim()) Then merged &= vbLf & line.Trim()
                    Next
                    combined.Add(merged)
                Next
                notes = combined
            End While
            Dim block = $"[Attached document: {name} — it is long, so here are notes taken from all of it, in order]" & vbLf &
                        String.Join(vbLf & vbLf, notes) & vbLf & "[End of document]"
            result = result.Replace(d.Value, block)
        Next
        msg.Content = result
        Return True
    End Function
End Module
