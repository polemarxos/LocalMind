Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.IO.Compression
Imports System.Linq
Imports System.Text
Imports System.Text.RegularExpressions

''' <summary>
''' 🖼🖼 Many pictures, one instruction: pictures attached together (or in a ZIP, or a folder) and "remove the
''' background from all of them" / "make them black and white". Which request is a batch, reading the pictures out of
''' a ZIP or folder, and the ZIP of the results.
''' </summary>
Public Module BatchPictures
    ''' <summary>The most pictures taken from one ZIP or folder.</summary>
    Public Const MaxPictures As Integer = 300
    ''' <summary>Pictures bigger than this are skipped (a ZIP entry, or a file in a folder).</summary>
    Public Const MaxPictureBytes As Long = 60L * 1024 * 1024

    Public Enum BatchKind
        None
        ''' <summary>✂ background removed (BiRefNet, see-through PNG)</summary>
        Cutout
        ''' <summary>✏ changed by the picture edit model, the same instruction for each</summary>
        Edit
        ''' <summary>🩹 restored (scratches, faces, tones, colours) by PastTint's steps</summary>
        Restore
    End Enum

    ''' <summary>Where the pictures of a batch are kept (temporary; old ones are cleaned up).</summary>
    Public ReadOnly Property Root As String
        Get
            Return Path.Combine(Path.GetTempPath(), "LocalMind-batch")
        End Get
    End Property

    ' (the words are matched without accents and in lower case: "Αφαίρεσε" = "αφαιρεσε", final ς = σ)
    Private ReadOnly CutoutWords As New Regex(
        "\b(remove|delete|erase|cut|strip|drop|lose|clear)\b[^.!?\n]{0,30}\bbackgrounds?\b|" &
        "\bget rid of\b[^.!?\n]{0,30}\bbackgrounds?\b|\btake (out|off|away)\b[^.!?\n]{0,30}\bbackgrounds?\b|" &
        "\bbackgrounds?\b[^.!?\n]{0,15}\b(removed|removal|transparent|gone|off)\b|" &
        "\bcut ?outs?\b|\btransparent (background|png)s?\b|\bno backgrounds?\b|\bwithout (a |the |any )?backgrounds?\b|" &
        "\bisolate (the )?(subject|object|person|people|product|item)s?\b|" &
        "(αφαιρ|βγαλ|βγαζ|σβησ|σβην|διωξ|διωχν|κοψ|ξεκοψ|ξεκολλ|καθαρισ)\w*[^.!?\n]{0,30}φοντ|" &
        "φοντ\w*[^.!?\n]{0,15}(διαφαν|αφαιρ)|χωρισ\s+(το\s+)?φοντο|διαφαν\w*\s+φοντ|αφαιρεση\s+(του\s+)?φοντου",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ' A new background in its place ("…and put them on a beach", "white background"): the edit model makes it.
    Private ReadOnly ReplaceWords As New Regex(
        "\b(change|replace|swap|switch)\b[^.!?\n]{0,30}\bbackgrounds?\b|\b(new|different|another|other)\s+backgrounds?\b|" &
        "\bbackgrounds?\s+(to|with|into|of|that|showing)\b|" &
        "\b(white|black|blue|red|green|grey|gray|yellow|pink|purple|orange|solid|plain|blurred|blurry|studio|beach|sky|city|forest)\s+backgrounds?\b|" &
        "\bbackgrounds?\s+(white|black|blue|red|green|grey|gray|blurred|blurry)\b|" &
        "\b(put|place|set)\b[^.!?\n]{0,30}\b(on|in|onto|into|in front of)\s+(a|an|the)\b|" &
        "(αλλαξ|αλλαζ|αντικαταστ|αντικατεστ)\w*[^.!?\n]{0,30}φοντ|" &
        "(^|[^\p{L}])(βαλ|βαζ|τοποθετ)\w*['’]?\s+[^.!?\n]{0,30}(φοντ|σε\s|στην?\s|στο\s|μπροστα)|" &
        "φοντ\w*\s+(σε|με)\s|(νεο|αλλο|διαφορετικο|λευκο|ασπρο|μαυρο|μπλε|κοκκινο|πρασινο|γκρι|κιτρινο|θολο)\s+φοντο",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ' Asking for a change to the pictures
    Private ReadOnly EditWords As New Regex(
        "\b(edit|make|turn|change|convert|apply|add|remove|replace|put|fix|restore|colou?ri[sz]e|enhance|retouch|brighten|darken|" &
        "sharpen|blur|stylize|transform|give|dress|paint|repaint|recolou?r|delete|erase|cut|swap|redo|clean)\b|" &
        "(^|[^\p{L}])(καν|κανε|καντ|μετατρεψ|μετετρεψ|αλλαξ|αλλαζ|βαλ|βαζ|προσθεσ|αφαιρ|βγαλ|βγαζ|διορθωσ|επεξεργ|φτιαξ|χρωματισ|" &
        "αποκαταστ|επιδιορθ|φωτισ|σκουρ|θολωσ|δωσ|ντυσ|ζωγραφισ|σβησ|ξεκοψ|κοψ|γυρισ)",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ' Not one change per picture: the pictures together (one picture or video from all), or a question about them
    Private ReadOnly NotEach As New Regex(
        "\b(video|videos|animate|animation|movie|clip|combine|merge|blend|collage|montage|together|into one|in one (picture|image|photo)|" &
        "compare|comparison|which (one|of)|difference|differences|describe|what is|what's|who is|read the)\b|" &
        "βιντεο|κινουμεν|κινηση|ζωντανεψ|συνδυασ|ενωσ|ενωσε|ενων|κολαζ|μαζι\s+σε\s+μια|σε\s+μια\s+(εικονα|φωτο)|" &
        "συγκριν|συγκρισ|ποια\s+(απο|ειναι)|διαφορ(α|εσ)\b|περιγραψ|τι\s+(δειχν|ειναι|βλεπ)|διαβασ",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ' Typing slips of "background" (backround, backgound, bakground, back ground, bg) read as "background"
    Private ReadOnly BackgroundSlips As New Regex("\bba?c?k\s?(?:gr?|r)[aeiou]{0,2}n?d?(s?)\b|\bbg(s?)\b", RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ''' <summary>Lower case, without accents, final ς as σ (so Greek words match however they are typed).</summary>
    Public Function Plain(text As String) As String
        Dim d = If(text, "").ToLowerInvariant().Normalize(NormalizationForm.FormD)
        Dim sb As New StringBuilder(d.Length)
        For Each c In d
            If CharUnicodeInfo.GetUnicodeCategory(c) <> UnicodeCategory.NonSpacingMark Then sb.Append(If(c = "ς"c, "σ"c, c))
        Next
        Return sb.ToString().Normalize(NormalizationForm.FormC)
    End Function

    ''' <summary>
    ''' What the message asks of its pictures: the same change to each (✂ background removal or ✏ an edit), or None
    ''' (a normal answer: one picture, a question about them, a video or one picture made from them all).
    ''' Pictures from a ZIP or folder count as "all of them" with fewer words.
    ''' </summary>
    Public Function KindOf(text As String, pictureCount As Integer, fromArchive As Boolean, Optional pictureMode As Boolean = False) As BatchKind
        If pictureCount < 1 Then Return BatchKind.None
        Dim t = Words(text)
        If t.Trim().Length = 0 OrElse NotEach.IsMatch(t) Then Return BatchKind.None
        Dim cut = CutoutWords.IsMatch(t)
        ' (✂ even for one picture: the background model, never the edit model, removes a background)
        If cut AndAlso Not ReplaceWords.IsMatch(t) Then Return BatchKind.Cutout
        ' (🩹 "fix my old photo", "χρωμάτισέ την": PastTint's restoration, for one picture too)
        If RestoreTools.AsksRestore(text) Then Return BatchKind.Restore
        If pictureCount < 2 AndAlso Not fromArchive Then Return BatchKind.None
        ' (🖼 picture mode is on: whatever is written is the change, "cyberpunk style" too)
        If cut OrElse EditWords.IsMatch(t) OrElse pictureMode Then Return BatchKind.Edit
        Return BatchKind.None
    End Function

    ''' <summary>The text as the patterns read it: plain (no accents, lower case) with slips of "background" fixed.</summary>
    Public Function Words(text As String) As String
        Return BackgroundSlips.Replace(Plain(text), "background$1$2")
    End Function

    '''
    ''' Does the text ask only to remove the background (a see-through cutout, no new background in its place)?
    ''' Then the background model does it, also for a picture made earlier in the chat.
    '''
    Public Function AsksCutout(text As String) As Boolean
        Dim t = Words(text)
        Return CutoutWords.IsMatch(t) AndAlso Not ReplaceWords.IsMatch(t)
    End Function

    ''' <summary>The words the user typed (without the "[Attached …]" blocks added after them).</summary>
    Public Function TypedText(content As String) As String
        Dim c = If(content, "")
        Dim i = c.IndexOf(vbCrLf & vbCrLf & "[", StringComparison.Ordinal)
        Return If(i >= 0, c.Substring(0, i), c).Trim()
    End Function

    ''' <summary>A new, empty folder for one batch's pictures (folders older than 7 days are removed first).</summary>
    Public Function NewFolder() As String
        CleanOld(TimeSpan.FromDays(7))
        Dim d = Path.Combine(Root, DateTime.Now.ToString("yyyyMMdd-HHmmss") & "-" & Guid.NewGuid().ToString("N").Substring(0, 6))
        Directory.CreateDirectory(d)
        Return d
    End Function

    Public Sub CleanOld(age As TimeSpan)
        Try
            If Not Directory.Exists(Root) Then Return
            For Each d In Directory.GetDirectories(Root)
                Try
                    If DateTime.Now - Directory.GetCreationTime(d) > age Then Directory.Delete(d, True)
                Catch
                End Try
            Next
        Catch
        End Try
    End Sub

    ''' <summary>Is this a ZIP with at least one picture in it?</summary>
    Public Function ZipHasPictures(zipPath As String) As Boolean
        If Not String.Equals(Path.GetExtension(If(zipPath, "")), ".zip", StringComparison.OrdinalIgnoreCase) OrElse Not File.Exists(zipPath) Then Return False
        Try
            Using z = ZipFile.OpenRead(zipPath)
                Return z.Entries.Any(Function(e) IsPictureEntry(e.FullName) AndAlso e.Length > 0)
            End Using
        Catch
            Return False
        End Try
    End Function

    ''' <summary>Does this folder (or a folder inside it) hold a picture?</summary>
    Public Function FolderHasPictures(folder As String) As Boolean
        Try
            Return Directory.Exists(folder) AndAlso PicturesIn(folder).Any()
        Catch
            Return False
        End Try
    End Function

    Private Function IsPictureEntry(name As String) As Boolean
        Dim n = name.Replace("\"c, "/"c)
        If n.EndsWith("/") Then Return False
        ' (macOS adds "__MACOSX/._photo.jpg" copies, and hidden files start with a dot)
        If n.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase) OrElse n.Contains("/__MACOSX/") Then Return False
        Dim f = n.Substring(n.LastIndexOf("/"c) + 1)
        If f.StartsWith(".") Then Return False
        Return ImageTools.IsPicture(f) AndAlso Not f.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)
    End Function

    Private Function PicturesIn(folder As String) As IEnumerable(Of String)
        Return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).
               Where(Function(f) IsPictureEntry(Path.GetRelativePath(folder, f))).
               OrderBy(Function(f) f, StringComparer.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' The pictures of a ZIP or a folder, copied into <paramref name="intoFolder"/> with their own names (made unique;
    ''' a ZIP's folders are not recreated, so no entry can land outside it). At most <see cref="MaxPictures"/>;
    ''' other files, and pictures over <see cref="MaxPictureBytes"/>, are left out and counted in Skipped.
    ''' </summary>
    Public Function CopyPictures(zipOrFolder As String, intoFolder As String) As (Files As List(Of String), Skipped As Integer)
        Directory.CreateDirectory(intoFolder)
        Dim files As New List(Of String)()
        Dim skipped = 0
        Dim used As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        If Directory.Exists(zipOrFolder) Then
            For Each f In Directory.EnumerateFiles(zipOrFolder, "*", SearchOption.AllDirectories).OrderBy(Function(x) x, StringComparer.OrdinalIgnoreCase)
                If Not IsPictureEntry(Path.GetRelativePath(zipOrFolder, f)) Then skipped += 1 : Continue For
                If files.Count >= MaxPictures OrElse New FileInfo(f).Length > MaxPictureBytes Then skipped += 1 : Continue For
                Dim target = Path.Combine(intoFolder, UniqueName(Path.GetFileName(f), used))
                File.Copy(f, target, True)
                files.Add(target)
            Next
        Else
            Using z = ZipFile.OpenRead(zipOrFolder)
                For Each e In z.Entries.OrderBy(Function(x) x.FullName, StringComparer.OrdinalIgnoreCase)
                    If e.FullName.EndsWith("/") OrElse e.FullName.EndsWith("\") Then Continue For
                    If Not IsPictureEntry(e.FullName) OrElse e.Length = 0 Then skipped += 1 : Continue For
                    If files.Count >= MaxPictures OrElse e.Length > MaxPictureBytes Then skipped += 1 : Continue For
                    ' (only the file name: "../../x.png" or "C:\x.png" in a ZIP can't write elsewhere)
                    Dim name = e.FullName.Replace("\"c, "/"c)
                    name = name.Substring(name.LastIndexOf("/"c) + 1)
                    Dim target = Path.Combine(intoFolder, UniqueName(name, used))
                    e.ExtractToFile(target, True)
                    files.Add(target)
                Next
            End Using
        End If
        Return (files, skipped)
    End Function

    ''' <summary>A safe file name, unique among <paramref name="used"/> ("photo.jpg", "photo (2).jpg"…).</summary>
    Public Function UniqueName(name As String, used As HashSet(Of String)) As String
        ' (the characters Windows doesn't allow in a name, on every system: the ZIP is opened on Windows)
        Dim clean = String.Concat(If(name, "").Select(Function(c) If(c < " "c OrElse "<>:""/\|?*".Contains(c), "_"c, c))).Trim().TrimStart("."c)
        If clean.Length = 0 Then clean = "picture.png"
        Dim stem = Path.GetFileNameWithoutExtension(clean), ext = Path.GetExtension(clean)
        If stem.Length > 80 Then stem = stem.Substring(0, 80)
        Dim candidate = stem & ext
        Dim n = 2
        While Not used.Add(candidate)
            candidate = $"{stem} ({n}){ext}"
            n += 1
        End While
        Return candidate
    End Function

    ''' <summary>
    ''' The results in one ZIP in <paramref name="folder"/>, each named after its picture ("beach.jpg" →
    ''' "beach-cutout.png"). Returns the ZIP's path (Nothing when there is nothing to put in it).
    ''' </summary>
    Public Function SaveResultsZip(results As IEnumerable(Of (Source As String, Made As String)), suffix As String, folder As String) As String
        Dim list = results.Where(Function(r) Not String.IsNullOrEmpty(r.Made) AndAlso File.Exists(r.Made)).ToList()
        If list.Count = 0 Then Return Nothing
        Directory.CreateDirectory(folder)
        Dim zipPath = Path.Combine(folder, $"{DateTime.Now:yyyyMMdd-HHmmss}-{suffix}-{list.Count}.zip")
        Dim n = 2
        While File.Exists(zipPath)
            zipPath = Path.Combine(folder, $"{DateTime.Now:yyyyMMdd-HHmmss}-{suffix}-{list.Count}-{n}.zip")
            n += 1
        End While
        Dim used As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim tmp = zipPath & ".part"
        Using z = ZipFile.Open(tmp, ZipArchiveMode.Create)
            For Each r In list
                Dim name = UniqueName(Path.GetFileNameWithoutExtension(r.Source) & "-" & suffix & Path.GetExtension(r.Made), used)
                ' (pictures are compressed already)
                z.CreateEntryFromFile(r.Made, name, CompressionLevel.NoCompression)
            Next
        End Using
        File.Move(tmp, zipPath, True)
        Return zipPath
    End Function

    ''' <summary>"about 3 min left" from the time the pictures so far took.</summary>
    Public Function TimeLeft(done As Integer, total As Integer, elapsed As TimeSpan) As String
        If done <= 0 OrElse done >= total Then Return ""
        Dim left = TimeSpan.FromTicks((elapsed.Ticks \ done) * (total - done))
        If left.TotalSeconds < 60 Then Return String.Format(Localizer.T("~{0} s left"), Math.Max(5, CInt(Math.Ceiling(left.TotalSeconds / 5) * 5)))
        Return String.Format(Localizer.T("~{0} min left"), CInt(Math.Ceiling(left.TotalMinutes)))
    End Function
    ''' <summary>The last picture shown in these answers (made earlier in the chat) that is still on disk, or Nothing.</summary>
    Public Function LastPicture(answers As IEnumerable(Of String), outputFolder As String) As String
        For Each md In answers.Reverse()
            Dim found = Regex.Matches(If(md, ""), "!\[[^\]]*\]\(https://outputs\.localmind/([^)\s]+)\)").Cast(Of Match)().Reverse()
            For Each mm In found
                Dim f = Path.Combine(outputFolder, Path.GetFileName(Uri.UnescapeDataString(mm.Groups(1).Value)))
                If File.Exists(f) AndAlso ImageTools.IsPicture(f) Then Return f
            Next
        Next
        Return Nothing
    End Function

    ''' <summary>The picture a "make a picture" answer shows (Nothing when it shows none).</summary>
    Public Function MadeFile(md As String, outputFolder As String) As String
        Dim mm = Regex.Match(If(md, ""), "\]\(https://outputs\.localmind/([^)\s]+)\)")
        If Not mm.Success Then Return Nothing
        Dim f = Path.Combine(outputFolder, Path.GetFileName(Uri.UnescapeDataString(mm.Groups(1).Value)))
        Return If(File.Exists(f), f, Nothing)
    End Function

    ''' <summary>The answer: a line saying what was done, the pictures side by side, and the ZIP of them all.</summary>
    Public Function Answer(kind As BatchKind, total As Integer, results As List(Of (Source As String, Made As String)), zipFile As String,
                                          failures As List(Of String), prompt As String, took As TimeSpan, final As Boolean) As String
        Dim sb As New StringBuilder()
        Dim tookText = If(took.TotalSeconds < 60, $"{took.TotalSeconds:0} s", $"{CInt(Math.Floor(took.TotalMinutes))} min {took.Seconds} s")
        Dim cutout = kind = BatchKind.Cutout
        sb.Append("**").Append(If(cutout, "✂ " & Localizer.T("Background removed"), If(kind = BatchKind.Restore, "🩹 " & Localizer.T("Photo restored"), "✏ " & Localizer.T("Pictures changed")))).
           Append(If(total > 1, $" · {results.Count}/{total}", "")).Append("**").Append(If(final, " · " & tookText, ""))
        If kind = BatchKind.Edit AndAlso Not String.IsNullOrWhiteSpace(prompt) Then sb.AppendLine().AppendLine().Append("> ").Append(prompt.Replace(vbCr, " ").Replace(vbLf, " "))
        If results.Count > 0 Then
            ' (one picture per line, no empty line between: shown side by side)
            sb.AppendLine().AppendLine()
            sb.Append(String.Join(vbLf, results.Select(Function(r) $"![{ChatAgent.EscapeAlt(Path.GetFileName(r.Source))}](https://outputs.localmind/{Uri.EscapeDataString(Path.GetFileName(r.Made))})")))
        End If
        If zipFile IsNot Nothing Then
            sb.AppendLine().AppendLine().Append($"[📦 {Localizer.T("Save all as ZIP")} ({results.Count})](https://action.localmind/savezip?f={Uri.EscapeDataString(Path.GetFileName(zipFile))})")
        End If
        If failures.Count > 0 Then
            sb.AppendLine().AppendLine().Append("⚠ ").Append(Localizer.T("Not done:"))
            For Each f In failures
                sb.AppendLine().Append("- ").Append(f)
            Next
        End If
        Return sb.ToString()
    End Function

End Module
