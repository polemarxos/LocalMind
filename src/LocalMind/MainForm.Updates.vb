Imports System
Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

' Keeps everything up to date by itself: LocalMind, the AI engines (llama.cpp, stable-diffusion.cpp,
' whisper.cpp, ffmpeg) and the list of models. Work waits until the AI is idle; a LocalMind update is
' installed in the background and used from the next start (or right away with "Restart to update").
Partial Class MainForm

    Private _btnRestartUpdate As ToolStripButton
    Private _updatedExe As String
    Private _autoUpdateStarted As Boolean
    Private _updatesUi As UpdatesForm

    ''' <summary>
    ''' The quiet update round: shortly after every start, and again every 6 hours while LocalMind stays open (it often
    ''' runs for days in the tray, and a new engine would otherwise wait for the next start).
    ''' </summary>
    Private Sub AutoUpdateEverythingLater()
        If _autoUpdateStarted Then Return
        _autoUpdateStarted = True
        Dim unused = Task.Run(Async Function()
                                  Await Task.Delay(TimeSpan.FromSeconds(15))
                                  Do
                                      Try
                                          Await WaitUntilIdleAsync()
                                          ' (not while Check for updates is running by hand)
                                          If _updatesUi Is Nothing OrElse _updatesUi.IsDisposed OrElse _updatesUi.Finished Then
                                              Await UpdateEverythingAsync(manual:=False)
                                          End If
                                      Catch
                                      End Try
                                      ' (a LocalMind update installed: it is used after a restart, nothing more to do now)
                                      If _updatedExe IsNot Nothing Then Exit Do
                                      Await Task.Delay(TimeSpan.FromHours(6))
                                  Loop
                              End Function)
    End Sub

    ''' <summary>
    ''' 🔧 At every start: each installed engine still has its programs (llama-server, llama-tts, sd-cli, whisper-cli).
    ''' A missing one is installed again before it is needed; if it is still missing, an antivirus program is the cause.
    ''' </summary>
    Private Sub CheckEnginesAtStartLater()
        Dim unused = Task.Run(Async Function()
                                  Try
                                      Await Task.Delay(TimeSpan.FromSeconds(3))
                                      ' (once per fix that made skipped engine builds work: they get another chance)
                                      If Not Settings.BadEnginesRetried OrElse Settings.BadEnginesRetriedFor <> "sd-ffmpeg" Then
                                          Settings.BadEngineVersions?.Clear()
                                          Settings.BadEnginesRetried = True
                                          Settings.BadEnginesRetriedFor = "sd-ffmpeg"
                                          AppCore.SaveSettings()
                                      End If
                                      Dim found As New List(Of String)()
                                      Dim status As Action(Of String) = Sub(t) SetStatus(t)
                                      If Settings.Backend = BackendKind.BuiltIn Then
                                          Dim prog As New Progress(Of (Text As String, Percent As Integer))(Sub(p) SetStatus(p.Text))
                                          Dim r = Await AppCore.Engine.RepairIfBrokenAsync(prog, CancellationToken.None)
                                          If r IsNot Nothing Then found.Add(r)
                                      End If
                                      Dim sd = Await MediaStudio.RepairEngineAsync(status, CancellationToken.None)
                                      If sd IsNot Nothing Then found.Add(sd)
                                      found.AddRange(Await Voice.RepairWhisperAsync(status, CancellationToken.None))
                                      If found.Count = 0 Then Return
                                      Dim still = found.Where(Function(f) f.StartsWith("!")).Select(Function(f) f.Substring(1)).ToList()
                                      Dim fixedOnes = found.Where(Function(f) Not f.StartsWith("!")).ToList()
                                      If fixedOnes.Count > 0 Then SetStatus(String.Format(Localizer.T("Repaired the AI engine: {0} (a file was missing)."), String.Join(", ", fixedOnes)))
                                      If still.Count > 0 Then
                                          Dim ex As New Exception("Engine files still missing after installing again: " & String.Join(", ", still))
                                          FailureLog.Write("(startup engine check)", "", ex)
                                          Me.Post(Sub() Localizer.Box(Me, String.Format(Localizer.T("A program of the AI engine ({0}) keeps going missing. Windows Security or another antivirus program is probably removing it." &
                                                                                                    vbCrLf & vbCrLf & "Open Windows Security → Virus & threat protection → Protection history, allow the LocalMind engine files, then restart LocalMind."),
                                                                                    String.Join(", ", still)),
                                                                      "LocalMind", MessageBoxButtons.OK, MessageBoxIcon.Warning))
                                      End If
                                  Catch
                                  End Try
                              End Function)
    End Sub

    Private Sub OnEngineRolledBack(message As String, reason As String)
        ' (the log keeps why the new build failed: the end of its own error output)
        FailureLog.Write("(engine update)", "", New Exception(message & If(reason = "", "", vbLf & "Why the new version failed:" & vbLf & reason)))
        SetStatus(message)
        Try
            _tray?.ShowBalloonTip(6000, "LocalMind", message, ToolTipIcon.Warning)
        Catch
        End Try
    End Sub

    Private Async Function WaitUntilIdleAsync() As Task
        For i = 1 To 120
            If AppCore.Engine.ActiveRequests = 0 AndAlso Not _isGenerating AndAlso Not MediaStudio.IsBusy AndAlso Not AudioStudio.IsBusy Then Return
            Await Task.Delay(TimeSpan.FromSeconds(30))
        Next
    End Function

    ''' <summary>Updates the app, the engines and the model list. Manual = Help → Check for updates; ui = its checklist window.</summary>
    Private Async Function UpdateEverythingAsync(manual As Boolean, Optional ui As UpdatesForm = Nothing) As Task
        Dim report As New List(Of String)
        Dim engChanged As New List(Of String)()
        Dim oldOf As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Dim s = Settings
        ' (every line's last state is kept: the daily round's notice shows the same list)
        Dim states As New Dictionary(Of String, (State As UpdatesForm.StepState, Detail As String))()
        Dim stepTo = Sub(key As String, st As UpdatesForm.StepState, detail As String)
                         SyncLock states
                             states(key) = (st, detail)
                         End SyncLock
                         If ui IsNot Nothing AndAlso Not ui.IsDisposed Then ui.SetStep(key, st, detail)
                     End Sub
        ' (GitHub's hourly limit is not a failure: that line is checked again later)
        Dim failStep = Sub(key As String, name As String, ex As Exception)
                           If GitHubApi.IsRateLimit(ex) Then
                               stepTo(key, UpdatesForm.StepState.Later, ex.Message)
                           Else
                               ' (a firewall, no internet: said plainly, not as the socket error)
                               Dim msg = If(GitHubApi.ConnectionProblem(ex), ex.Message)
                               report.Add($"⚠ {name}: {msg}")
                               stepTo(key, UpdatesForm.StepState.Failed, msg)
                           End If
                       End Sub
        ' (an engine's version from the list of installed ones: llama / stable-diffusion / whisper / ffmpeg)
        Dim versionOf = Function(all As Dictionary(Of String, String), word As String) As String
                            Return String.Join(", ", all.Where(Function(kv) kv.Key.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0).Select(Function(kv) Strip(kv.Value)))
                        End Function

        ' 1. LocalMind itself
        ' Checked at every start (and with Help → Check for updates).
        If manual OrElse s.CheckForUpdates Then
            stepTo("app", UpdatesForm.StepState.Busy, Localizer.T("checking…"))
            Try
                If s.AutoInstallUpdates OrElse manual Then
                    Dim r = Await InstallAppUpdateQuietlyAsync(Sub(t) stepTo("app", UpdatesForm.StepState.Busy, t))
                    If r IsNot Nothing Then report.Add(r)
                    If _updatedExe IsNot Nothing Then
                        stepTo("app", UpdatesForm.StepState.Updated, If(r Is Nothing, Localizer.T("a new version is installed: restart to use it"),
                                                                        String.Format(Localizer.T("{0} installed — restart to use it"), r)))
                    ElseIf r IsNot Nothing Then
                        stepTo("app", UpdatesForm.StepState.Updated, String.Format(Localizer.T("{0} is available"), r))
                    ElseIf Updater.LastLimit IsNot Nothing Then
                        stepTo("app", UpdatesForm.StepState.Later, Updater.CurrentVersion.ToString(3) & "  ·  " & Updater.LastLimit)
                    Else
                        stepTo("app", UpdatesForm.StepState.UpToDate, String.Format(Localizer.T("{0} — up to date"), Updater.CurrentVersion.ToString(3)))
                    End If
                Else
                    Me.Post(Async Sub() Await CheckUpdatesAsync(manual:=False))
                    stepTo("app", UpdatesForm.StepState.Skipped, "")
                End If
            Catch ex As Exception
                failStep("app", "LocalMind", ex)
            End Try
        Else
            stepTo("app", UpdatesForm.StepState.Skipped, Localizer.T("not checked (Settings)"))
        End If

        ' 2. AI engines (only the ones that are installed)
        ' ("Stay on the engine versions that work": only Help → Check for updates updates them)
        If manual OrElse (s.AutoUpdateEngines AndAlso Not s.KeepWorkingEngines) Then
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
                                                                                         SetStatus(p.Text)
                                                                                         stepTo("llama", UpdatesForm.StepState.Busy, p.Text)
                                                                                     End Sub)
                    Dim tag = Await AppCore.Engine.InstallAsync(prog, CancellationToken.None)
                    If tag <> before Then report.Add("llama.cpp " & tag)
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
                                      SetStatus(t)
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
            report.AddRange(engChanged)
        Else
            For Each k In {"llama", "sd", "whisper", "ffmpeg"}
                stepTo(k, UpdatesForm.StepState.Skipped, Localizer.T("not checked (Settings)"))
            Next
        End If

        ' 3. the list of chat models
        ' (the whole list is thousands of models: asked for again at most every 6 hours, also with Check for updates)
        If ModelCatalog.CacheIsStale() OrElse (manual AndAlso ModelCatalog.CacheAge() > TimeSpan.FromHours(6)) Then
            stepTo("list", UpdatesForm.StepState.Busy, Localizer.T("checking…"))
            Try
                Dim list = Await ModelCatalog.FetchLiveAsync(CancellationToken.None)
                If manual Then report.Add(Localizer.T("Model list") & $": {list.Count}")
                stepTo("list", UpdatesForm.StepState.UpToDate, String.Format(Localizer.T("{0} models"), list.Count))
            Catch ex As ModelCatalog.KeptListException
                stepTo("list", UpdatesForm.StepState.Later, ex.Message)
            Catch ex As Exception
                stepTo("list", UpdatesForm.StepState.Failed, If(GitHubApi.ConnectionProblem(ex), ex.Message))
            End Try
        Else
            stepTo("list", UpdatesForm.StepState.UpToDate, String.Format(Localizer.T("{0} models"), ModelCatalog.SavedCount()) & "  ·  " &
                   String.Format(Localizer.T("refreshed {0}"), EngineChanges.Age(DateTime.Now - ModelCatalog.CacheAge())))
        End If

        ' 4. 🔄 updated versions of the downloaded models (weekly, or now with Check for updates): the user decides
        Dim modelUpdates As List(Of ModelUpdate) = Nothing
        If s.CheckModelUpdates AndAlso (manual OrElse (DateTime.Now - s.LastModelUpdateCheck).TotalDays >= 7) Then
            stepTo("models", UpdatesForm.StepState.Busy, Localizer.T("checking…"))
            Try
                modelUpdates = Await ModelFiles.CheckAsync(Nothing, CancellationToken.None)
                s.LastModelUpdateCheck = DateTime.Now
                If modelUpdates.Count > 0 Then
                    report.Add(String.Format(Localizer.T("{0} model update(s) — Models → Model updates"), modelUpdates.Count))
                    Dim found = modelUpdates
                    Me.Post(Sub() ShowModelUpdatesButton(found))
                    stepTo("models", UpdatesForm.StepState.Updated, String.Format(Localizer.T("{0} model update(s) waiting"), modelUpdates.Count))
                Else
                    stepTo("models", UpdatesForm.StepState.UpToDate, Localizer.T("up to date"))
                End If
            Catch ex As Exception
                stepTo("models", UpdatesForm.StepState.Failed, ex.Message)
            End Try
        Else
            stepTo("models", UpdatesForm.StepState.Skipped, If(s.CheckModelUpdates, "", Localizer.T("not checked (Settings)")))
        End If

        AppCore.SaveSettings()
        ' Don't overwrite the "LocalMind … is installed" message.
        If _updatedExe Is Nothing Then SetStatus(If(engChanged.Count > 0, "🔧 " & String.Join(" · ", engChanged), Localizer.T("Everything is up to date")))
        ' 📋 the answer (Help → Check for updates), and the notice when the daily round installed a new engine:
        ' LocalMind, every engine with its version, release notes / what changed, model list and model updates
        If manual OrElse engChanged.Count > 0 Then
            Dim appLine = report.FirstOrDefault(Function(r) r.StartsWith("LocalMind "))
            Dim installed = EngineHistory.InstalledVersions()
            ' each program's changelog: LocalMind's CHANGELOG, an engine's release notes (or, when it was just
            ' updated, GitHub's comparison of the two versions)
            Dim links As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
                {"app", "https://github.com/polemarxos/LocalMind/blob/main/CHANGELOG.md"}}
            Dim changes As New List(Of (Name As String, Line As EngineChanges.EngineLine))()
            For Each k In {("llama", "llama"), ("sd", "stable-diffusion"), ("whisper", "whisper"), ("ffmpeg", "ffmpeg"), ("pandoc", "pandoc")}
                Dim kv = installed.FirstOrDefault(Function(x) x.Key.IndexOf(k.Item2, StringComparison.OrdinalIgnoreCase) >= 0)
                If kv.Key Is Nothing Then Continue For
                Dim line As New EngineChanges.EngineLine With {.Name = kv.Key, .Version = kv.Value, .OldVersion = If(oldOf.ContainsKey(kv.Key), oldOf(kv.Key), Nothing)}
                links(k.Item1) = EngineChanges.PageUrl(line)
                If line.OldVersion IsNot Nothing AndAlso k.Item1 <> "ffmpeg" Then changes.Add((kv.Key, line))
            Next
            Dim failed = states.Values.Where(Function(x) x.State = UpdatesForm.StepState.Failed).Count()
            Dim later = states.Values.Where(Function(x) x.State = UpdatesForm.StepState.Later).Count()
            Dim title = "LocalMind " & Updater.CurrentVersion.ToString(3) & "  —  " &
                        If(_updatedExe IsNot Nothing, Localizer.T("a new version is installed: restart to use it"),
                        If(appLine IsNot Nothing, String.Format(Localizer.T("{0} is available"), appLine),
                        If(engChanged.Count > 0, String.Format(Localizer.T("{0} engine(s) updated"), engChanged.Count),
                        If(failed > 0, Localizer.T("some checks failed"), If(later > 0, Localizer.T("some checks wait for GitHub's hourly limit"), Localizer.T("everything is up to date"))))))
            Dim note = If(Not manual OrElse engChanged.Count > 0,
                          Localizer.T("A new engine is tested the first time it is used: if it fails, LocalMind goes back to the version that worked."),
                          If(modelUpdates IsNot Nothing AndAlso modelUpdates.Count > 0, Localizer.T("To choose which models to update: Models → Model updates."), ""))
            If ui IsNot Nothing AndAlso Not ui.IsDisposed Then
                ' (the same list becomes the answer)
                ui.Finish(title, links, changes, note)
            ElseIf Not manual OrElse engChanged.Count > 0 Then
                ' (the daily round, or closed while checking: only an engine change is worth opening it again)
                Dim snapshot As List(Of KeyValuePair(Of String, (State As UpdatesForm.StepState, Detail As String)))
                SyncLock states
                    snapshot = states.ToList()
                End SyncLock
                Me.Post(Sub()
                            Using f As New UpdatesForm()
                                For Each st In snapshot
                                    f.SetStep(st.Key, st.Value.State, st.Value.Detail)
                                Next
                                f.Finish(title, links, changes, note)
                                f.ShowDialog(Me)
                            End Using
                        End Sub)
            End If
        End If
    End Function

    Private _btnModelUpdates As ToolStripButton
    Private _modelUpdatesFound As List(Of ModelUpdate)

    ''' <summary>A button in the status bar for the model updates found ("🔄 3 model updates"); a click opens the list.</summary>
    Private Sub ShowModelUpdatesButton(found As List(Of ModelUpdate))
        If _btnModelUpdates Is Nothing Then
            _btnModelUpdates = New ToolStripButton() With {.Tag = Theme.PrimaryTag, .Alignment = ToolStripItemAlignment.Right}
            AddHandler _btnModelUpdates.Click, Sub() ShowModelUpdates(_modelUpdatesFound)
            toolTop.Items.Insert(0, _btnModelUpdates)
        End If
        _btnModelUpdates.Text = "🔄 " & String.Format(Localizer.T("{0} model update(s)"), found.Count)
        _btnModelUpdates.ToolTipText = String.Join(vbCrLf, found.Select(Function(u) u.Title & " — " & u.Available))
        _modelUpdatesFound = found
        _btnModelUpdates.Visible = True
    End Sub

    Private Sub ShowModelUpdates(found As List(Of ModelUpdate))
        Using f As New ModelUpdatesForm(found)
            f.ShowDialog(Me)
        End Using
        If _btnModelUpdates IsNot Nothing Then _btnModelUpdates.Visible = False
    End Sub

    Private Shared Function Strip(v As String) As String
        Return If(v, "").Replace("✓", "").Trim()
    End Function

    ''' <summary>Downloads and installs a newer LocalMind in place; it is used from the next start.</summary>
    Private Async Function InstallAppUpdateQuietlyAsync(Optional progress As Action(Of String) = Nothing) As Task(Of String)
        If _updatedExe IsNot Nothing Then Return Nothing
        Dim info = Await Updater.CheckAsync(CancellationToken.None)
        Settings.LastUpdateCheck = DateTime.Now
        If info Is Nothing Then Return Nothing
        If Not AppPaths.IsPortable Then
            ' Installed copies (not portable) can't replace themselves: just tell the user.
            Me.Post(Sub() SetStatus($"LocalMind {info.Tag} is available — Help → Check for updates"))
            Return "LocalMind " & info.Tag
        End If
        progress?.Invoke(String.Format(Localizer.T("{0} found — waiting until the AI is idle…"), info.Tag))
        Await WaitUntilIdleAsync()
        Dim exe = Await Updater.InstallAsync(info, Sub(p)
                                                       SetStatus(Localizer.T("Downloading the LocalMind update…") & $" {p}%")
                                                       progress?.Invoke(String.Format(Localizer.T("downloading {0}…"), info.Tag) & $" {p}%")
                                                   End Sub, CancellationToken.None)
        _updatedExe = exe
        UpdateHistory.Add($"LocalMind: {Updater.CurrentVersion.ToString(3)} → {info.Tag.TrimStart("v"c)} ({Localizer.T("installed, used after a restart")})")
        Me.Post(Sub() ShowRestartForUpdate(info.Tag))
        Return "LocalMind " & info.Tag
    End Function

    Private Sub ShowRestartForUpdate(tag As String)
        SetStatus(String.Format(Localizer.T("LocalMind {0} is installed — it starts the next time you open LocalMind."), tag))
        If _btnRestartUpdate Is Nothing Then
            _btnRestartUpdate = New ToolStripButton(Localizer.T("🔄 Restart to update")) With {
                .Tag = Theme.PrimaryTag, .Alignment = ToolStripItemAlignment.Right,
                .ToolTipText = String.Format(Localizer.T("Restart now to use LocalMind {0}. Your chats and models are kept."), tag)}
            AddHandler _btnRestartUpdate.Click, Sub()
                                                    If _isGenerating Then
                                                        Localizer.Box(Me, "Wait for the current answer to finish.", "Update")
                                                        Return
                                                    End If
                                                    Updater.Restart(_updatedExe)
                                                    _reallyExit = True
                                                    Close()
                                                End Sub
            toolTop.Items.Insert(0, _btnRestartUpdate)
            _btnRestartUpdate.Alignment = ToolStripItemAlignment.Right
        End If
        Try
            _tray?.ShowBalloonTip(5000, "LocalMind", String.Format(Localizer.T("LocalMind {0} is installed — it starts the next time you open LocalMind."), tag), ToolTipIcon.Info)
        Catch
        End Try
    End Sub
End Class
