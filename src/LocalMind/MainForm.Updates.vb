Imports System
Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Newtonsoft.Json.Linq

' Keeps everything up to date: LocalMind installs its own updates (at the start, or in the background: used from the next
' start or right away with "Restart to update"); the model list refreshes itself; the AI engines (llama.cpp,
' stable-diffusion.cpp, whisper.cpp, ffmpeg) are checked and a notice offers their new versions.
Partial Class MainForm

    Private _btnRestartUpdate As ToolStripButton
    Private _updatedExe As String
    Private _autoUpdateStarted As Boolean
    Private _updatesUi As UpdatesForm

    ''' <summary>
    ''' The quiet round, shortly after every start and every 6 hours while LocalMind stays open (it often runs for days in
    ''' the tray): a new LocalMind is installed in the background (used after a restart); the model list is refreshed; the
    ''' AI engines are only checked — when one has a new version, a notice in the window offers to install it.
    ''' </summary>
    Private Sub AutoUpdateEverythingLater()
        If _autoUpdateStarted Then Return
        _autoUpdateStarted = True
        Dim unused = Task.Run(Async Function()
                                  ' (the window first: the checks wait until it is open and settled)
                                  Await Task.Delay(TimeSpan.FromSeconds(12))
                                  Dim first = True
                                  Do
                                      Try
                                          ' 1. LocalMind itself (the start screen did it, unless there was no internet then)
                                          If Not first OrElse Not StartupUpdates.Ran Then Await InstallAppUpdateQuietlyAsync()
                                          ' 2. the model list (a list of thousands: at most every 6 hours)
                                          If ModelCatalog.CacheIsStale() OrElse ModelCatalog.CacheAge() > TimeSpan.FromHours(6) Then
                                              Try
                                                  Await ModelCatalog.FetchLiveAsync(CancellationToken.None)
                                              Catch
                                              End Try
                                          End If
                                          ' 3. the engines: only checked, the user decides
                                          If _updatesUi Is Nothing OrElse _updatesUi.IsDisposed OrElse _updatesUi.Finished Then
                                              Dim found = Await EngineUpdater.CheckAsync(CancellationToken.None)
                                              AppCore.SaveSettings()
                                              If found.Count > 0 Then Me.Post(Sub() ShowEngineUpdatesNotice(found))
                                          End If
                                      Catch
                                      End Try
                                      first = False
                                      Await Task.Delay(TimeSpan.FromHours(6))
                                  Loop
                              End Function)
    End Sub

    Private _btnEngineUpdates As ToolStripButton
    Private _noticeShownFor As String = ""

    ''' <summary>
    ''' 🔄 Engines with a new version: a notice in the chat ("Update now" / "Later"), a button at the top that stays until
    ''' they are installed, and a note from the tray icon. The same versions are announced only once.
    ''' </summary>
    Private Sub ShowEngineUpdatesNotice(found As List(Of EngineUpdater.Available))
        If IsDisposed OrElse found.Count = 0 Then Return
        Dim key = String.Join("|", found.Select(Function(f) f.Key & "=" & f.Newer))
        Dim lines = found.Select(Function(f) If(String.IsNullOrEmpty(f.Installed), $"{f.Name}: {f.Newer}", $"{f.Name}: {f.Installed} → {f.Newer}")).ToList()
        If _btnEngineUpdates Is Nothing Then
            _btnEngineUpdates = New ToolStripButton() With {.Tag = Theme.PrimaryTag, .Alignment = ToolStripItemAlignment.Right}
            AddHandler _btnEngineUpdates.Click, Sub() OpenUpdatesWindow()
            toolTop.Items.Insert(0, _btnEngineUpdates)
            _btnEngineUpdates.Alignment = ToolStripItemAlignment.Right
        End If
        _btnEngineUpdates.Text = "🔄 " & String.Format(Localizer.T("Updates ({0})"), found.Count)
        _btnEngineUpdates.ToolTipText = String.Join(vbCrLf, lines) & vbCrLf & vbCrLf & Localizer.T("Click to install them.")
        _btnEngineUpdates.Visible = True
        If key = _noticeShownFor Then Return
        _noticeShownFor = key
        Dim notice As New JObject From {
            {"title", "🔄 " & If(found.Count = 1, Localizer.T("An update is available"), String.Format(Localizer.T("{0} updates are available"), found.Count))},
            {"lines", New JArray(lines)},
            {"now", Localizer.T("Update now")},
            {"later", Localizer.T("Later")}}
        Js($"showUpdates({notice.ToString(Newtonsoft.Json.Formatting.None)});")
        Try
            _tray?.ShowBalloonTip(6000, "LocalMind", String.Join(vbCrLf, lines), ToolTipIcon.Info)
        Catch
        End Try
    End Sub

    ''' <summary>The Updates window: checks everything again and installs what is new (Help → Check for updates, the notice).</summary>
    Private Sub OpenUpdatesWindow()
        ' (pressed again while checking: the same window comes to the front)
        If _updatesUi IsNot Nothing AndAlso Not _updatesUi.IsDisposed AndAlso Not _updatesUi.Finished Then
            _updatesUi.Activate()
            Return
        End If
        Js("hideUpdates();")
        If _btnEngineUpdates IsNot Nothing Then _btnEngineUpdates.Visible = False
        SetStatus(Localizer.T("Checking for updates…"))
        Dim ui = New UpdatesForm()
        _updatesUi = ui
        ui.Show(Me)
        Task.Run(Function() UpdateEverythingAsync(manual:=True, ui:=ui))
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

        ' 1. LocalMind itself (always: at every start, every 6 hours and with Help → Check for updates)
        stepTo("app", UpdatesForm.StepState.Busy, Localizer.T("checking…"))
        Try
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
        Catch ex As Exception
            failStep("app", "LocalMind", ex)
        End Try

        ' 2. AI engines (the same steps as on the start screen)
        Dim eng = Await EngineUpdater.RunAsync(stepTo, failStep, Sub(t) SetStatus(t))
        engChanged.AddRange(eng.Changed)
        For Each kv In eng.OldOf
            oldOf(kv.Key) = kv.Value
        Next
        report.AddRange(engChanged)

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

    ''' <summary>The engines the start screen updated: the Updates window with what changed in each.</summary>
    Private Sub ShowStartupChanges()
        Dim installed = EngineHistory.InstalledVersions()
        Dim links As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"app", "https://github.com/polemarxos/LocalMind/blob/main/CHANGELOG.md"}}
        Dim changes As New List(Of (Name As String, Line As EngineChanges.EngineLine))()
        For Each k In {("llama", "llama"), ("sd", "stable-diffusion"), ("whisper", "whisper"), ("ffmpeg", "ffmpeg"), ("pandoc", "pandoc")}
            Dim kv = installed.FirstOrDefault(Function(x) x.Key.IndexOf(k.Item2, StringComparison.OrdinalIgnoreCase) >= 0)
            If kv.Key Is Nothing Then Continue For
            Dim old As String = Nothing
            StartupUpdates.OldOf.TryGetValue(kv.Key, old)
            Dim line As New EngineChanges.EngineLine With {.Name = kv.Key, .Version = kv.Value, .OldVersion = old}
            links(k.Item1) = EngineChanges.PageUrl(line)
            If old IsNot Nothing AndAlso k.Item1 <> "ffmpeg" Then changes.Add((kv.Key, line))
        Next
        Dim title = "LocalMind " & Updater.CurrentVersion.ToString(3) & "  —  " & String.Format(Localizer.T("{0} engine(s) updated"), StartupUpdates.Changed.Count)
        Using f As New UpdatesForm()
            SyncLock StartupUpdates.States
                For Each st In StartupUpdates.States.Where(Function(x) x.Key <> "ui")
                    f.SetStep(st.Key, st.Value.State, st.Value.Detail)
                Next
            End SyncLock
            f.Finish(title, links, changes, Localizer.T("A new engine is tested the first time it is used: if it fails, LocalMind goes back to the version that worked."))
            f.ShowDialog(Me)
        End Using
    End Sub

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
