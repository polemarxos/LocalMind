Imports System
Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' Updates the AI engines — chat (llama.cpp), pictures and video (stable-diffusion.cpp), speech (whisper.cpp), FFmpeg —
''' and tells, line by line, what it is doing (checking, downloading 45 % · 54 MB of 120 MB · 8 MB/s, up to date,
''' updated old → new, a newer one out). Used by the start screen and by Check for updates / the 6-hourly round.
''' </summary>
Public Module EngineUpdater

    Private Function Strip(v As String) As String
        Return If(v, "").Replace("✓", "").Trim()
    End Function

    ''' <summary>A newer version of an engine, found by <see cref="CheckAsync"/>.</summary>
    Public Class Available
        Public Property Key As String
        Public Property Name As String
        Public Property Installed As String
        Public Property Newer As String
    End Class

    ''' <summary>
    ''' 🔄 Only checks (downloads nothing): which installed engines have a newer version. Used after the start and every
    ''' 6 hours; the user then chooses to install them (Update now).
    ''' </summary>
    Public Async Function CheckAsync(ct As CancellationToken) As Task(Of List(Of Available))
        Dim s = AppCore.Settings
        Dim installed = EngineHistory.InstalledVersions()
        Dim nowOf = Function(word As String) String.Join(", ", installed.Where(Function(kv) kv.Key.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0).Select(Function(kv) Strip(kv.Value)))
        Dim checks As New List(Of (Key As String, Name As String, Word As String, Run As Func(Of Task(Of String))))()
        If s.Backend = BackendKind.BuiltIn Then checks.Add(("llama", "llama.cpp", "llama", Function() AppCore.Engine.NewerAsync(ct)))
        If s.EnableImages Then checks.Add(("sd", "stable-diffusion.cpp", "stable-diffusion", Function() MediaStudio.EngineNewerAsync(ct)))
        checks.Add(("whisper", "whisper.cpp", "whisper", Function() Voice.WhisperNewerAsync(ct)))
        checks.Add(("ffmpeg", "FFmpeg", "ffmpeg", Function() VideoTools.NewerAsync(ct)))
        Dim found As New List(Of Available)()
        For Each c In checks
            Try
                Dim n = Await c.Run()
                If Not String.IsNullOrEmpty(n) Then
                    ' (LocalMind's own builds carry the zip name: "engines-cuda13/sd-master-1300-…zip" → "sd-master-1300-…")
                    Dim shown = n.Substring(n.LastIndexOf("/"c) + 1).Replace("-bin-win-cuda13-x64.zip", "").Replace(".zip", "")
                    found.Add(New Available With {.Key = c.Key, .Name = c.Name, .Installed = nowOf(c.Word), .Newer = shown})
                End If
            Catch
                ' (GitHub's hourly limit, no internet: asked again in 6 hours)
            End Try
        Next
        s.LastEngineCheck = DateTime.Now
        Return found
    End Function

    ''' <summary>Changed = "name: old → new" for each engine updated; OldOf = name → old version.</summary>
    Public Async Function RunAsync(stepToOut As Action(Of String, UpdatesForm.StepState, String),
                                   failStep As Action(Of String, String, Exception),
                                   status As Action(Of String)) As Task(Of (Changed As List(Of String), OldOf As Dictionary(Of String, String)))
        Dim s = AppCore.Settings
        ' (each line's last state, for the "released …" / "newer one out" lookups at the end)
        Dim states As New Dictionary(Of String, (State As UpdatesForm.StepState, Detail As String))()
        Dim stepTo = Sub(key As String, st As UpdatesForm.StepState, detail As String)
                         SyncLock states
                             states(key) = (st, detail)
                         End SyncLock
                         stepToOut(key, st, detail)
                     End Sub
        Dim versionOf = Function(all As Dictionary(Of String, String), word As String) As String
                            Return String.Join(", ", all.Where(Function(kv) kv.Key.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0).Select(Function(kv) Strip(kv.Value)))
                        End Function
        Dim engBefore = EngineHistory.InstalledVersions()
        ' after each engine: up to date, updated (old → new) or not installed
        Dim finish = Sub(key As String, word As String)
                         Dim was = versionOf(engBefore, word), now = versionOf(EngineHistory.InstalledVersions(), word)
                         If now = "" Then
                             stepTo(key, UpdatesForm.StepState.Skipped, Localizer.T("not installed"))
                         ElseIf was <> now Then
                             stepTo(key, UpdatesForm.StepState.Updated, If(was = "", now, was & "  →  " & now))
                         Else
                             stepTo(key, UpdatesForm.StepState.UpToDate, now)
                         End If
                     End Sub
        stepTo("llama", UpdatesForm.StepState.Busy, Localizer.T("checking…"))
        Try
            If s.Backend = BackendKind.BuiltIn AndAlso AppCore.Engine.IsInstalled() Then
                Dim before = AppCore.Engine.InstalledVersion(AppCore.Engine.EffectiveVariant)
                Dim prog As New Progress(Of (Text As String, Percent As Integer))(Sub(p)
                                                                                     status?.Invoke(p.Text)
                                                                                     stepTo("llama", UpdatesForm.StepState.Busy, p.Text)
                                                                                 End Sub)
                Dim tag = Await AppCore.Engine.InstallAsync(prog, CancellationToken.None)
                finish("llama", "llama")
            Else
                stepTo("llama", UpdatesForm.StepState.Skipped, Localizer.T("not used (another chat backend)"))
            End If
        Catch ex As Exception
            failStep("llama", "llama.cpp", ex)
        End Try
        For Each u In {("sd", "stable-diffusion", "stable-diffusion.cpp", CType(Function(st As Action(Of String)) If(s.EnableImages, MediaStudio.UpdateEngineAsync(st, CancellationToken.None), Task.CompletedTask), Func(Of Action(Of String), Task))),
                       ("whisper", "whisper", "whisper.cpp", CType(Function(st As Action(Of String)) Voice.UpdateWhisperAsync(st, CancellationToken.None), Func(Of Action(Of String), Task))),
                       ("ffmpeg", "ffmpeg", "ffmpeg", CType(Function(st As Action(Of String)) VideoTools.UpdateAsync(st, CancellationToken.None), Func(Of Action(Of String), Task)))}
            Dim key = u.Item1
            If key = "sd" AndAlso Not s.EnableImages Then
                stepTo(key, UpdatesForm.StepState.Skipped, Localizer.T("pictures are turned off"))
                Continue For
            End If
            stepTo(key, UpdatesForm.StepState.Busy, Localizer.T("checking…"))
            Try
                Await u.Item4(Sub(t)
                                  status?.Invoke(t)
                                  stepTo(key, UpdatesForm.StepState.Busy, t)
                              End Sub)
                finish(key, u.Item2)
            Catch ex As Exception
                failStep(key, u.Item3, ex)
            End Try
        Next
        ' (pandoc isn't updated here: only its version)
        Dim pandoc = versionOf(EngineHistory.InstalledVersions(), "pandoc")
        stepTo("pandoc", If(pandoc = "", UpdatesForm.StepState.Skipped, UpdatesForm.StepState.UpToDate), If(pandoc = "", Localizer.T("not installed"), pandoc))
        ' 📅 when each engine's project last put out a version, and whether a newer one is out than the one here
        ' ("stable-diffusion.cpp released master-1240 today: its CUDA 13 build follows within a day")
        Try
            Dim nowInstalled = EngineHistory.InstalledVersions()
            Dim lookups As New List(Of Task)()
            For Each k In {("llama", "llama"), ("sd", "stable-diffusion"), ("whisper", "whisper"), ("pandoc", "pandoc")}
                Dim st As (State As UpdatesForm.StepState, Detail As String) = Nothing
                SyncLock states
                    If Not states.TryGetValue(k.Item1, st) Then Continue For
                End SyncLock
                If st.State <> UpdatesForm.StepState.UpToDate AndAlso st.State <> UpdatesForm.StepState.Updated Then Continue For
                Dim kv = nowInstalled.FirstOrDefault(Function(x) x.Key.IndexOf(k.Item2, StringComparison.OrdinalIgnoreCase) >= 0)
                If kv.Key Is Nothing Then Continue For
                Dim key = k.Item1, before = st
                Dim line As New EngineChanges.EngineLine With {.Name = kv.Key, .Version = kv.Value}
                lookups.Add(Task.Run(Async Function() As Task
                                         Dim up = Await EngineChanges.NewestAsync(line, CancellationToken.None)
                                         If up Is Nothing Then Return
                                         Dim u = up.Value
                                         If u.Installed Then
                                             stepTo(key, before.State, before.Detail & "  ·  " & String.Format(Localizer.T("released {0}"), EngineChanges.Age(u.Published)))
                                         Else
                                             ' (LocalMind's own CUDA 13 builds — "-r8" at the end — follow the project's release)
                                             Dim ours = System.Text.RegularExpressions.Regex.IsMatch(kv.Value, "-r\d+\b")
                                             stepTo(key, UpdatesForm.StepState.Newer,
                                                    Strip(kv.Value) & "  ·  " & String.Format(Localizer.T("{0} is out ({1})"), u.Tag, EngineChanges.Age(u.Published)) &
                                                    If(ours, " — " & Localizer.T("its CUDA 13 build follows within a day"), " — " & Localizer.T("not installed yet")))
                                         End If
                                     End Function))
            Next
            Await Task.WhenAll(lookups)
        Catch
        End Try
        s.LastEngineCheck = DateTime.Now
        ' 🔧 what changed, said even in the quiet daily round (e.g. to try LoRAs again on a new engine)
        Dim engChanged As New List(Of String)()
        Dim oldOf As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Dim engAfter = EngineHistory.InstalledVersions()
        For Each kv In engAfter
            Dim was As String = Nothing
            engBefore.TryGetValue(kv.Key, was)
            If Strip(was) <> Strip(kv.Value) Then
                engChanged.Add($"{kv.Key}: {If(Strip(was) = "", "—", Strip(was))} → {Strip(kv.Value)}")
                UpdateHistory.Add(engChanged.Last())
                If Strip(was) <> "" Then oldOf(kv.Key) = Strip(was)
            End If
        Next
        Return (engChanged, oldOf)
    End Function
End Module
