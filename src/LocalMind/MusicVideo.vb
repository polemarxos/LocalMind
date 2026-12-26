Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports Newtonsoft.Json.Linq

''' <summary>
''' 🎬🎵 A music video for a song: the song is listened to (tempo and beats, loud and quiet parts, the words with
''' whisper), the chat model writes a short story about it in scenes that change on the beat, the user's pictures
''' give its heroes and places, every scene is a picture made into a short clip, and the clips are cut to the
''' music and put under the song. Here: the parts that need no engine (tested); MainForm.MusicVideo runs it.
''' </summary>
Public Module MusicVideo
    ''' <summary>About how long one scene is on screen (one clip of the video model, slowed a little when needed).</summary>
    Public Const SceneSeconds As Double = 7
    Public Const MostScenes As Integer = 40

    ' (all matched on BatchPictures.Words: lower case, no accents, final ς = σ)
    Private ReadOnly MusicVideoWords As New Regex(
        "\bmusic\s*video|\bvideo\s*clip|\bvideoclip|\b(video|clip|film)\s+(for|of|to|from|with)\s+(this|the|my|that)\s+(song|track|music|tune)|" &
        "μουσικο\s+βιντεο|βιντεο\s*κλιπ|βιντεοκλιπ|μουσικο\s+κλιπ|" &
        "(βιντεο|κλιπ|ταινια|ταινιουλα)\s+(για|με|στο|απο|πανω\s+στο)\s+(το\s+|αυτο\s+το\s+|αυτη\s+τη\s+|τη\s+)?(τραγουδι|κομματι|μουσικη)",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)
    Private ReadOnly AutoWords As New Regex(
        "\bautomatic\w*|\bdon'?t ask|\bwithout asking|\bjust (make|do) it\b|αυτοματα|χωρισ\s+(να\s+)?(με\s+)?ρωτ|μη(ν)?\s+(με\s+)?ρωτα",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)
    Private ReadOnly ReviewWords As New Regex(
        "\bshow me (the story|the scenes|the script|first)|\blet me (see|check|approve)|\bask me\b|δειξε\s+μου\s+(πρωτα|την\s+ιστορια|τισ\s+σκηνεσ|το\s+σεναριο)|ρωτα\s+με|να\s+(το\s+)?εγκρινω",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)
    Private ReadOnly LyricsWords As New Regex("\b(with|show|add)\s+(the\s+)?(lyrics|words|subtitles)\b|\bkaraoke\b|με\s+(τουσ\s+)?(στιχουσ|υποτιτλουσ)|στιχοι\s+στην\s+οθονη",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)
    Private ReadOnly VerticalWords As New Regex("\bvertical|\bportrait\b|9\s*:\s*16|\btik\s*tok|\breels?\b|\bshorts\b|\bstories\b|καθετ|για\s+κινητο", RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    Public Function AsksMusicVideo(text As String) As Boolean
        Return MusicVideoWords.IsMatch(BatchPictures.Words(text))
    End Function

    ''' <summary>"automatically": no questions. "show me the story first": the story to check. Neither: the user chooses.</summary>
    Public Function WantsAutomatic(text As String) As Boolean
        Dim t = BatchPictures.Words(text)
        Return AutoWords.IsMatch(t) AndAlso Not ReviewWords.IsMatch(t)
    End Function

    Public Function WantsReview(text As String) As Boolean
        Return ReviewWords.IsMatch(BatchPictures.Words(text))
    End Function

    Public Function WantsLyrics(text As String) As Boolean
        Return LyricsWords.IsMatch(BatchPictures.Words(text))
    End Function

    Public Function WantsVertical(text As String) As Boolean
        Return VerticalWords.IsMatch(BatchPictures.Words(text))
    End Function

    ''' <summary>The last song in the chat: a sound file attached, else one LocalMind made (its link in an answer).</summary>
    Public Function LastSong(messages As IList(Of ChatMessage), outputFolder As String) As String
        For i = messages.Count - 1 To 0 Step -1
            Dim m = messages(i)
            If m.AudioFiles IsNot Nothing Then
                Dim a = m.AudioFiles.LastOrDefault(AddressOf File.Exists)
                If a IsNot Nothing Then Return a
            End If
            If m.Role = "assistant" AndAlso Not String.IsNullOrEmpty(m.Content) Then
                For Each x As Match In Regex.Matches(m.Content, "https://outputs\.localmind/([^)\s""]+\.(?:wav|mp3|flac|ogg|m4a|opus))", RegexOptions.IgnoreCase).Cast(Of Match)().Reverse()
                    Dim f = Path.Combine(outputFolder, Uri.UnescapeDataString(x.Groups(1).Value))
                    If File.Exists(f) Then Return f
                Next
            End If
        Next
        Return Nothing
    End Function

    '──────────────── listening: tempo, beats, loudness ────────────────
    Public Class SongShape
        Public Property Seconds As Double
        Public Property Bpm As Double
        Public Property Beats As New List(Of Double)()
        ''' <summary>Loudness of each second, 0 (quietest) to 1 (loudest).</summary>
        Public Property Energy As New List(Of Double)()
    End Class

    ''' <summary>
    ''' Tempo and beats from mono 16-bit samples: an onset curve (rises in loudness), its autocorrelation for the tempo
    ''' (70–180 BPM, about 120 preferred), the strongest phase for the beats.
    ''' </summary>
    Public Function Analyze(samples As Short(), rate As Integer) As SongShape
        Dim shape As New SongShape With {.Seconds = samples.Length / CDbl(Math.Max(1, rate))}
        Const Hop As Integer = 256
        Dim frames = samples.Length \ Hop
        If frames < 8 Then Return shape
        Dim fps = rate / CDbl(Hop)
        Dim logE(frames - 1) As Double
        For k = 0 To frames - 1
            Dim s = 0.0
            For i = k * Hop To Math.Min(samples.Length - 1, k * Hop + Hop * 2 - 1)
                Dim v = samples(i) / 32768.0
                s += v * v
            Next
            logE(k) = Math.Log(1 + 1000 * s)
        Next
        Dim onset(frames - 1) As Double
        For k = 1 To frames - 1
            onset(k) = Math.Max(0, logE(k) - logE(k - 1))
        Next
        ' tempo: the lag with the strongest self-likeness, weighted towards 120 BPM
        Dim acAt = Function(bpm As Double) As Double
                       Dim lag = 60 * fps / bpm
                       Dim l0 = CInt(Math.Floor(lag)), f = lag - l0
                       Dim ac = 0.0
                       For k = l0 + 1 To frames - 1
                           ac += onset(k) * (onset(k - l0) * (1 - f) + onset(k - l0 - 1) * f)
                       Next
                       Return ac
                   End Function
        Dim best = 0.0, bestBpm = 0.0
        For bpm = 70.0 To 180.0 Step 0.5
            Dim w = Math.Exp(-0.5 * (Math.Log(bpm / 120.0, 2) / 0.9) ^ 2)
            Dim ac = acAt(bpm)
            If ac * w > best Then best = ac * w : bestBpm = bpm
        Next
        If bestBpm <= 0 Then Return shape
        ' (strong and weak beats in turn look like half the tempo: twice as fast when that also fits well)
        If bestBpm * 2 <= 190 Then
            Dim slow = acAt(bestBpm), dbl = Enumerable.Range(-4, 9).Max(Function(d) acAt(bestBpm * 2 + d * 0.5))
            If slow > 0 AndAlso dbl / slow > 0.4 Then bestBpm *= 2
        End If
        Dim bestLag = 60 * fps / bestBpm
        ' beats: the tempo made exact (±3 BPM) and the phase on which the onsets fall most
        Dim coarse = 60 * fps / bestLag
        Dim bestPhase = 0.0, bestSum = -1.0
        For bpm = coarse - 3 To coarse + 3 Step 0.1
            Dim lag = 60 * fps / bpm
            For ph = 0.0 To lag Step 0.5
                Dim s = 0.0, n = 0
                Dim t = ph
                While t < frames
                    s += onset(CInt(Math.Min(frames - 1, Math.Round(t))))
                    n += 1
                    t += lag
                End While
                s /= Math.Max(1, n)
                If s > bestSum Then bestSum = s : bestPhase = ph : bestLag = lag
            Next
        Next
        shape.Bpm = Math.Round(60 * fps / bestLag, 1)
        Dim b = bestPhase
        While b < frames
            shape.Beats.Add(Math.Round(b / fps, 3))
            b += bestLag
        End While
        ' loudness per second
        Dim perSec As New List(Of Double)()
        For sec = 0 To CInt(Math.Ceiling(shape.Seconds)) - 1
            Dim a = CInt(sec * fps), z = Math.Min(frames, CInt((sec + 1) * fps))
            perSec.Add(If(z > a, Enumerable.Range(a, z - a).Average(Function(k) logE(k)), 0))
        Next
        Dim lo = If(perSec.Count > 0, perSec.Min(), 0), hi = If(perSec.Count > 0, perSec.Max(), 1)
        shape.Energy = perSec.Select(Function(v) If(hi > lo, (v - lo) / (hi - lo), 0.5)).ToList()
        Return shape
    End Function

    ''' <summary>Reads a raw mono 16-bit little-endian file (what ffmpeg writes with -f s16le).</summary>
    Public Function ReadPcm(file As String) As Short()
        Dim bytes = IO.File.ReadAllBytes(file)
        Dim n = bytes.Length \ 2
        Dim s(n - 1) As Short
        Buffer.BlockCopy(bytes, 0, s, 0, n * 2)
        Return s
    End Function

    '──────────────── the scenes on the beat ────────────────
    Public Class Scene
        Public Property Index As Integer
        Public Property Start As Double
        Public Property Length As Double
        ''' <summary>The user's pictures in it (1 = the first attached).</summary>
        Public Property Pictures As New List(Of Integer)()
        Public Property Prompt As String = ""
        Public Property Words As String = ""
        Public Property Energy As Double
        ''' <summary>🎤 The hero sings this scene (lip sync to the song's voice).</summary>
        Public Property Sings As Boolean
    End Class

    ''' <summary>
    ''' The whole song cut into scenes of about <see cref="SceneSeconds"/> (fewer, longer ones for a long song: at most
    ''' <see cref="MostScenes"/>), each cut moved to the nearest beat.
    ''' </summary>
    Public Function SceneSlots(shape As SongShape) As List(Of Scene)
        Dim total = shape.Seconds
        Dim n = Math.Max(1, Math.Min(MostScenes, CInt(Math.Round(total / SceneSeconds))))
        Dim cuts As New List(Of Double) From {0}
        For i = 1 To n - 1
            Dim t = i * total / n
            If shape.Beats.Count > 0 Then
                Dim near = shape.Beats.OrderBy(Function(b) Math.Abs(b - t)).First()
                If Math.Abs(near - t) <= 1.5 Then t = near
            End If
            If t - cuts.Last() >= 2.5 AndAlso total - t >= 2.5 Then cuts.Add(t)
        Next
        cuts.Add(total)
        Dim scenes As New List(Of Scene)()
        For i = 0 To cuts.Count - 2
            Dim a = cuts(i), z = cuts(i + 1)
            Dim en = 0.5
            If shape.Energy.Count > 0 Then
                Dim secs = Enumerable.Range(CInt(Math.Floor(a)), Math.Max(1, CInt(Math.Ceiling(z)) - CInt(Math.Floor(a)))).Where(Function(s) s < shape.Energy.Count).ToList()
                If secs.Count > 0 Then en = secs.Average(Function(s) shape.Energy(s))
            End If
            scenes.Add(New Scene With {.Index = i + 1, .Start = Math.Round(a, 2), .Length = Math.Round(z - a, 2), .Energy = Math.Round(en, 2)})
        Next
        Return scenes
    End Function

    ''' <summary>One subtitle line: from, to (seconds), words.</summary>
    Public Function ReadSrt(text As String) As List(Of (From As Double, [To] As Double, Words As String))
        Dim cues As New List(Of (Double, Double, String))()
        For Each block In Regex.Split(If(text, "").Replace(vbCrLf, vbLf).Trim(), "\n\s*\n")
            Dim m = Regex.Match(block, "(\d+):(\d+):(\d+)[,.](\d+)\s*-->\s*(\d+):(\d+):(\d+)[,.](\d+)\s*\n(.*)", RegexOptions.Singleline)
            If Not m.Success Then Continue For
            Dim t = Function(g As Integer) CInt(m.Groups(g).Value) * 3600 + CInt(m.Groups(g + 1).Value) * 60 + CInt(m.Groups(g + 2).Value) + CInt(m.Groups(g + 3).Value) / 1000.0
            Dim words = Regex.Replace(m.Groups(9).Value, "\s+", " ").Trim()
            ' (whisper writes [Music] / (instrumental) where nobody sings)
            words = Regex.Replace(words, "^[\[\(♪].*[\]\)♪]$", "").Trim()
            If words.Length > 0 Then cues.Add((t(1), t(5), words))
        Next
        Return cues
    End Function

    ''' <summary>Puts the words sung in each scene into it.</summary>
    Public Sub AddWords(scenes As List(Of Scene), cues As List(Of (From As Double, [To] As Double, Words As String)))
        For Each s In scenes
            Dim z = s.Start + s.Length
            s.Words = String.Join(" / ", cues.Where(Function(c) c.From < z AndAlso c.To > s.Start).Select(Function(c) c.Words))
        Next
    End Sub

    '──────────────── the story (the chat model) ────────────────
    Public Class Story
        Public Property Title As String = ""
        Public Property Summary As String = ""
        Public Property Style As String = ""
        Public Property Scenes As New List(Of Scene)()
    End Class

    ''' <summary>
    ''' A scene for a video model that takes reference pictures (MiniMax H3 Ref2VA and its merges): the user's pictures
    ''' are &lt;Picture n&gt;, each one a &lt;Subject n&gt; described in words, then the scene and its look.
    ''' </summary>
    Public Function ReferencePrompt(scenePrompt As String, style As String, descriptions As IList(Of String)) As String
        Dim sb As New StringBuilder()
        For i = 0 To descriptions.Count - 1
            Dim d = If(descriptions(i), "").Trim().TrimEnd("."c)
            sb.Append($"<Subject {i + 1}> is {If(d.Length > 0, d, "the one in the picture")}, whose face, hair, body and clothes come from <Picture {i + 1}>. ")
        Next
        sb.Append("[reference generation] ")
        sb.Append(If(scenePrompt, "").Trim().TrimEnd("."c)).Append(". ")
        If Not String.IsNullOrWhiteSpace(style) Then sb.Append(style.Trim().TrimEnd("."c)).Append(". ")
        If descriptions.Count > 0 Then sb.Append("Keep the people and places looking exactly like their reference pictures; from a picture of a person take only the person: the place, light and camera are the ones written here, not the background of the pictures.")
        Return sb.ToString().Trim()
    End Function

    ' "she sings", "dancing", "τραγουδάει", "χορεύει": shown on screen (the video model's own mouth movement, not lip-sync)
    Private ReadOnly PerformWords As New Regex("\bsing\w*|\bsang\b|\bdanc\w*|τραγουδ|χορ(ευ|ο\b|ουσ)", RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    Public Function WantsPerformance(text As String) As Boolean
        Return PerformWords.IsMatch(BatchPictures.Words(text))
    End Function

    ' ───────── 🎤 lip sync: the hero sings the song (MiniMax H3 Ref2VA with the song's voice as <Audio 1>) ─────────

    ' "she sings", "singing", "lip sync", "τραγουδάει", "συγχρονισμός χειλιών"
    Private ReadOnly SingWords As New Regex("\bsing\w*|\bsang\b|\blip\s*-?\s*sync\w*|\blipsync\w*|τραγουδ|συγχρονισμ\w*\s+χειλ", RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ''' <summary>Does the user want the heroes singing the song (their lips moving with its words)?</summary>
    Public Function WantsLipSync(text As String) As Boolean
        Return SingWords.IsMatch(BatchPictures.Words(text))
    End Function

    ''' <summary>The longest stretch of song one clip can sing (the model's own limit), and the shortest it takes.</summary>
    Public Const MostSingSeconds As Double = 15
    Public Const LeastSingSeconds As Double = 2

    ''' <summary>Can this scene be sung: its words, one of the user's pictures in it, and a length the model takes.</summary>
    Public Function CanSing(s As Scene) As Boolean
        Return s.Pictures.Count > 0 AndAlso s.Length >= LeastSingSeconds AndAlso s.Length <= MostSingSeconds
    End Function

    ''' <summary>
    ''' The scenes that are sung: those the story marked, else (none marked) those with words and a picture. Sung scenes
    ''' in a row are spread out (at most two of three), so the story still moves between them.
    ''' </summary>
    Public Sub PickSung(st As Story)
        If Not st.Scenes.Any(Function(x) x.Sings) Then
            For Each s In st.Scenes
                s.Sings = s.Words.Trim().Length > 0
            Next
        End If
        Dim run = 0
        For Each s In st.Scenes
            If s.Sings AndAlso Not CanSing(s) Then s.Sings = False
            If s.Sings Then
                run += 1
                If run > 2 Then s.Sings = False : run = 0
            Else
                run = 0
            End If
        Next
    End Sub

    ''' <summary>Frames for a sung scene: all of it, so the lips stay with the words (nothing is slowed or played back).</summary>
    Public Function SingFrames(seconds As Double, fps As Integer) As Integer
        Dim f = If(fps > 0, fps, 24)
        Return CInt(Math.Ceiling(Math.Min(seconds, MostSingSeconds) * f)) + 1
    End Function

    ''' <summary>
    ''' A sung scene for MiniMax H3: the heroes from the pictures, the song's voice as &lt;Audio 1&gt; to be sung word for
    ''' word, and the model told to copy that voice exactly (its own sound is then replaced by the song).
    ''' </summary>
    Public Function SingPrompt(scenePrompt As String, style As String, descriptions As IList(Of String)) As String
        Dim sb As New StringBuilder()
        For i = 0 To descriptions.Count - 1
            Dim d = If(descriptions(i), "").Trim().TrimEnd("."c)
            sb.Append($"<Subject {i + 1}> is {If(d.Length > 0, d, "the one in the picture")}, whose face, hair, body and clothes come from <Picture {i + 1}>. ")
        Next
        sb.Append("<Audio 1> is the isolated lead vocal of the song, providing the complete singing. ")
        sb.Append("[reference generation] ")
        sb.Append(If(scenePrompt, "").Trim().TrimEnd("."c)).Append(". ")
        sb.Append("<Subject 1> sings the vocals of <Audio 1>: lips, jaw and breath move exactly in time with every sung word, with feeling; " &
                  "close or medium shot, the face clearly seen. ")
        If Not String.IsNullOrWhiteSpace(style) Then sb.Append(style.Trim().TrimEnd("."c)).Append(". ")
        sb.Append("Keep the people looking exactly like their reference pictures; from a picture of a person take only the person: the place, light and camera are the ones written here. ")
        For i = 0 To descriptions.Count - 1
            sb.Append($"<Subject {i + 1}>: fully_preserved from <Picture {i + 1}>. ")
        Next
        sb.Append("<Audio 1>: fully_copy — <Audio 1> is reused 1:1 as the target video's complete audio.")
        Return sb.ToString().Trim()
    End Function

    ''' <summary>ffmpeg: the scene's part of the voice, as the model reads it (32 kHz stereo).</summary>
    Public Function VoiceSliceArgs(voice As String, start As Double, length As Double, output As String) As String
        Dim inv = CultureInfo.InvariantCulture
        Return $"-hide_banner -loglevel error -y -ss {Math.Max(0, start).ToString("0.###", inv)} -t {Math.Max(0.1, length).ToString("0.###", inv)} -i ""{voice}"" " &
               $"-vn -ar 32000 -ac 2 -c:a pcm_s16le ""{output}"""
    End Function

    Public Function StorySystemPrompt(sceneCount As Integer, pictureCount As Integer, Optional lipSync As Boolean = False) As String
        Return "You are a music video director. From a song (its words, tempo and where it is quiet or loud) and the user's wishes, " &
               "you write a short music video: a simple story that fits the song's meaning and mood, told in exactly " & sceneCount & " scenes, in order. " &
               "It is a story clip: nobody sings or plays an instrument on screen, unless the user's wishes ask for it (e.g. she sings, they dance): " &
               "then show it in several scenes, most where words are sung and in the loud parts, and keep the story between them. " &
               If(pictureCount > 0, "The user gave " & pictureCount & " pictures (described below). Use them: people in them are the heroes, places are where scenes happen. " &
                                    "Every picture should appear in at least one scene; list the pictures a scene uses by their numbers. " &
                                    "A picture of a person gives only that hero's look: put them in different places and moments that fit the story " &
                                    "(streets, the sea, a room, night, a crowd…), not always where the picture was taken, and keep some scenes without them (places, details, other people). ", "") &
               "Each scene prompt is one English sentence for a video model (under 45 words): who, what they do, where, light, and one camera movement. " &
               "Describe the heroes the same way in every scene (same clothes, hair, look). Quiet parts: slow, calm shots. Loud parts (energy near 1): more movement, faster camera. " &
               If(lipSync, "The hero sings the song (lip sync): mark with ""sings"":true the scenes where the hero sings the words sung then, " &
                           "in about half of the scenes with words, never more than two in a row. A sung scene must use the singer's picture and show their face " &
                           "close or in a medium shot, facing the camera, in a place that fits the story. ", "") &
               "Reply with JSON only, no other text: " &
               "{""title"":""..."",""summary"":""2-3 sentences, in the user's language"",""style"":""visual style for every scene, e.g. cinematic, warm film colours, 35mm"",""scenes"":[{""n"":1,""pictures"":[1]," &
               If(lipSync, """sings"":false,", "") & """prompt"":""...""}]}"
    End Function

    Public Function StoryUserPrompt(request As String, shape As SongShape, scenes As List(Of Scene), pictures As IList(Of String)) As String
        Dim sb As New StringBuilder()
        sb.AppendLine("The user's wishes: " & If(String.IsNullOrWhiteSpace(request), "(none)", request))
        sb.AppendLine($"The song: {Math.Round(shape.Seconds)} seconds, about {Math.Round(shape.Bpm)} BPM.")
        For i = 0 To pictures.Count - 1
            sb.AppendLine($"Picture {i + 1}: {pictures(i)}")
        Next
        sb.AppendLine("The scenes (time, energy 0-1, words sung then):")
        For Each s In scenes
            sb.AppendLine($"{s.Index}. {Clock(s.Start)}-{Clock(s.Start + s.Length)} · energy {s.Energy.ToString("0.0", CultureInfo.InvariantCulture)} · " &
                          If(s.Words.Length > 0, """" & Shorten(s.Words, 220) & """", "(no words)"))
        Next
        Return sb.ToString()
    End Function

    ''' <summary>The chat model's story, read into the scenes (missing prompts get a plain one, pictures out of range are dropped).</summary>
    Public Function ParseStory(reply As String, scenes As List(Of Scene), pictureCount As Integer) As Story
        Dim st As New Story()
        For Each s In scenes
            st.Scenes.Add(New Scene With {.Index = s.Index, .Start = s.Start, .Length = s.Length, .Words = s.Words, .Energy = s.Energy})
        Next
        Dim o As JObject = Nothing
        Dim m = Regex.Match(If(reply, ""), "\{.*\}", RegexOptions.Singleline)
        If m.Success Then
            Try
                o = JObject.Parse(m.Value)
            Catch
            End Try
        End If
        If o Is Nothing Then
            ' (cut off before its end, e.g. too long: what was written is still used)
            Dim tx = If(reply, "")
            Dim g = Function(key As String) Regex.Match(tx, """" & key & """\s*:\s*""((?:[^""\\]|\\.)*)""").Groups(1).Value
            st.Title = g("title") : st.Summary = g("summary") : st.Style = g("style")
            Dim k = 0
            For Each sm As Match In Regex.Matches(tx, "\{[^{}]*""prompt""\s*:\s*""((?:[^""\\]|\\.)*)""[^{}]*")
                If k >= st.Scenes.Count Then Exit For
                st.Scenes(k).Prompt = Regex.Unescape(sm.Groups(1).Value).Trim()
                st.Scenes(k).Sings = Regex.IsMatch(sm.Value, """sings""\s*:\s*true")
                Dim pm = Regex.Match(sm.Value, """pictures""\s*:\s*\[([^\]]*)\]")
                If pm.Success Then
                    For Each num As Match In Regex.Matches(pm.Groups(1).Value, "\d+")
                        Dim pk = CInt(num.Value)
                        If pk >= 1 AndAlso pk <= pictureCount AndAlso Not st.Scenes(k).Pictures.Contains(pk) Then st.Scenes(k).Pictures.Add(pk)
                    Next
                End If
                k += 1
            Next
        End If
        If o IsNot Nothing Then
            st.Title = If(o.Value(Of String)("title"), "").Trim()
            st.Summary = If(o.Value(Of String)("summary"), "").Trim()
            st.Style = If(o.Value(Of String)("style"), "").Trim()
            Dim arr = TryCast(o("scenes"), JArray)
            If arr IsNot Nothing Then
                For i = 0 To Math.Min(arr.Count, st.Scenes.Count) - 1
                    Dim j = TryCast(arr(i), JObject)
                    If j Is Nothing Then Continue For
                    st.Scenes(i).Prompt = If(j.Value(Of String)("prompt"), "").Trim()
                    st.Scenes(i).Sings = j("sings") IsNot Nothing AndAlso j("sings").Type = JTokenType.Boolean AndAlso j.Value(Of Boolean)("sings")
                    Dim pics = TryCast(j("pictures"), JArray)
                    If pics IsNot Nothing Then
                        For Each p In pics
                            Dim k As Integer
                            If Integer.TryParse(p.ToString(), k) AndAlso k >= 1 AndAlso k <= pictureCount AndAlso Not st.Scenes(i).Pictures.Contains(k) Then st.Scenes(i).Pictures.Add(k)
                        Next
                    End If
                Next
            End If
        End If
        ' (fewer scenes written than asked: the last ones carry on the story; pictures never used go in where none is)
        Dim lastPrompt = st.Scenes.Where(Function(x) x.Prompt.Length > 0).Select(Function(x) x.Prompt).LastOrDefault()
        For Each s In st.Scenes.Where(Function(x) x.Prompt.Length = 0)
            s.Prompt = If(lastPrompt, "a cinematic scene that fits the music, gentle camera movement") & ", continuing the story"
        Next
        For k = 1 To pictureCount
            Dim pic = k
            If st.Scenes.Any(Function(x) x.Pictures.Contains(pic)) Then Continue For
            Dim free = st.Scenes.FirstOrDefault(Function(x) x.Pictures.Count = 0)
            If free IsNot Nothing Then free.Pictures.Add(pic)
        Next
        If st.Style.Length = 0 Then st.Style = "cinematic, natural film colours, soft light"
        Return st
    End Function

    '──────────────── putting the clips to the music ────────────────
    ''' <summary>
    ''' The ffmpeg video filter that makes a clip last a scene: cut when longer, slowed down when a little shorter, played
    ''' forwards and back (then slowed) when much shorter. Ends uniform: size, 24 fps, yuv420p.
    ''' </summary>
    Public Function FitFilter(clipSeconds As Double, sceneSeconds As Double, width As Integer, height As Integer) As String
        Dim inv = CultureInfo.InvariantCulture
        Dim size = $"scale={width}:{height}:force_original_aspect_ratio=increase,crop={width}:{height},setsar=1"
        Dim tail = $"fps=24,format=yuv420p,trim=duration={sceneSeconds.ToString("0.###", inv)},setpts=PTS-STARTPTS"
        If clipSeconds <= 0 Then Return $"[0:v]{size},{tail}[v]"
        Dim k = sceneSeconds / clipSeconds
        If k <= 1 Then Return $"[0:v]{size},{tail}[v]"
        If k <= 1.6 Then Return $"[0:v]{size},setpts={k.ToString("0.####", inv)}*PTS,{tail}[v]"
        Dim k2 = sceneSeconds / (2 * clipSeconds)
        Dim slow = If(k2 > 1, $"setpts={k2.ToString("0.####", inv)}*PTS,", "")
        Return $"[0:v]{size},split[f][b];[b]reverse[r];[f][r]concat=n=2:v=1:a=0,{slow}{tail}[v]"
    End Function

    ''' <summary>ffmpeg: a clip made to last its scene (see <see cref="FitFilter"/>), without sound.</summary>
    Public Function FitArgs(clip As String, clipSeconds As Double, sceneSeconds As Double, width As Integer, height As Integer, output As String) As String
        Return $"-hide_banner -loglevel error -y -i ""{clip}"" -filter_complex ""{FitFilter(clipSeconds, sceneSeconds, width, height)}"" -map ""[v]"" -an " &
               $"-c:v libx264 -crf 18 -preset veryfast ""{output}"""
    End Function

    ''' <summary>ffmpeg: a picture on screen for a scene, slowly coming closer (when its clip could not be made).</summary>
    Public Function StillArgs(picture As String, seconds As Double, width As Integer, height As Integer, output As String) As String
        Dim frames = Math.Max(1, CInt(Math.Round(seconds * 24)))
        Return $"-hide_banner -loglevel error -y -loop 1 -i ""{picture}"" -vf ""scale={width * 2}:{height * 2}:force_original_aspect_ratio=increase,crop={width * 2}:{height * 2}," &
               $"zoompan=z='min(1+0.10*on/{frames},1.10)':x='iw/2-(iw/zoom/2)':y='ih/2-(ih/zoom/2)':d={frames}:s={width}x{height}:fps=24,format=yuv420p"" " &
               $"-frames:v {frames} -an -c:v libx264 -crf 18 -preset veryfast ""{output}"""
    End Function

    ''' <summary>ffmpeg: the song under the joined clips, faded out at the end.</summary>
    Public Function MuxArgs(joined As String, song As String, totalSeconds As Double, output As String) As String
        Dim inv = CultureInfo.InvariantCulture
        Return $"-hide_banner -loglevel error -y -i ""{joined}"" -i ""{song}"" -map 0:v -map 1:a -c:v copy -c:a aac -b:a 192k " &
               $"-af ""afade=t=out:st={Math.Max(0, totalSeconds - 2).ToString("0.###", inv)}:d=2"" -t {totalSeconds.ToString("0.###", inv)} -movflags +faststart ""{output}"""
    End Function

    ''' <summary>ffmpeg: the song as mono 16-bit samples at 11025 Hz, for <see cref="Analyze"/>.</summary>
    Public Function PcmArgs(song As String, output As String) As String
        Return $"-hide_banner -loglevel error -y -i ""{song}"" -ac 1 -ar 11025 -f s16le ""{output}"""
    End Function

    ''' <summary>"57 min", "1 h 5 min".</summary>
    Public Function AboutText(t As TimeSpan) As String
        Return If(t.TotalHours >= 1, String.Format(Localizer.T("{0} h {1} min"), CInt(Math.Floor(t.TotalHours)), t.Minutes),
                  String.Format(Localizer.T("{0} min"), Math.Max(1, CInt(Math.Round(t.TotalMinutes)))))
    End Function

    ''' <summary>
    ''' How long a made clip's picture is: its frames at the model's frame rate. The file's own length can be longer (a
    ''' model's sound track may run past the last frame), so it only counts when shorter.
    ''' </summary>
    Public Function ClipSeconds(frames As Integer, fps As Integer, fileSeconds As Double) As Double
        Dim byFrames = If(frames > 0 AndAlso fps > 0, frames / CDbl(fps), 0)
        If byFrames <= 0 Then Return fileSeconds
        If fileSeconds > 0 AndAlso fileSeconds < byFrames Then Return fileSeconds
        Return byFrames
    End Function

    ''' <summary>ffmpeg: the last frame held for <paramref name="extraSeconds"/> more (a video never ends before its song).</summary>
    Public Function PadArgs(video As String, extraSeconds As Double, output As String) As String
        Return $"-hide_banner -loglevel error -y -i ""{video}"" -vf ""tpad=stop_mode=clone:stop_duration={Math.Max(0, extraSeconds).ToString("0.###", CultureInfo.InvariantCulture)},format=yuv420p"" " &
               $"-an -c:v libx264 -crf 18 -preset veryfast ""{output}"""
    End Function

    Public Function Clock(seconds As Double) As String
        Dim t = TimeSpan.FromSeconds(Math.Max(0, seconds))
        Return If(t.TotalHours >= 1, t.ToString("h\:mm\:ss"), t.ToString("m\:ss"))
    End Function

    Private Function Shorten(s As String, n As Integer) As String
        Return If(s.Length <= n, s, s.Substring(0, n).TrimEnd() & "…")
    End Function

    ''' <summary>A rough time for the whole job, for the choice at the start (a picture and a clip a scene).</summary>
    Public Function Estimate(sceneCount As Integer, Optional learnedPerScene As Double = 0) As TimeSpan
        ' (what the last music video took a scene on this PC; else a picture and a clip on a 16 GB card)
        Dim perScene = If(learnedPerScene > 20, learnedPerScene, 150)
        Return TimeSpan.FromSeconds(120 + sceneCount * perScene)
    End Function
End Module
