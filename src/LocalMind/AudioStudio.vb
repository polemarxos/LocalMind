Imports System.IO
Imports System.Reflection
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports Newtonsoft.Json

''' <summary>A speech (voice cloning) or music model run by llama.cpp's llama-tts.</summary>
Public Class AudioModel
    <JsonProperty("id")> Public Property Id As String
    <JsonProperty("name")> Public Property Name As String
    <JsonProperty("kind")> Public Property Kind As String          ' voice | music
    <JsonProperty("about")> Public Property About As String
    <JsonProperty("model")> Public Property Model As MediaFile
    <JsonProperty("mmproj")> Public Property Mmproj As MediaFile
    <JsonProperty("clone")> Public Property Clone As Boolean
    <JsonProperty("langs")> Public Property Langs As New List(Of String)()
    <JsonProperty("transcript")> Public Property Transcript As Boolean ' cloning is closer with the words of the recording
    <JsonProperty("dl")> Public Property Downloads As Long
    <JsonProperty("design")> Public Property Design As Boolean         ' "(voice description)Text" designs a voice
    ''' <summary>Added by the user from Hugging Face (🌐 Browse), not from LocalMind's list.</summary>
    <JsonProperty("user")> Public Property IsUser As Boolean
    ''' <summary>Hugging Face repo the files come from (for the list's "From" column).</summary>
    <JsonIgnore> Public ReadOnly Property Source As String
        Get
            Return If(Model?.Repo, "")
        End Get
    End Property

    <JsonIgnore> Public ReadOnly Property IsMusic As Boolean
        Get
            Return Kind = "music"
        End Get
    End Property

    <JsonIgnore> Public ReadOnly Property Size As Long
        Get
            Return Model.Size + Mmproj.Size
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return Name
    End Function
End Class

''' <summary>
''' Voice cloning / text-to-speech and song generation with the llama.cpp engine LocalMind already uses
''' (llama-tts). Models go to Models\Audio, results to the Outputs folder as WAV.
''' </summary>
Public Module AudioStudio
    Private _models As List(Of AudioModel)

    Public Function Models() As List(Of AudioModel)
        If _models Is Nothing Then
            Dim list As List(Of AudioModel)
            Using s = Assembly.GetExecutingAssembly().GetManifestResourceStream("audio_catalog.json")
                Using r As New StreamReader(s)
                    list = JsonConvert.DeserializeObject(Of List(Of AudioModel))(r.ReadToEnd())
                End Using
            End Using
            ' + the ones the user added from Hugging Face
            Try
                If File.Exists(UserFile) Then
                    For Each u In If(JsonConvert.DeserializeObject(Of List(Of AudioModel))(File.ReadAllText(UserFile)), New List(Of AudioModel)())
                        If u?.Model Is Nothing OrElse u.Mmproj Is Nothing OrElse list.Any(Function(x) x.Id = u.Id) Then Continue For
                        u.IsUser = True
                        list.Add(u)
                    Next
                End If
            Catch
            End Try
            _models = list
        End If
        Return _models
    End Function

    Private ReadOnly Property UserFile As String
        Get
            Return Path.Combine(AppPaths.Roaming, "audio_models.json")
        End Get
    End Property

    ''' <summary>Adds a music or voice model found on Hugging Face (kept in audio_models.json).</summary>
    Public Function AddUserModel(m As AudioModel) As AudioModel
        m.IsUser = True
        Dim same = Models().FirstOrDefault(Function(x) x.Model.Repo = m.Model.Repo AndAlso x.Model.Path = m.Model.Path AndAlso
                                                       x.Mmproj.Repo = m.Mmproj.Repo AndAlso x.Mmproj.Path = m.Mmproj.Path)
        If same IsNot Nothing Then Return same
        Models().Add(m)
        SaveUserModels()
        Return m
    End Function

    Public Sub RemoveUserModel(m As AudioModel)
        If m Is Nothing OrElse Not m.IsUser Then Return
        Models().Remove(m)
        SaveUserModels()
    End Sub

    Private Sub SaveUserModels()
        Try
            File.WriteAllText(UserFile, JsonConvert.SerializeObject(Models().Where(Function(x) x.IsUser).ToList(), Formatting.Indented))
        Catch
        End Try
    End Sub

    Public ReadOnly Property Folder As String
        Get
            Dim d = Path.Combine(AppCore.Library.Folder, "Audio")
            Directory.CreateDirectory(d)
            Return d
        End Get
    End Property

    Public Function LocalPath(f As MediaFile) As String
        Return Path.Combine(Folder, f.Repo.Replace("/", "__"), Path.GetFileName(f.Path))
    End Function

    Private Function Present(f As MediaFile) As Boolean
        Dim p = LocalPath(f)
        Return File.Exists(p) AndAlso (f.Size <= 0 OrElse New FileInfo(p).Length = f.Size)
    End Function

    Public Function IsInstalled(m As AudioModel) As Boolean
        Return Present(m.Model) AndAlso Present(m.Mmproj)
    End Function

    Public Function BytesToDownload(m As AudioModel) As Long
        Return {m.Model, m.Mmproj}.Where(Function(f) Not Present(f)).Sum(Function(f) f.Size)
    End Function

    ''' <summary>Downloads a voice or music model through the one download list (Models → Downloads).</summary>
    Public Async Function DownloadAsync(m As AudioModel, progress As Action(Of Integer, String), ct As CancellationToken) As Task
        If IsInstalled(m) Then Return
        progress?.Invoke(0, Localizer.T("Downloading — see Models → Downloads"))
        Await AppCore.Downloads.RunAsync(m.Name, If(m.IsMusic, "Music", "Voice"), "audio:" & m.Id, Function(p, c) DownloadCoreAsync(m, p, c), ct)
    End Function

    Private Async Function DownloadCoreAsync(m As AudioModel, progress As Action(Of Integer, String), ct As CancellationToken) As Task
        Dim todo = {m.Model, m.Mmproj}.Where(Function(f) Not Present(f)).ToList()
        Dim total = Math.Max(1L, todo.Sum(Function(f) f.Size))
        Dim before As Long = 0
        For Each f In todo
            Dim url = $"https://huggingface.co/{f.Repo}/resolve/main/" & String.Join("/", f.Path.Split("/"c).Select(AddressOf Uri.EscapeDataString))
            Dim b = before
            Await Downloader.DownloadFileAsync(url, LocalPath(f), AppCore.Settings.HuggingFaceToken,
                Sub(done, size, speed) progress?.Invoke(CInt((b + done) * 100 \ total),
                    $"{Path.GetFileName(f.Path)}  {Downloader.FormatBytes(b + done)} / {Downloader.FormatBytes(total)}  ·  {Downloader.FormatBytes(CLng(speed))}/s"),
                ct, f.Size)
            before += f.Size
        Next
        progress?.Invoke(100, "Ready")
    End Function

    Public Sub Delete(m As AudioModel)
        ' files another installed voice / music model shares are kept
        Dim keep = Models().Where(Function(x) x IsNot m AndAlso IsInstalled(x)).SelectMany(Function(x) {LocalPath(x.Model), LocalPath(x.Mmproj)}).
                            ToHashSet(StringComparer.OrdinalIgnoreCase)
        For Each f In {m.Model, m.Mmproj}
            Dim p = LocalPath(f)
            If keep.Contains(p) Then Continue For
            For Each extra In {p, p & ".part"}
                If File.Exists(extra) Then File.Delete(extra)
            Next
            Try
                Dim d = Path.GetDirectoryName(p)
                If Directory.Exists(d) AndAlso Not Directory.EnumerateFileSystemEntries(d).Any() Then Directory.Delete(d)
            Catch
            End Try
        Next
    End Sub

    Public Function Fit(m As AudioModel, hw As HardwareInfo) As FitLevel
        Dim gb = 1024L * 1024 * 1024
        Dim need = m.Size + 1536L * 1024 * 1024
        Dim extra = If(m.IsMusic, 4L, 2L) * gb                 ' context + audio decoding in system RAM
        If hw.VramBytes > 0 AndAlso need <= hw.VramBytes * 0.95 AndAlso hw.RamBytes >= extra + 2 * gb Then Return FitLevel.Fits
        If hw.VramBytes = 0 AndAlso hw.RamBytes * 0.85 < m.Size + extra Then Return FitLevel.TooBig
        If need + extra <= hw.RamBytes * 0.85 + hw.VramBytes Then Return FitLevel.PartialOffload
        Return FitLevel.TooBig
    End Function

    Public Function RequirementText(m As AudioModel, hw As HardwareInfo) As String
        Dim gb = 1024.0 * 1024 * 1024
        Dim vram = (m.Size + 1536L * 1024 * 1024) / gb
        Dim ram = m.Size / gb + If(m.IsMusic, 4, 2)          ' songs keep a long context in memory
        Dim f = Fit(m, hw)
        Dim mark = If(f = FitLevel.Fits, "✔", If(f = FitLevel.PartialOffload, "⚠", "✖"))
        Return $"{mark} {Localizer.T("Needs about")} {vram:0.#} GB {Localizer.T("graphics memory")} + {ram:0.#} GB RAM  ·  " &
               $"{Localizer.T("this PC")}: {hw.VramGB:0.#} + {hw.RamBytes / gb:0} GB"
    End Function

    Public Function TtsExe() As String
        Dim server = AppCore.Engine.ServerExe()
        If server Is Nothing Then Return Nothing
        Dim name = If(OperatingSystem.IsWindows(), "llama-tts.exe", "llama-tts")
        Dim f = Path.Combine(Path.GetDirectoryName(server), name)
        Return If(File.Exists(f), f, Nothing)
    End Function

    Public Class AudioRequest
        Public Property Model As AudioModel
        ''' <summary>Text to speak, or for music the style / description.</summary>
        Public Property Text As String
        ''' <summary>Music only: the lyrics with [verse] / [chorus] tags.</summary>
        Public Property Lyrics As String
        Public Property Language As String
        ''' <summary>Recording of the voice to clone (WAV / MP3, a few seconds up to 30 s).</summary>
        Public Property SpeakerFile As String
        ''' <summary>Words spoken in the recording (optional, makes cloning closer on some models).</summary>
        Public Property SpeakerText As String
        Public Property Seed As Integer = -1
        ''' <summary>Music: song length in seconds (0 = let the model decide).</summary>
        Public Property Seconds As Integer
    End Class

    Private _proc As Process

    ' (status bar: still loading the model; the last job failed)
    Public Property IsLoading As Boolean
    Public Property LastFailed As Boolean

    ''' <summary>What the running job makes (for the status bar): a song, else speech.</summary>
    Public Property CurrentIsMusic As Boolean

    ''' <summary>Reads a program's output as it comes, one piece per line or per "\r" redraw.</summary>
    Private Async Function ReadPiecesAsync(reader As StreamReader, onPiece As Action(Of String)) As Task
        Dim buf(4095) As Char
        Dim cur As New StringBuilder()
        Try
            Do
                Dim n = Await reader.ReadAsync(buf, 0, buf.Length)
                If n <= 0 Then Exit Do
                For i = 0 To n - 1
                    Dim c = buf(i)
                    If c = vbCr OrElse c = vbLf Then
                        If cur.Length > 0 Then
                            onPiece(cur.ToString())
                            cur.Clear()
                        End If
                    Else
                        cur.Append(c)
                    End If
                Next
            Loop
        Catch
        End Try
        If cur.Length > 0 Then onPiece(cur.ToString())
    End Function

    ' ⏱ how long each model took for its last songs / speech (Data\audio-speed.json): an estimate of the progress for
    '  engines that print no counter while composing
    Private ReadOnly _speedLock As New Object()

    Private ReadOnly Property SpeedFile As String
        Get
            Return Path.Combine(AppPaths.Roaming, "audio-speed.json")
        End Get
    End Property

    ''' <summary>Seconds the last jobs of this kind took (model and song length), 0 when unknown.</summary>
    Private Function ExpectedSeconds(key As String) As Double
        Try
            SyncLock _speedLock
                If Not File.Exists(SpeedFile) Then Return 0
                Dim d = JsonConvert.DeserializeObject(Of Dictionary(Of String, Double))(File.ReadAllText(SpeedFile))
                Dim v As Double
                Return If(d IsNot Nothing AndAlso d.TryGetValue(key, v), v, 0)
            End SyncLock
        Catch
            Return 0
        End Try
    End Function

    Private Sub RememberSeconds(key As String, seconds As Double)
        Try
            SyncLock _speedLock
                Dim d As Dictionary(Of String, Double) = Nothing
                If File.Exists(SpeedFile) Then d = JsonConvert.DeserializeObject(Of Dictionary(Of String, Double))(File.ReadAllText(SpeedFile))
                d = If(d, New Dictionary(Of String, Double)())
                Dim old As Double
                ' (the last ones count most, so a faster or slower engine shows within a song or two)
                d(key) = If(d.TryGetValue(key, old) AndAlso old > 0, old * 0.4 + seconds * 0.6, seconds)
                File.WriteAllText(SpeedFile, JsonConvert.SerializeObject(d))
            End SyncLock
        Catch
        End Try
    End Sub

    Public ReadOnly Property IsBusy As Boolean
        Get
            Dim p = _proc
            Return p IsNot Nothing AndAlso Not p.HasExited
        End Get
    End Property

    ''' <summary>Runs llama-tts and returns the WAV file.</summary>
    Public Async Function GenerateAsync(req As AudioRequest, progress As Action(Of Integer, String), ct As CancellationToken) As Task(Of String)
        If req.Model IsNot Nothing Then ModelFiles.MarkUsed("audio:" & req.Model.Id)
        Try
            Dim made = Await GenerateCoreAsync(req, progress, ct)
            LastFailed = False
            Return made
        Catch ex As OperationCanceledException
            LastFailed = False
            Throw
        Catch
            LastFailed = True
            Throw
        Finally
            IsLoading = False
        End Try
    End Function

    Private Async Function GenerateCoreAsync(req As AudioRequest, progress As Action(Of Integer, String), ct As CancellationToken) As Task(Of String)
        Dim m = req.Model
        Dim total = Stopwatch.StartNew()
        If Not AppCore.Engine.IsInstalled() Then
            progress?.Invoke(0, "Installing the AI engine…")
            Await AppCore.Engine.InstallAsync(New Progress(Of (Text As String, Percent As Integer))(Sub(p) progress?.Invoke(p.Percent, p.Text)), ct)
        End If
        Dim exe = TtsExe()
        If exe Is Nothing AndAlso AppCore.Engine.IsInstalled() Then
            ' every llama.cpp build has llama-tts: it went missing after the install (an antivirus program, an old or
            ' unfinished install), so the engine is installed again
            progress?.Invoke(0, Localizer.T("The voice and music engine is missing — installing the AI engine again…"))
            Await AppCore.Engine.InstallAsync(New Progress(Of (Text As String, Percent As Integer))(Sub(p) progress?.Invoke(p.Percent, p.Text)), ct, force:=True)
            exe = TtsExe()
        End If
        If exe Is Nothing Then Throw New Exception(Localizer.T("llama-tts.exe is missing from the AI engine, even after installing it again. Windows Security or another antivirus program may have removed it: allow it in Windows Security → Protection history, then try again."))
        If Not IsInstalled(m) Then Await DownloadAsync(m, progress, ct)

        Dim out = Path.Combine(MediaStudio.OutputFolder, $"{DateTime.Now:yyyyMMdd-HHmmss}-{m.Id}.wav")
        Dim a As New StringBuilder()
        a.Append($"-m {Q(LocalPath(m.Model))} -mm {Q(LocalPath(m.Mmproj))} ")
        Dim promptFile As String = Nothing
        If m.IsMusic Then
            ' Song request in the reference format: [Tags] description, [Lyrics] text.
            Dim sb As New StringBuilder()
            sb.AppendLine("[Tags]").AppendLine(If(req.Text, "").Trim())
            sb.AppendLine("[Lyrics]").AppendLine(If(String.IsNullOrWhiteSpace(req.Lyrics), "[instrumental]", req.Lyrics.Trim()))
            promptFile = Path.Combine(Path.GetTempPath(), $"localmind-song-{Guid.NewGuid():N}.txt")
            File.WriteAllText(promptFile, sb.ToString(), New UTF8Encoding(False))
            a.Append($"-f {Q(promptFile)} ")
            If req.Seconds > 0 Then a.Append($"-n {req.Seconds * 25} ")       ' 25 frames per second (40 ms)
            If m.Id.StartsWith("minimax") Then a.Append("-c 20480 ")
        Else
            ' (VoxCPM2 reads a style in round brackets and would speak [cues] aloud)
            a.Append($"-p {Q(If(m.Id = "voxcpm2", Voice.ForVox(req.Text), req.Text))} ")
            If Not String.IsNullOrEmpty(req.Language) AndAlso m.Langs.Count > 1 Then a.Append($"--tts-lang {req.Language} ")
            If m.Clone AndAlso Not String.IsNullOrEmpty(req.SpeakerFile) AndAlso File.Exists(req.SpeakerFile) Then
                a.Append($"--tts-speaker-file {Q(req.SpeakerFile)} ")
                If m.Transcript AndAlso Not String.IsNullOrWhiteSpace(req.SpeakerText) Then a.Append($"--tts-speaker-text {Q(req.SpeakerText.Trim())} ")
            End If
            ' (S2 Pro takes long texts in one go: room for about 2.5 frames — 0.11 s — per letter, and the context to hold them)
            Dim frames = If(m.Id = "s2-pro", Math.Max(2000, CInt(If(req.Text, "").Length * 2.5)), 0)
            If frames > 0 Then a.Append($"-n {frames} ")
            ' Speech needs a few thousand positions; the default (the model's 128K) would reserve many GB for nothing.
            a.Append($"-c {Math.Max(8192, frames * 2 + 2048)} ")
        End If
        If req.Seed >= 0 Then a.Append($"--seed {req.Seed} ")
        Dim hw = HardwareInfo.Current()
        a.Append(If(hw.VramBytes > 0, "-ngl 999 ", "-ngl 0 "))
        a.Append($"--output {Q(out)}")

        Dim lease As IDisposable = Nothing
        If AppCore.Settings.Backend = BackendKind.BuiltIn Then
            lease = Await AppCore.Engine.ReserveGpuAsync(m.Size + 1024L * 1024 * 1024, Sub(t) progress?.Invoke(0, t), ct)
        End If
        Dim log As New StringBuilder()
        Try
            progress?.Invoke(0, "Loading model…")
            Dim psi As New ProcessStartInfo(exe, a.ToString()) With {
                .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True, .RedirectStandardError = True,
                .WorkingDirectory = Path.GetDirectoryName(exe), .StandardOutputEncoding = Encoding.UTF8, .StandardErrorEncoding = Encoding.UTF8}
            ' (some models print no progress for minutes: the time spent keeps showing so it doesn't look stuck)
            Dim clock = Stopwatch.StartNew()
            Dim lastPct = 0, lastText = ""
            Dim report = Sub(p As Integer, t As String)
                             lastPct = p : lastText = t
                             ' (whole minutes: rounding showed 1:29 → 2:30 → 2:00, the time jumping back)
                             progress?.Invoke(p, $"{t} · {CInt(Math.Floor(clock.Elapsed.TotalMinutes))}:{clock.Elapsed.Seconds:00}")
                         End Sub
            ' (no counter from the engine: the progress is estimated from how long this model took last time)
            Dim speedKey = m.Id & "|" & If(m.IsMusic, req.Seconds.ToString(), "speech")
            Dim expected = If(m.IsMusic, ExpectedSeconds(speedKey), 0)
            ' (frames of the last song of this length; a length asked for is its frames, 25 a second, as passed with -n)
            Dim expectedFrames = If(m.IsMusic, ExpectedSeconds("frames|" & speedKey), 0)
            If expectedFrames <= 0 AndAlso m.IsMusic AndAlso req.Seconds > 0 Then expectedFrames = req.Seconds * 25
            Dim genRx As New Regex("frames generated:\s*(\d+)", RegexOptions.IgnoreCase)
            Dim framesSeen = 0.0
            Dim stage = 0, shownPct = 0
            Dim stageTotal = 0.0
            Dim stageTotals As New HashSet(Of Double)()
            Dim barRx As New Regex("\|\s*(\d+)\s*/\s*(\d+)(?=\s*(-|$|\s+\d|\s*\[))", RegexOptions.IgnoreCase)
            Dim frameRx As New Regex("(\d+)\s*/\s*(\d+)\s*(frames|codes|tokens)", RegexOptions.IgnoreCase)
            Dim onLine = Sub(line As String)
                             If line Is Nothing Then Return
                             SyncLock log
                                 log.AppendLine(line)
                             End SyncLock
                             ' (YuE2 and other llama-tts songs: "frames generated: 4167, speed: 173 frames/s" with no total — the
                             '  total is the song's length, or the frames of the last song of this length with this model)
                             Dim gm = genRx.Match(line)
                             If gm.Success Then
                                 IsLoading = False
                                 Dim done = CDbl(gm.Groups(1).Value)
                                 framesSeen = done
                                 Dim frameTotal = If(expectedFrames > 0, expectedFrames, 0.0)
                                 If frameTotal > 0 Then
                                     shownPct = Math.Max(shownPct, CInt(Math.Min(95, done * 95 / frameTotal)))
                                     report(shownPct, $"{If(m.IsMusic, "Composing", "Speaking")}… {CInt(done)} / ~{CInt(frameTotal)} frames")
                                 ElseIf expected <= 0 Then
                                     report(Math.Max(shownPct, 2), $"{If(m.IsMusic, "Composing", "Speaking")}… {CInt(done)} frames")
                                 End If
                                 ' (with a total the frames show the progress; without one, the time estimate goes on)
                                 If frameTotal > 0 Then stageTotals.Add(-1)
                                 Return
                             End If
                             Dim mm = frameRx.Match(line)
                             ' (a progress bar such as "|=====>   | 300/1500 - 12.3it/s" counts too)
                             If Not mm.Success Then mm = barRx.Match(line)
                             If mm.Success Then
                                 IsLoading = False
                                 Dim i = CDbl(mm.Groups(1).Value), n = Math.Max(1.0, CDbl(mm.Groups(2).Value))
                                 ' (songs are made in stages, each with its own counter: a new total starts the next stage;
                                 '  the percentage never goes back down)
                                 If n <> stageTotal Then
                                     ' (a counter seen before is the same stage again, not a new one)
                                     If stageTotal > 0 AndAlso Not stageTotals.Contains(n) Then stage += 1
                                     stageTotals.Add(n)
                                     stageTotal = n
                                 End If
                                 Dim pctNow = CInt(Math.Min(95, i * 95 / n))
                                 shownPct = Math.Max(shownPct, pctNow)
                                 report(shownPct, $"{If(m.IsMusic, "Composing", "Speaking")}{If(stage > 0, $" (stage {stage + 1})", "")}… {mm.Value}")
                             ElseIf line.Contains("decod", StringComparison.OrdinalIgnoreCase) OrElse line.Contains("vocoder", StringComparison.OrdinalIgnoreCase) Then
                                 report(96, "Making the audio…")
                             End If
                         End Sub
            ' a model that fits on the graphics card: no memory-mapped copy kept in RAM after loading
            If hw.VramBytes > 0 AndAlso m.Size < hw.VramBytes * 0.8 Then
                psi.Environment("LLAMA_ARG_LOAD_MODE") = "none"
                psi.Environment("LLAMA_ARG_NO_MMAP") = "1"
            End If
            CurrentIsMusic = m.IsMusic
            IsLoading = True
            _proc = New Process() With {.StartInfo = psi}
            _proc.Start()
            AppCore.Engine.AssignToJob(_proc)
            ' (read as it comes, split at line ends and at carriage returns: the engine redraws its progress counter on
            '  one line with "\r", which line-by-line reading only delivers when the whole song is done — stuck at 2%)
            Dim readers = {ReadPiecesAsync(_proc.StandardOutput, onLine), ReadPiecesAsync(_proc.StandardError, onLine)}
            report(2, If(m.IsMusic, "Composing…", "Speaking…"))
            Dim beatStop As New CancellationTokenSource()
            Dim beat = Task.Run(Async Function()
                                    While Not beatStop.IsCancellationRequested
                                        Try : Await Task.Delay(1000, beatStop.Token) : Catch : Exit While : End Try
                                        If stageTotals.Count = 0 AndAlso expected > 0 AndAlso lastPct < 96 Then
                                            Dim est = CInt(Math.Min(94, clock.Elapsed.TotalSeconds / expected * 95))
                                            shownPct = Math.Max(shownPct, Math.Max(2, est))
                                            Dim leftS = expected - clock.Elapsed.TotalSeconds
                                            report(shownPct, If(m.IsMusic, "Composing", "Speaking") & "… " &
                                                   If(leftS > 60, $"about {CInt(Math.Ceiling(leftS / 60))} min left", If(leftS > 0, "less than a minute left", "almost done")))
                                        Else
                                            report(lastPct, lastText)
                                        End If
                                    End While
                                End Function)
            Try
                Await _proc.WaitForExitAsync(ct)
                Await Task.WhenAny(Task.WhenAll(readers), Task.Delay(3000))
            Catch ex As OperationCanceledException
                Try : _proc.Kill(True) : Catch : End Try
                Throw
            Finally
                beatStop.Cancel()
            End Try
            Dim code = _proc.ExitCode
            _proc = Nothing
            ' (kept for Help → Diagnostics: a song that suddenly takes much longer shows why)
            Try
                Dim lines = log.ToString().Split({vbLf}, StringSplitOptions.RemoveEmptyEntries).Select(Function(l) l.TrimEnd()).
                                Where(Function(l) Not l.Contains("|#") AndAlso Not l.Contains("|=")).ToList()
                File.WriteAllText(Path.Combine(AppPaths.Roaming, "audio-last-job.log"),
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} · {m.Name} · {If(m.IsMusic, $"song of {req.Seconds} s", "speech")} · took {CInt(Math.Floor(clock.Elapsed.TotalMinutes))}:{clock.Elapsed.Seconds:00} · exit {code}" & vbLf &
                    "Engine: " & exe & "  (" & AppCore.Engine.InstalledVersion(AppCore.Engine.EffectiveVariant) & ")" & vbLf &
                    "Command: " & a.ToString() & vbLf & "--" & vbLf &
                    String.Join(vbLf, lines.Take(80).Concat({"…"}).Concat(lines.Skip(Math.Max(80, lines.Count - 60)))))
            Catch
            End Try
            If code = 0 AndAlso File.Exists(out) AndAlso m.IsMusic Then
                RememberSeconds(speedKey, clock.Elapsed.TotalSeconds)
                ' ("generated 4305 frames": the total for the next song of this length)
                Dim fm = Regex.Match(log.ToString(), "generated\s+(\d+)\s+frames", RegexOptions.IgnoreCase)
                Dim frames = If(fm.Success, CDbl(fm.Groups(1).Value), framesSeen)
                If frames > 0 Then RememberSeconds("frames|" & speedKey, frames)
            End If
            If code <> 0 OrElse Not File.Exists(out) Then
                Dim tail = String.Join(Environment.NewLine, log.ToString().Split({vbLf}, StringSplitOptions.RemoveEmptyEntries).Reverse().Take(12).Reverse())
                Dim hint = ""
                If tail.Contains("unknown projector") OrElse tail.Contains("unknown model architecture") Then
                    hint = Localizer.T("This model needs a newer AI engine: Settings → Built-in engine → Install / Update.") & Environment.NewLine & Environment.NewLine
                ElseIf tail.Contains("out of memory", StringComparison.OrdinalIgnoreCase) OrElse tail.Contains("failed to allocate") Then
                    hint = Localizer.T("Not enough memory for this model. Try a smaller model or close other programs.") & Environment.NewLine & Environment.NewLine
                End If
                Throw New Exception(hint & tail)
            End If
        Finally
            lease?.Dispose()
            If promptFile IsNot Nothing Then Try : File.Delete(promptFile) : Catch : End Try
        End Try
        progress?.Invoke(100, "Done")
        Try
            JobTimes.Record("audio:" & m.Id, total.Elapsed.TotalSeconds, If(m.IsMusic AndAlso req.Seconds > 0, $"{req.Seconds} s song", ""))
        Catch
        End Try
        Return out
    End Function

    Public Sub Cancel()
        Try
            If _proc IsNot Nothing AndAlso Not _proc.HasExited Then _proc.Kill(True)
        Catch
        End Try
    End Sub

    Private Function Q(s As String) As String
        Return """" & If(s, "").Replace("""", "\""") & """"
    End Function
End Module
