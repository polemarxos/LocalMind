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

    ''' <summary>Starts the quiet update round shortly after every start.</summary>
    Private Sub AutoUpdateEverythingLater()
        If _autoUpdateStarted Then Return
        _autoUpdateStarted = True
        Dim unused = Task.Run(Async Function()
                                  Try
                                      Await Task.Delay(TimeSpan.FromSeconds(15))
                                      Await WaitUntilIdleAsync()
                                      Await UpdateEverythingAsync(manual:=False)
                                  Catch
                                  End Try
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

    ''' <summary>Updates the app, the engines and the model list. Manual = Help → Check for updates.</summary>
    Private Async Function UpdateEverythingAsync(manual As Boolean) As Task
        Dim report As New List(Of String)
        Dim engineChanges As New List(Of String)()
        Dim s = Settings

        ' 1. LocalMind itself
        ' Checked at every start (and with Help → Check for updates).
        If manual OrElse s.CheckForUpdates Then
            If s.AutoInstallUpdates OrElse manual Then
                Dim r = Await InstallAppUpdateQuietlyAsync()
                If r IsNot Nothing Then report.Add(r)
            Else
                Me.Post(Async Sub() Await CheckUpdatesAsync(manual:=False))
            End If
        End If

        ' 2. AI engines (only the ones that are installed)
        ' ("Stay on the engine versions that work": only Help → Check for updates updates them)
        If manual OrElse (s.AutoUpdateEngines AndAlso Not s.KeepWorkingEngines) Then
            Dim status As Action(Of String) = Sub(t) SetStatus(t)
            Try
                If s.Backend = BackendKind.BuiltIn AndAlso AppCore.Engine.IsInstalled() Then
                    Dim before = AppCore.Engine.InstalledVersion(AppCore.Engine.EffectiveVariant)
                    Dim prog As New Progress(Of (Text As String, Percent As Integer))(Sub(p) SetStatus(p.Text))
                    Dim tag = Await AppCore.Engine.InstallAsync(prog, CancellationToken.None)
                    If tag <> before Then report.Add("llama.cpp " & tag)
                End If
            Catch ex As Exception
                report.Add("⚠ llama.cpp: " & ex.Message)
            End Try
            Dim engBefore = EngineHistory.InstalledVersions()
            For Each u In {("stable-diffusion.cpp", CType(Function() If(s.EnableImages, MediaStudio.UpdateEngineAsync(status, CancellationToken.None), Task.CompletedTask), Func(Of Task))),
                           ("whisper.cpp", CType(Function() Voice.UpdateWhisperAsync(status, CancellationToken.None), Func(Of Task))),
                           ("ffmpeg", CType(Function() VideoTools.UpdateAsync(status, CancellationToken.None), Func(Of Task)))}
                Try
                    Await u.Item2()
                Catch ex As Exception
                    report.Add($"⚠ {u.Item1}: {ex.Message}")
                End Try
            Next
            s.LastEngineCheck = DateTime.Now
            ' 🔧 what changed, said even in the quiet daily round (e.g. to try LoRAs again on a new engine)
            Dim engAfter = EngineHistory.InstalledVersions()
            For Each kv In engAfter
                Dim was As String = Nothing
                engBefore.TryGetValue(kv.Key, was)
                If Strip(was) <> Strip(kv.Value) Then engineChanges.Add($"{kv.Key}: {If(Strip(was) = "", "—", Strip(was))} → {Strip(kv.Value)}")
            Next
            report.AddRange(engineChanges)
        End If

        ' 3. the list of chat models
        If manual OrElse ModelCatalog.CacheIsStale() Then
            Try
                Dim list = Await ModelCatalog.FetchLiveAsync(CancellationToken.None)
                If manual Then report.Add(Localizer.T("Model list") & $": {list.Count}")
            Catch
            End Try
        End If

        ' 4. 🔄 updated versions of the downloaded models (weekly, or now with Update everything): the user decides
        Dim modelUpdates As List(Of ModelUpdate) = Nothing
        If s.CheckModelUpdates AndAlso (manual OrElse (DateTime.Now - s.LastModelUpdateCheck).TotalDays >= 7) Then
            Try
                modelUpdates = Await ModelFiles.CheckAsync(Nothing, CancellationToken.None)
                s.LastModelUpdateCheck = DateTime.Now
                If modelUpdates.Count > 0 Then
                    report.Add(String.Format(Localizer.T("{0} model update(s) — Models → Model updates"), modelUpdates.Count))
                    Dim found = modelUpdates
                    Me.Post(Sub() ShowModelUpdatesButton(found))
                End If
            Catch
            End Try
        End If

        AppCore.SaveSettings()
        ' Don't overwrite the "LocalMind … is installed" message.
        If _updatedExe Is Nothing Then SetStatus(If(engineChanges.Count > 0, "🔧 " & String.Join(" · ", engineChanges), Localizer.T("Everything is up to date")))
        If Not manual AndAlso engineChanges.Count > 0 Then
            Me.Post(Sub() Localizer.Box(Me, Localizer.T("New engine versions are installed:") & vbCrLf & vbCrLf & String.Join(vbCrLf, engineChanges) & vbCrLf & vbCrLf &
                                            Localizer.T("A new engine is tested the first time it is used: if it fails, LocalMind goes back to the version that worked. Settings → Built-in engine shows the versions."),
                                            "LocalMind", MessageBoxButtons.OK, MessageBoxIcon.Information))
        End If
        If manual Then
            ' 📋 the answer: LocalMind, every engine with its version (what changed), the model list, model updates
            Dim lines As New List(Of String)()
            Dim appLine = report.FirstOrDefault(Function(r) r.StartsWith("LocalMind "))
            lines.Add("LocalMind " & Updater.CurrentVersion.ToString(3) &
                      If(_updatedExe IsNot Nothing, "  →  " & Localizer.T("a new version is installed: restart to use it (🔄 Restart to update)"),
                      If(appLine IsNot Nothing, "  →  " & String.Format(Localizer.T("{0} is available"), appLine), "  ✓ " & Localizer.T("latest"))))
            lines.Add("")
            lines.Add(Localizer.T("Engines:"))
            For Each kv In EngineHistory.InstalledVersions()
                Dim changed = engineChanges.FirstOrDefault(Function(c) c.StartsWith(kv.Key & ":"))
                lines.Add("  " & kv.Key & ": " & kv.Value & If(changed IsNot Nothing, "   (" & Localizer.T("updated now") & ")", ""))
            Next
            lines.AddRange(report.Where(Function(r) r.StartsWith("⚠") OrElse r.StartsWith("llama.cpp ")).Select(Function(r) "  " & r))
            lines.Add("")
            lines.AddRange(report.Where(Function(r) r.StartsWith(Localizer.T("Model list"))))
            lines.Add(If(modelUpdates Is Nothing, Localizer.T("Model updates: not checked (Settings → Chat)"),
                         If(modelUpdates.Count = 0, Localizer.T("Your downloaded models are up to date."),
                            String.Format(Localizer.T("{0} model update(s) waiting — Models → Model updates"), modelUpdates.Count))))
            Me.Post(Sub() Localizer.Box(Me, String.Join(vbCrLf, lines), Localizer.T("Updates"), MessageBoxButtons.OK, MessageBoxIcon.Information))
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
    Private Async Function InstallAppUpdateQuietlyAsync() As Task(Of String)
        If _updatedExe IsNot Nothing Then Return Nothing
        Dim info = Await Updater.CheckAsync(CancellationToken.None)
        Settings.LastUpdateCheck = DateTime.Now
        If info Is Nothing Then Return Nothing
        If Not AppPaths.IsPortable Then
            ' Installed copies (not portable) can't replace themselves: just tell the user.
            Me.Post(Sub() SetStatus($"LocalMind {info.Tag} is available — Help → Check for updates"))
            Return "LocalMind " & info.Tag
        End If
        Await WaitUntilIdleAsync()
        Dim exe = Await Updater.InstallAsync(info, Sub(p) SetStatus(Localizer.T("Downloading the LocalMind update…") & $" {p}%"), CancellationToken.None)
        _updatedExe = exe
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
