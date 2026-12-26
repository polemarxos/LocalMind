Imports System.Drawing
Imports System.IO
Imports System.Threading
Imports System.Windows.Forms

''' <summary>
''' 🎬🎵 "Make a music video for this song" (with pictures for its heroes and places): the song is listened to, the
''' chat model writes the story in scenes on the beat, each scene is a picture made into a clip, and the clips are
''' cut to the music under the song. At the start the user chooses: made automatically, or the story shown first.
''' </summary>
Partial Public Class MainForm
    Private Class MusicVideoPlan
        Public Song As String
        Public Pictures As New List(Of String)()
        Public Request As String
    End Class

    ''' <summary>Is this message a music video? Its song (attached, else the last in the chat) and pictures.</summary>
    Private Function MusicVideoPlanFor(lastUser As ChatMessage) As MusicVideoPlan
        If lastUser Is Nothing OrElse lastUser.Role <> "user" Then Return Nothing
        Dim typed = BatchPictures.TypedText(lastUser.Content)
        If typed.Length = 0 OrElse Not MusicVideo.AsksMusicVideo(typed) Then Return Nothing
        Dim pics = If(lastUser.PictureFiles, New List(Of String)()).Where(AddressOf File.Exists).Take(12).ToList()
        Return New MusicVideoPlan With {.Song = MusicVideo.LastSong(_session.Messages, MediaStudio.OutputFolder), .Pictures = pics, .Request = typed}
    End Function

    Private Async Function RunMusicVideoAsync(plan As MusicVideoPlan, ct As CancellationToken) As Task(Of String)
        If plan.Song Is Nothing Then Return Localizer.T("🎵 Attach the song (mp3, wav…) and ask again, or make a song first.")
        Dim songName = Path.GetFileNameWithoutExtension(plan.Song)
        ToolStatus("🎵 " & Localizer.T("Listening to the song…"))
        Dim seconds = Await VideoTools.DurationAsync(plan.Song, ct)
        If seconds < 3 Then Return Localizer.T("🎵 The song could not be read (or is shorter than 3 seconds).")
        Dim sceneGuess = Math.Max(1, Math.Min(MusicVideo.MostScenes, CInt(Math.Round(seconds / MusicVideo.SceneSeconds))))

        ' 1. automatic, or the story first: what the message says, else the user chooses now
        Dim review As Boolean
        If MusicVideo.WantsReview(plan.Request) Then
            review = True
        ElseIf MusicVideo.WantsAutomatic(plan.Request) Then
            review = False
        Else
            Dim choice = OnUi(Function() AskMusicVideoMode(songName, seconds, sceneGuess, plan.Pictures.Count))
            If choice Is Nothing Then Return "_" & Localizer.T("Music video cancelled.") & "_"
            review = choice.Value
        End If

        Dim work = BatchPictures.NewFolder()
        Dim sw = Diagnostics.Stopwatch.StartNew()
        Try
            ' 2. listening: tempo and beats, loudness, the words
            ToolStatus("🎵 " & Localizer.T("Listening to the song: tempo and beats…"))
            Dim raw = Path.Combine(work, "song.raw")
            Await VideoTools.FfmpegAsync(MusicVideo.PcmArgs(plan.Song, raw), ct)
            Dim shape = Await Task.Run(Function() MusicVideo.Analyze(MusicVideo.ReadPcm(raw), 11025), ct)
            If shape.Seconds < 1 Then shape.Seconds = seconds
            Dim cues As New List(Of (From As Double, [To] As Double, Words As String))()
            Dim srt As String = Nothing
            Try
                ToolStatus("🎵 " & Localizer.T("Listening to the words…"))
                Dim wav = Path.Combine(work, "song-16k.wav")
                Await VideoTools.ToSpeechWavAsync(plan.Song, wav, ct)
                srt = Await Voice.TranscribeSrtAsync(wav, "auto", False, Sub(t) ToolStatus("🎵 " & Localizer.T(t)), ct)
                If srt IsNot Nothing AndAlso File.Exists(srt) Then cues = MusicVideo.ReadSrt(File.ReadAllText(srt))
            Catch ex As OperationCanceledException When ct.IsCancellationRequested
                Throw
            Catch ex As Exception
                ' (no words: the story follows the music only)
                FailureLog.Write(plan.Request, "music video: the words", ex)
            End Try

            ' 3. the pictures, described by the vision model (heroes and places for the story)
            Dim described As New List(Of String)()
            If plan.Pictures.Count > 0 Then described = Await DescribePicturesAsync(plan.Pictures, work, ct)

            ' 🎤 the hero sings (lip sync): asked for, with a picture of the singer, and a video model that takes the song's voice
            Dim singModel = ChatAgent.PickVideoRecipe(True)
            Dim lipSync = MusicVideo.WantsLipSync(plan.Request) AndAlso plan.Pictures.Count > 0 AndAlso singModel IsNot Nothing AndAlso
                          singModel.Can("reference") AndAlso singModel.Parts.Any(Function(p) p.Role = "audio-vae")
            Dim singNote = ""
            If MusicVideo.WantsLipSync(plan.Request) AndAlso Not lipSync Then
                singNote = If(plan.Pictures.Count = 0, Localizer.T("For lip sync, attach a picture of the singer."),
                              Localizer.T("Lip sync needs a MiniMax H3 reference (Ref2VA) video model; the heroes are shown singing without it."))
            End If

            ' 4. the story in scenes on the beat (the chat model)
            Dim scenes = MusicVideo.SceneSlots(shape)
            MusicVideo.AddWords(scenes, cues)
            ToolStatus("✍ " & Localizer.T("Writing the story…"))
            Dim reply = ""
            Dim storyNote = ""
            Try
                reply = Await VideoMaker.ChatOnceAsync(MusicVideo.StorySystemPrompt(scenes.Count, plan.Pictures.Count, lipSync),
                                                       MusicVideo.StoryUserPrompt(plan.Request, shape, scenes, described), 4000, 0.8, ct)
            Catch ex As OperationCanceledException When ct.IsCancellationRequested
                Throw
            Catch ex As Exception
                FailureLog.Write(plan.Request, "music video: the story", ex)
                storyNote = Localizer.T("The chat model could not write the story, so the scenes are simple ones:") & " " & ex.Message
            End Try
            Dim story = MusicVideo.ParseStory(reply, scenes, plan.Pictures.Count)
            If String.IsNullOrWhiteSpace(story.Title) Then story.Title = songName
            If lipSync Then
                MusicVideo.PickSung(story)
            Else
                For Each sc In story.Scenes : sc.Sings = False : Next
            End If

            ' 5. the story first, when chosen
            If review Then
                Dim est = MusicVideo.Estimate(story.Scenes.Count, AppCore.Settings.MusicVideoSecondsPerScene)
                Dim ok = OnUi(Function()
                                  Using f As New MusicVideoForm(story, plan.Pictures, songName, est)
                                      Return f.ShowDialog(Me) = DialogResult.OK
                                  End Using
                              End Function)
                If Not ok Then Return "_" & Localizer.T("Music video cancelled.") & "_" & vbCrLf & vbCrLf & StoryText(story)
            End If

            ' 6. every scene: a picture (with the user's pictures in it), made into a clip, fitted to the music
            Dim vr = ChatAgent.PickVideoRecipe(True)
            If vr Is Nothing Then Return Localizer.T("(No video model is downloaded yet — open ⬇ Get models → Video to get one.)") & vbCrLf & vbCrLf & StoryText(story)
            Dim vv = MediaStudio.UsableVariant(vr)
            Dim picR = ChatAgent.PickImageRecipe(False)
            Dim combiner = VideoMaker.CastSceneRecipe()
            Dim vertical = MusicVideo.WantsVertical(plan.Request)
            Dim w = If(vr.Width > 0, vr.Width, 832), h = If(vr.Height > 0, vr.Height, 480)
            If vertical AndAlso w > h Then
                Dim t = w : w = h : h = t
            End If
            Dim fast = AppCore.Settings.MediaFast AndAlso vr.Speed IsNot Nothing
            Dim frames = New MediaSize().FramesFor(vr)
            Dim loras = LoraLibrary.ForFamily(vr.Family).Where(Function(l) l.Enabled).ToList()
            If AppCore.Settings.Backend = BackendKind.BuiltIn AndAlso AppCore.Engine.CurrentModel IsNot Nothing Then Await AppCore.Engine.StopAsync()
            Dim segments As New List(Of String)()
            Dim stills = 0
            Dim lastError As Exception = Nothing
            Dim n = story.Scenes.Count
            ' 6a. first every scene's picture (the picture model stays warm), then every clip (the video model stays warm):
            '     switching between two big models for each scene reads them from the disk again every time
            Dim starts(n - 1) As String
            ' (a video model that takes reference pictures — MiniMax H3 Ref2VA and its merges: the user's pictures go straight
            '  into the clip and the other scenes are made from words, so no picture model is needed at all)
            Dim refMode = vr.Can("reference")
            Dim canCreate = vr.Can("create") AndAlso vr.Input <> "required"
            Dim picsOf = Function(sc As MusicVideo.Scene) sc.Pictures.Where(Function(k) k >= 1 AndAlso k <= plan.Pictures.Count).Take(Math.Max(1, If(vr.Refs > 0, vr.Refs, 3))).ToList()
            Dim direct = Function(sc As MusicVideo.Scene) refMode AndAlso (picsOf(sc).Count > 0 OrElse canCreate)
            Dim needPictures = story.Scenes.Where(Function(sc) Not direct(sc)).Count()
            Dim picTimer = Diagnostics.Stopwatch.StartNew()
            Dim picDone = 0
            For i = 0 To n - 1
                ct.ThrowIfCancellationRequested()
                Dim s = story.Scenes(i)
                If direct(s) Then Continue For
                Dim lead = "🖼 " & String.Format(Localizer.T("Scene picture {0}/{1}"), picDone + 1, needPictures) &
                           If(picDone > 0, " · " & String.Format(Localizer.T("about {0} left"), Remaining(picTimer.Elapsed, picDone, needPictures)), "")
                picDone += 1
                Dim prompt = s.Prompt.TrimEnd("."c) & ". " & story.Style
                Dim pics = s.Pictures.Where(Function(k) k >= 1 AndAlso k <= plan.Pictures.Count).Select(Function(k) plan.Pictures(k - 1)).ToList()
                Try
                    If pics.Count > 0 AndAlso combiner IsNot Nothing Then
                        starts(i) = Await MakeStillAsync(combiner, "combine", prompt & ", film still", pics.Take(Math.Max(1, combiner.Refs)).ToList(), w, h, Path.Combine(work, $"start{i + 1}.png"), lead, ct)
                    ElseIf pics.Count > 0 Then
                        starts(i) = pics(0)
                    ElseIf picR IsNot Nothing Then
                        starts(i) = Await MakeStillAsync(picR, "create", prompt & ", film still", New List(Of String)(), w, h, Path.Combine(work, $"start{i + 1}.png"), lead, ct)
                    End If
                Catch ex As OperationCanceledException When ct.IsCancellationRequested
                    Throw
                Catch ex As Exception
                    FailureLog.Write(prompt, "music video: scene picture", ex)
                    If pics.Count > 0 Then starts(i) = pics(0)
                End Try
            Next
            MediaStudio.ToolsRelease?.Invoke()
            ' 🎤 the song's voice alone, for the sung scenes (the lips follow the singer, not the drums)
            Dim voiceTrack As String = Nothing
            Dim sungCount = 0
            If lipSync AndAlso refMode AndAlso story.Scenes.Any(Function(x) x.Sings) Then
                Try
                    voiceTrack = Path.Combine(work, "voice.wav")
                    Await VocalSplitter.SplitAsync(plan.Song, voiceTrack, Sub(t) ToolStatus("🎤 " & t), ct)
                Catch ex As OperationCanceledException When ct.IsCancellationRequested
                    Throw
                Catch ex As Exception
                    ' (the voice could not be taken out: the whole song guides the lips, which follow it less well)
                    FailureLog.Write(plan.Request, "music video: the voice", ex)
                    voiceTrack = plan.Song
                    singNote = Localizer.T("The voice could not be taken out of the song, so the lips follow the whole song.") & " (" & ex.Message & ")"
                End Try
            End If
            Dim made = Diagnostics.Stopwatch.StartNew()
            For i = 0 To n - 1
                ct.ThrowIfCancellationRequested()
                Dim s = story.Scenes(i)
                Dim start = starts(i)
                Dim lead = "🎬 " & String.Format(Localizer.T("Scene {0}/{1}"), i + 1, n) &
                           If(i > 0, " · " & String.Format(Localizer.T("about {0} left"), Remaining(made.Elapsed, i, n)), "")
                Dim prompt = s.Prompt.TrimEnd("."c) & ". " & story.Style
                Dim seg = Path.Combine(work, $"seg{i + 1:000}.mp4")
                Dim clipFailed = False
                Dim refPics = If(refMode, picsOf(s), New List(Of Integer)())
                Try
                    Dim animate = Not direct(s) AndAlso start IsNot Nothing AndAlso vr.Can("animate")
                    Dim task = If(refPics.Count > 0, "reference", If(animate, "animate", "create"))
                    If task = "create" AndAlso Not canCreate Then Throw New Exception(Localizer.T("(Your video model needs a photo — attach one and ask again.)"))
                    ' 🎤 a sung scene: its part of the voice goes in with the pictures, and the clip is made as long as the scene
                    Dim sung = voiceTrack IsNot Nothing AndAlso s.Sings AndAlso task = "reference"
                    Dim sceneFrames = frames
                    Dim slice As String = Nothing
                    If sung Then
                        slice = Path.Combine(work, $"voice{i + 1:000}.wav")
                        Await VideoTools.FfmpegAsync(MusicVideo.VoiceSliceArgs(voiceTrack, s.Start, s.Length, slice), ct)
                        sceneFrames = MusicVideo.SingFrames(s.Length, If(vr.Fps > 0, vr.Fps, 24))
                        lead &= " · 🎤"
                    End If
                    Dim descr = refPics.Select(Function(k) If(k <= described.Count, described(k - 1), "")).ToList()
                    Dim req As New MediaStudio.GenerateRequest With {
                        .Recipe = vr, .Variant = vv, .Negative = vr.Negative, .Task = task,
                        .Prompt = If(sung, MusicVideo.SingPrompt(s.Prompt, story.Style, descr), If(task = "reference", MusicVideo.ReferencePrompt(s.Prompt, story.Style, descr), prompt)),
                        .RefAudios = If(sung, New List(Of String) From {slice}, New List(Of String)()),
                        .InputImage = If(animate, start, Nothing),
                        .InputImages = If(task = "reference", refPics.Select(Function(k) plan.Pictures(k - 1)).ToList(),
                                          If(animate, New List(Of String) From {start}, New List(Of String)())),
                        .Width = w, .Height = h, .Frames = sceneFrames,
                        .Steps = If(fast, vr.Speed.Steps, vr.Steps), .Cfg = If(fast, vr.Speed.Cfg, vr.Cfg), .Fast = fast,
                        .Loras = loras, .OutputPath = Path.Combine(work, $"clip{i + 1:000}.webm")}
                    Dim clip = Await MediaStudio.GenerateAsync(req, Sub(p, t) ToolStatus(lead & " · " & t & If(p > 0 AndAlso p < 100, $" ({p}%)", "")), ct)
                    ' (the length of the picture, not of the file: MiniMax's own sound can run longer than its 56 frames, and then the
                    '  clip was taken as long enough and not stretched — the video ended long before the song)
                    Dim clipSecs = MusicVideo.ClipSeconds(sceneFrames, If(vr.Fps > 0, vr.Fps, 16), Await VideoTools.DurationAsync(clip, ct))
                    If sung Then sungCount += 1
                    Await VideoTools.FfmpegAsync(MusicVideo.FitArgs(clip, clipSecs, s.Length, w, h, seg), ct)
                    Dim segSecs = Await VideoTools.DurationAsync(seg, ct)
                    If segSecs > 0 AndAlso segSecs < s.Length - 0.25 Then
                        ' (still short: what came out is the clip's real length — fitted again from it)
                        Await VideoTools.FfmpegAsync(MusicVideo.FitArgs(clip, Math.Min(clipSecs, segSecs), s.Length, w, h, seg), ct)
                    End If
                Catch ex As OperationCanceledException When ct.IsCancellationRequested
                    Throw
                Catch ex As Exception
                    ' (the clip failed: the scene's picture stays on screen, slowly coming closer)
                    FailureLog.Write(prompt, "music video: scene clip", ex)
                    ' (no picture of its own: one of the scene's pictures, else the user's first, else the last scene picture made)
                    If start Is Nothing Then start = If(refPics.Count > 0, plan.Pictures(refPics(0) - 1), If(plan.Pictures.FirstOrDefault(), starts.LastOrDefault(Function(x) x IsNot Nothing)))
                    ' (the first two clips both failed: the video model cannot run here — stop, rather than a film of stills)
                    If start Is Nothing OrElse (i = 1 AndAlso stills = 1) Then Throw
                    clipFailed = True
                    lastError = ex
                End Try
                If clipFailed Then
                    Await VideoTools.FfmpegAsync(MusicVideo.StillArgs(start, s.Length, w, h, seg), ct)
                    stills += 1
                End If
                segments.Add(seg)
            Next

            ' (the real time a scene took on this PC: the next estimate uses it)
            AppCore.Settings.MusicVideoSecondsPerScene = Math.Round((picTimer.Elapsed.TotalSeconds) / Math.Max(1, n), 1)
            AppCore.SaveSettings()

            ' 7. the clips joined, the song under them (and the words, when asked)
            ToolStatus("🎬 " & Localizer.T("Putting the clips to the music…"))
            Dim joined = Path.Combine(work, "joined.mp4")
            Await VideoTools.ConcatSameAsync(segments, joined, ct)
            Dim total = story.Scenes.Sum(Function(x) x.Length)
            ' (never a picture that stops before the song: the last frame held to the end)
            Dim joinedSecs = Await VideoTools.DurationAsync(joined, ct)
            If joinedSecs > 0 AndAlso joinedSecs < total - 0.3 Then
                Dim padded = Path.Combine(work, "joined-full.mp4")
                Await VideoTools.FfmpegAsync(MusicVideo.PadArgs(joined, total - joinedSecs, padded), ct)
                joined = padded
            End If
            Dim stamp = $"{DateTime.Now:yyyyMMdd-HHmmss}"
            Dim safe = String.Concat(songName.Where(Function(c) Char.IsLetterOrDigit(c) OrElse c = "-"c OrElse c = " "c)).Trim().Replace(" ", "-")
            If safe.Length > 40 Then safe = safe.Substring(0, 40)
            Dim final = Path.Combine(MediaStudio.OutputFolder, $"{stamp}-{If(safe.Length > 0, safe, "song")}-music-video.mp4")
            Await VideoTools.FfmpegAsync(MusicVideo.MuxArgs(joined, plan.Song, total, final), ct)
            If MusicVideo.WantsLyrics(plan.Request) AndAlso srt IsNot Nothing AndAlso File.Exists(srt) AndAlso cues.Count > 0 Then
                ToolStatus("🎬 " & Localizer.T("Writing the words into the picture…"))
                Dim withWords = Path.Combine(MediaStudio.OutputFolder, $"{stamp}-{If(safe.Length > 0, safe, "song")}-music-video-lyrics.mp4")
                Await VideoTools.AddSubtitlesAsync(final, srt, True, "und", withWords, ct)
                Try : File.Delete(final) : Catch : End Try
                final = withWords
            End If
            MediaStudio.SaveInfo(final, "video", "🎬 Music video · " & vr.Name, plan.Request & vbLf & vbLf & story.Summary & vbLf & vbLf &
                                 String.Join(vbLf, story.Scenes.Select(Function(x) $"{x.Index}. {x.Prompt}")), Nothing)

            ' 8. the answer
            Dim sb As New System.Text.StringBuilder()
            sb.Append("**🎬 ").Append(Localizer.T("Music video")).Append("** · ").Append(story.Title).
               Append($" · {story.Scenes.Count} ").Append(Localizer.T("scenes")).Append(" · ").Append(MusicVideo.Clock(total))
            sb.AppendLine().AppendLine()
            sb.Append($"[🎬 {ChatAgent.EscapeAlt(story.Title)}](https://outputs.localmind/{Uri.EscapeDataString(Path.GetFileName(final))})")
            sb.AppendLine().AppendLine()
            sb.Append(StoryText(story))
            sb.AppendLine().AppendLine().Append("_").Append(vr.Name).Append(" · ").Append(If(vv?.Label, ""))
            If refMode AndAlso plan.Pictures.Count > 0 Then sb.Append(" · ").Append(Localizer.T("your pictures as references"))
            If sungCount > 0 Then sb.Append(" · 🎤 ").Append(String.Format(Localizer.T("{0} scenes sung (lip sync)"), sungCount))
            If needPictures > 0 AndAlso combiner IsNot Nothing AndAlso story.Scenes.Any(Function(x) Not direct(x) AndAlso x.Pictures.Count > 0) Then sb.Append(" · ").Append(combiner.Name.Split("("c)(0).Trim())
            If needPictures > 0 AndAlso picR IsNot Nothing Then sb.Append(" · ").Append(picR.Name.Split("("c)(0).Trim())
            sb.Append(" · ").Append($"{Math.Round(shape.Bpm)} BPM").Append(" · ").Append(String.Format(Localizer.T("took {0}"), MusicVideo.Clock(sw.Elapsed.TotalSeconds))).Append("_")
            If stills > 0 Then sb.AppendLine().AppendLine().Append("_⚠ ").Append(String.Format(Localizer.T("{0} scenes could not be made into clips: their pictures are shown instead."), stills)).
                Append(If(lastError Is Nothing, "", " (" & lastError.Message.Split({vbCr, vbLf}, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() & ")")).Append("_")
            If storyNote.Length > 0 Then sb.AppendLine().AppendLine().Append("_⚠ ").Append(storyNote).Append("_")
            If singNote.Length > 0 Then sb.AppendLine().AppendLine().Append("_🎤 ").Append(singNote).Append("_")
            Return sb.ToString()
        Finally
            MediaStudio.ToolsRelease?.Invoke()
            Try
                Directory.Delete(work, True)
            Catch
            End Try
        End Try
    End Function

    ''' <summary>Automatic (False), the story first (True), or Nothing when cancelled.</summary>
    Private Function AskMusicVideoMode(songName As String, seconds As Double, scenes As Integer, pictures As Integer) As Boolean?
        Dim auto As New TaskDialogButton(Localizer.T("Make it automatically"))
        Dim first As New TaskDialogButton(Localizer.T("Show me the story first"))
        Dim page As New TaskDialogPage With {
            .Caption = Localizer.T("Music video"),
            .Heading = "🎬🎵 " & songName,
            .Text = String.Format(Localizer.T("{0} · about {1} scenes · about {2} to make."), MusicVideo.Clock(seconds), scenes,
                                  MusicVideo.AboutText(MusicVideo.Estimate(scenes, AppCore.Settings.MusicVideoSecondsPerScene))) &
                    If(pictures > 0, " " & String.Format(Localizer.T("Your {0} pictures give the heroes and places."), pictures), "") & vbCrLf & vbCrLf &
                    Localizer.T("Automatically: the story is written and the video made without questions. Story first: you see the story and every scene, and can change them before it starts."),
            .Buttons = New TaskDialogButtonCollection From {first, auto, TaskDialogButton.Cancel},
            .DefaultButton = first,
            .AllowCancel = True}
        Dim r = TaskDialog.ShowDialog(Me, page)
        If r Is auto Then Return False
        If r Is first Then Return True
        Return Nothing
    End Function

    ''' <summary>The pictures described by the vision model; a plain line when it cannot look.</summary>
    Private Async Function DescribePicturesAsync(pictures As List(Of String), work As String, ct As CancellationToken) As Task(Of List(Of String))
        Dim result = pictures.Select(Function(p) "a picture (" & Path.GetFileNameWithoutExtension(p) & ")").ToList()
        Try
            Dim exe = VisionLocator.CliExe()
            If exe Is Nothing Then Return result
            ToolStatus("👁 " & Localizer.T("Looking at your pictures…"))
            Dim files = Await VisionLocator.EnsureAsync(Sub(t) ToolStatus("👁 " & t), ct)
            If AppCore.Settings.Backend = BackendKind.BuiltIn AndAlso AppCore.Engine.CurrentModel IsNot Nothing Then Await AppCore.Engine.StopAsync()
            For i = 0 To pictures.Count - 1
                ct.ThrowIfCancellationRequested()
                ToolStatus("👁 " & Localizer.T("Looking at your pictures…") & $" {i + 1}/{pictures.Count}")
                Dim pic = ImageTools.UprightCopy(pictures(i), work)
                Dim size = ImageTools.SizeOf(pic)
                If size.IsEmpty Then Continue For
                Dim seenSize = ZoomTools.VisionSize(size.Width, size.Height)
                Dim seen = Path.Combine(work, $"seen{i + 1}.png")
                ImageTools.SaveResized(pic, seenSize.Width, seenSize.Height, seen)
                Dim answer = Await VisionLocator.AskAsync(exe, files.Model, files.Proj, seen,
                    "Describe this picture in one English sentence (under 45 words) for a music video story. If there is a person or animal, describe only them " &
                    "(apparent age, gender, hair, face, clothes, look), not the place around them. If there is nobody, describe the place, its light and mood. No names. Only the sentence.", ct)
                Dim line = answer.Replace(vbCr, " ").Replace(vbLf, " ").Trim().Trim(""""c)
                If line.Length > 8 Then result(i) = If(line.Length > 300, line.Substring(0, 300), line)
            Next
        Catch ex As OperationCanceledException When ct.IsCancellationRequested
            Throw
        Catch ex As Exception
            FailureLog.Write("music video", "describe the pictures", ex)
        End Try
        Return result
    End Function

    ''' <summary>One picture for a scene (made, or combined from the user's pictures), saved at <paramref name="output"/>.</summary>
    Private Async Function MakeStillAsync(r As MediaRecipe, task As String, prompt As String, inputs As List(Of String), w As Integer, h As Integer,
                                          output As String, lead As String, ct As CancellationToken) As Task(Of String)
        Dim fast = AppCore.Settings.MediaFast AndAlso r.Speed IsNot Nothing
        Dim req As New MediaStudio.GenerateRequest With {
            .Recipe = r, .Variant = MediaStudio.UsableVariant(r), .Task = task, .Prompt = prompt, .Negative = r.Negative,
            .Width = w, .Height = h, .InputImages = inputs, .InputImage = inputs.FirstOrDefault(),
            .Steps = If(fast, r.Speed.Steps, r.Steps), .Cfg = If(fast, r.Speed.Cfg, r.Cfg), .Fast = fast, .OutputPath = output}
        Return Await MediaStudio.GenerateAsync(req, Sub(p, t) ToolStatus(lead & " · 🖼 " & t & If(p > 0 AndAlso p < 100, $" ({p}%)", "")), ct)
    End Function

    ''' <summary>(the UI preview only) words for the example scenes.</summary>
    Private Shared Sub AddWordsForPreview(story As MusicVideo.Story)
        Dim words = {"waiting in the city lights", "", "running through the night", "and the sky turns gold", "we were young"}
        For i = 0 To Math.Min(words.Length, story.Scenes.Count) - 1
            story.Scenes(i).Words = words(i)
        Next
    End Sub

    Private Shared Function Remaining(elapsed As TimeSpan, done As Integer, total As Integer) As String
        Dim left = TimeSpan.FromSeconds(elapsed.TotalSeconds / Math.Max(1, done) * (total - done))
        Return MusicVideo.Clock(left.TotalSeconds)
    End Function

    ''' <summary>The story as Markdown (its summary and the scenes, in a fold).</summary>
    Private Shared Function StoryText(story As MusicVideo.Story) As String
        Dim sb As New System.Text.StringBuilder()
        If Not String.IsNullOrWhiteSpace(story.Summary) Then sb.Append("> ").Append(story.Summary.Replace(vbLf, " ")).AppendLine().AppendLine()
        sb.Append("**").Append(Localizer.T("The scenes")).Append("**").AppendLine().AppendLine()
        For Each s In story.Scenes
            sb.Append($"{s.Index}. `{MusicVideo.Clock(s.Start)}` ").Append(s.Prompt)
            If s.Pictures.Count > 0 Then sb.Append(" · 🖼 ").Append(String.Join(", ", s.Pictures))
            sb.AppendLine()
        Next
        Return sb.ToString()
    End Function
End Class
