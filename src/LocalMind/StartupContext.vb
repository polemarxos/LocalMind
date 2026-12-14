Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Text.RegularExpressions
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>What the start screen updated, for the main window (it shows what changed, and waits 6 hours for the next round).</summary>
Public Module StartupUpdates
    Public Property Ran As Boolean
    Public Property Changed As New List(Of String)()
    Public Property OldOf As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
    Public Property States As New Dictionary(Of String, (State As UpdatesForm.StepState, Detail As String))()
End Module

''' <summary>
''' The start screen: LocalMind does not open until it has checked and installed its updates — LocalMind itself, each
''' AI engine, the model list — each shown on its own line with what it is doing (downloading 45 % · 54 MB of 120 MB ·
''' 8 MB/s · 8 s left). Without an internet connection the checks are skipped and LocalMind opens at once.
''' </summary>
Public Class StartupContext
    Inherits ApplicationContext

    Private ReadOnly _splash As SplashForm

    Public Sub New()
        If Environment.GetEnvironmentVariable("LOCALMIND_NOSPLASH") = "1" Then
            MainForm = New MainForm()
            Return
        End If
        _splash = New SplashForm()
        AddHandler _splash.Shown, Async Sub() Await RunAsync()
        _splash.Show()
    End Sub

    Private Shared Async Function Within(t As Task, seconds As Integer) As Task(Of Boolean)
        Dim done = Await Task.WhenAny(t, Task.Delay(TimeSpan.FromSeconds(seconds)))
        Return done Is t AndAlso Not t.IsFaulted
    End Function

    ''' <summary>Can GitHub be reached? (a connection to github.com in at most 4 seconds)</summary>
    Private Shared Async Function OnlineAsync() As Task(Of Boolean)
        Try
            Using c As New Net.Sockets.TcpClient()
                Dim connect = c.ConnectAsync("github.com", 443)
                Return Await Within(connect, 4) AndAlso c.Connected
            End Using
        Catch
            Return False
        End Try
    End Function

    Private Async Function RunAsync() As Task
        Dim s = AppCore.Settings
        Dim preview = Environment.GetEnvironmentVariable("LOCALMIND_PREVIEW") IsNot Nothing
        Dim stepTo = Sub(key As String, st As UpdatesForm.StepState, detail As String)
                         SyncLock StartupUpdates.States
                             StartupUpdates.States(key) = (st, detail)
                         End SyncLock
                         _splash.SetStep(key, st, detail)
                     End Sub
        Dim failStep = Sub(key As String, name As String, ex As Exception)
                           If GitHubApi.IsRateLimit(ex) Then
                               stepTo(key, UpdatesForm.StepState.Later, ex.Message)
                           Else
                               stepTo(key, UpdatesForm.StepState.Failed, If(GitHubApi.ConnectionProblem(ex), ex.Message))
                           End If
                       End Sub

        _splash.Headline(Localizer.T("Checking for updates…"))
        stepTo("app", UpdatesForm.StepState.Busy, Localizer.T("checking the internet connection…"))
        Dim online = Not preview AndAlso Await OnlineAsync()
        If Not online Then
            ' (no internet: nothing to check — LocalMind opens straight away)
            Dim why = If(preview, Localizer.T("off (preview)"), Localizer.T("skipped — no internet connection"))
            For Each k In {"app", "llama", "sd", "whisper", "ffmpeg", "list"}
                stepTo(k, UpdatesForm.StepState.Skipped, why)
            Next
        Else
            StartupUpdates.Ran = True
            ' 1. LocalMind
            stepTo("app", UpdatesForm.StepState.Busy, Localizer.T("checking…"))
            Try
                Dim info = Await Updater.CheckAsync(CancellationToken.None)
                s.LastUpdateCheck = DateTime.Now
                If info IsNot Nothing AndAlso AppPaths.IsPortable Then
                    Dim exe = Await Updater.InstallAsync(info, Sub(p) stepTo("app", UpdatesForm.StepState.Busy,
                                                                             String.Format(Localizer.T("downloading {0}…"), info.Tag) & $" {p}%"), CancellationToken.None)
                    UpdateHistory.Add($"LocalMind: {Updater.CurrentVersion.ToString(3)} → {info.Tag.TrimStart("v"c)}")
                    AppCore.SaveSettings()
                    stepTo("app", UpdatesForm.StepState.Updated, String.Format(Localizer.T("{0} installed — starting it…"), info.Tag))
                    Await Task.Delay(800)
                    Updater.Restart(exe)
                    ExitThread()
                    Return
                ElseIf info IsNot Nothing Then
                    stepTo("app", UpdatesForm.StepState.Newer, String.Format(Localizer.T("{0} is available"), info.Tag))
                ElseIf Updater.LastLimit IsNot Nothing Then
                    stepTo("app", UpdatesForm.StepState.Later, Updater.LastLimit)
                Else
                    stepTo("app", UpdatesForm.StepState.UpToDate, String.Format(Localizer.T("{0} — up to date"), Updater.CurrentVersion.ToString(3)))
                End If
            Catch ex As Exception
                failStep("app", "LocalMind", ex)
            End Try

            ' 2. the AI engines (only the ones installed)
            Try
                Dim eng = Await EngineUpdater.RunAsync(stepTo, failStep, Nothing)
                StartupUpdates.Changed = eng.Changed
                StartupUpdates.OldOf = eng.OldOf
            Catch
            End Try

            ' 3. the model list (the whole list at most every 6 hours)
            If ModelCatalog.CacheIsStale() OrElse ModelCatalog.CacheAge() > TimeSpan.FromHours(6) Then
                stepTo("list", UpdatesForm.StepState.Busy, Localizer.T("downloading the list of models…"))
                Try
                    Dim fetch = ModelCatalog.FetchLiveAsync(CancellationToken.None)
                    If Await Within(fetch, 40) Then
                        stepTo("list", UpdatesForm.StepState.UpToDate, String.Format(Localizer.T("{0} models"), fetch.Result.Count))
                    ElseIf fetch.IsFaulted AndAlso TypeOf fetch.Exception?.InnerException Is ModelCatalog.KeptListException Then
                        stepTo("list", UpdatesForm.StepState.Later, fetch.Exception.InnerException.Message)
                    Else
                        stepTo("list", UpdatesForm.StepState.Skipped, Localizer.T("continues in the background"))
                    End If
                Catch ex As Exception
                    stepTo("list", UpdatesForm.StepState.Failed, If(GitHubApi.ConnectionProblem(ex), ex.Message))
                End Try
            Else
                stepTo("list", UpdatesForm.StepState.UpToDate, String.Format(Localizer.T("{0} models"), ModelCatalog.SavedCount()) & "  ·  " &
                       String.Format(Localizer.T("refreshed {0}"), EngineChanges.Age(DateTime.Now - ModelCatalog.CacheAge())))
            End If
            AppCore.SaveSettings()
        End If

        ' first start: the recommended models (or "set up myself") before the app opens; closing it closes LocalMind
        Dim openModels = False
        If Not s.FirstRunDone AndAlso s.Backend = BackendKind.BuiltIn AndAlso AppCore.Library.All().Count = 0 AndAlso Not preview Then
            _splash.Hide()
            If Not s.FeaturesAsked Then
                Using ff As New FeaturesForm()
                    ff.ShowDialog()
                End Using
            End If
            Dim choice As String
            Using f As New SetupForm(Localizer.T("Welcome! Download the recommended models for your PC?"), welcome:=True)
                f.ShowDialog()
                choice = f.Choice
            End Using
            If choice = "" Then
                AppCore.SaveSettings()
                _splash.Close()
                ExitThread()
                Return
            End If
            s.FirstRunDone = True
            AppCore.SaveSettings()
            openModels = (choice = "manual")
            _splash.Show()
        End If

        ' 4. the interface
        _splash.Headline(Localizer.T("Opening LocalMind…"))
        stepTo("ui", UpdatesForm.StepState.Busy, Localizer.T("loading…"))
        Dim main As New MainForm() With {.Opacity = 0, .OpenModelsAfterLoad = openModels}
        main.Show()
        Await Within(main.LoadDone.Task, 90)
        stepTo("ui", UpdatesForm.StepState.UpToDate, Localizer.T("ready"))
        If main.IsDisposed Then
            ' (closed while loading)
            _splash.Close()
            ExitThread()
            Return
        End If

        ' the chat model is not loaded here: it loads with the first message (no memory used until then)
        Await Task.Delay(250)
        MainForm = main
        main.Opacity = 1
        main.Activate()
        _splash.Close()
    End Function
End Class

''' <summary>The start screen: logo, then one line for each thing checked, with its state and what it is doing.</summary>
Public Class SplashForm
    Inherits Form

    Private Class Line
        Public Key As String
        Public Name As String
        Public State As UpdatesForm.StepState = UpdatesForm.StepState.Waiting
        Public Detail As String = ""
        Public Percent As Integer = -1
    End Class

    Private ReadOnly _lines As New List(Of Line)()
    Private _headline As String = ""
    Private ReadOnly _spin As New System.Windows.Forms.Timer() With {.Interval = 80}
    Private _tick As Integer
    Private Shared ReadOnly PercentRx As New Regex("(\d{1,3})\s?%", RegexOptions.Compiled)

    Private Const RowH As Integer = 40
    Private Const Top0 As Integer = 112

    Public Sub New()
        FormBorderStyle = FormBorderStyle.None
        StartPosition = FormStartPosition.CenterScreen
        BackColor = Theme.CPanel
        ShowInTaskbar = True
        Text = "LocalMind"
        DoubleBuffered = True
        Try
            Icon = Theme.AppIcon()
        Catch
        End Try
        For Each k In {("app", "LocalMind"), ("llama", "Chat (llama.cpp)"), ("sd", "Pictures & video (stable-diffusion.cpp)"),
                       ("whisper", "Speech to text (whisper.cpp)"), ("ffmpeg", "FFmpeg"), ("list", "Model list"), ("ui", "Interface")}
            _lines.Add(New Line With {.Key = k.Item1, .Name = If(k.Item1 = "app" OrElse k.Item1 = "ffmpeg", k.Item2, Localizer.T(k.Item2))})
        Next
        Size = New Size(720, Top0 + _lines.Count * RowH + 70)
        AddHandler _spin.Tick, Sub()
                                   _tick += 1
                                   If _lines.Any(Function(l) l.State = UpdatesForm.StepState.Busy) Then Invalidate()
                               End Sub
        _spin.Start()
    End Sub

    Protected Overrides ReadOnly Property CreateParams As CreateParams
        Get
            Dim cp = MyBase.CreateParams
            cp.ClassStyle = cp.ClassStyle Or &H20000     ' drop shadow
            Return cp
        End Get
    End Property

    Public Sub Headline(text As String)
        Ui(Sub() _headline = text)
    End Sub

    ''' <summary>Thread-safe: one line's state and what it is doing (a "45%" in it draws its progress bar).</summary>
    Public Sub SetStep(key As String, state As UpdatesForm.StepState, detail As String)
        Ui(Sub()
               Dim l = _lines.FirstOrDefault(Function(x) x.Key = key)
               If l Is Nothing Then Return
               l.State = state
               l.Detail = If(detail, "").Replace(vbCr, " ").Replace(vbLf, " ")
               Dim m = PercentRx.Match(l.Detail)
               l.Percent = If(state = UpdatesForm.StepState.Busy AndAlso m.Success, Math.Min(100, Integer.Parse(m.Groups(1).Value)), -1)
           End Sub)
    End Sub

    Private Sub Ui(a As Action)
        If IsDisposed Then Return
        Try
            If InvokeRequired Then
                BeginInvoke(Sub()
                                a()
                                Invalidate()
                            End Sub)
            Else
                a()
                Invalidate()
            End If
        Catch
        End Try
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias
        g.TextRenderingHint = Drawing.Text.TextRenderingHint.ClearTypeGridFit
        Using b As New SolidBrush(Theme.CPanel) : g.FillRectangle(b, ClientRectangle) : End Using
        Using b As New SolidBrush(Theme.CAccent) : g.FillRectangle(b, 0, 0, Width, 4) : End Using
        Using p As New Pen(Theme.CBorder) : g.DrawRectangle(p, 0, 0, Width - 1, Height - 1) : End Using
        Try
            Using ic = Theme.AppIcon(48)
                g.DrawIcon(ic, New Rectangle(32, 30, 48, 48))
            End Using
        Catch
        End Try
        Using big As New Font(Theme.UiFont.FontFamily, 20, FontStyle.Bold)
            TextRenderer.DrawText(g, "LocalMind", big, New Point(92, 26), Theme.CText)
        End Using
        TextRenderer.DrawText(g, Localizer.T("Private AI on your PC") & "  ·  " & Updater.CurrentVersion.ToString(3), Theme.UiFont, New Point(95, 62), Theme.CDim)
        TextRenderer.DrawText(g, _headline, Theme.BoldFont, New Point(34, Top0 - 26), Theme.CText)

        Dim nameW = 290
        Dim y = Top0
        For Each l In _lines
            Dim glyph As String, col As Color
            Select Case l.State
                Case UpdatesForm.StepState.Busy : glyph = "◐◓◑◒"(_tick \ 2 Mod 4) : col = Theme.CAccent
                Case UpdatesForm.StepState.UpToDate : glyph = "✓" : col = Theme.CGood
                Case UpdatesForm.StepState.Updated : glyph = "⬆" : col = Theme.CGood
                Case UpdatesForm.StepState.Newer : glyph = "●" : col = Theme.CAccent
                Case UpdatesForm.StepState.Failed : glyph = "⚠" : col = Theme.CWarn
                Case UpdatesForm.StepState.Later : glyph = "⏳" : col = Theme.CDim
                Case UpdatesForm.StepState.Skipped : glyph = "–" : col = Theme.CDim
                Case Else : glyph = "○" : col = Theme.CDim
            End Select
            Dim busy = l.State = UpdatesForm.StepState.Busy
            TextRenderer.DrawText(g, glyph, Theme.BoldFont, New Rectangle(30, y, 24, 22), col, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
            TextRenderer.DrawText(g, l.Name, If(busy, Theme.BoldFont, Theme.UiFont), New Rectangle(60, y + 2, nameW - 10, 20),
                                  If(l.State = UpdatesForm.StepState.Waiting, Theme.CDim, Theme.CText), TextFormatFlags.EndEllipsis)
            Dim detailRect As New Rectangle(60 + nameW, y + 3, Width - 60 - nameW - 30, 18)
            TextRenderer.DrawText(g, If(l.State = UpdatesForm.StepState.Waiting, Localizer.T("waiting"), l.Detail), Theme.SmallFont, detailRect,
                                  If(busy OrElse l.State = UpdatesForm.StepState.Updated OrElse l.State = UpdatesForm.StepState.Newer, Theme.CText, Theme.CDim),
                                  TextFormatFlags.EndEllipsis)
            ' the download's progress under its line
            If busy Then
                Dim bar As New Rectangle(60 + nameW, y + 24, detailRect.Width, 5)
                Using p = Theme.Rounded(bar, 2), b As New SolidBrush(Theme.CRaised) : g.FillPath(b, p) : End Using
                Dim w As Single
                Dim x0 As Single = bar.X
                If l.Percent >= 0 Then
                    w = CSng(bar.Width * l.Percent / 100.0)
                Else
                    ' (no percentage yet: a moving piece)
                    w = bar.Width * 0.25F
                    x0 = bar.X + CSng((bar.Width - w) * (0.5 + 0.5 * Math.Sin(_tick / 8.0)))
                End If
                If w > 1 Then
                    Using p = Theme.Rounded(New RectangleF(x0, bar.Y, w, bar.Height), 2), b As New SolidBrush(Theme.CAccent) : g.FillPath(b, p) : End Using
                End If
            End If
            y += RowH
        Next

        ' how far the whole start is
        Dim finished = _lines.Where(Function(l) l.State <> UpdatesForm.StepState.Waiting AndAlso l.State <> UpdatesForm.StepState.Busy).Count()
        Dim running = _lines.FirstOrDefault(Function(l) l.State = UpdatesForm.StepState.Busy)
        Dim part = If(running Is Nothing, 0.0, If(running.Percent >= 0, running.Percent / 100.0, 0.3))
        Dim pct = Math.Min(1.0, (finished + part) / _lines.Count)
        Dim total As New Rectangle(34, Height - 40, Width - 68, 8)
        Using p = Theme.Rounded(total, 4), b As New SolidBrush(Theme.CRaised) : g.FillPath(b, p) : End Using
        If pct > 0.01 Then
            Using p = Theme.Rounded(New RectangleF(total.X, total.Y, CSng(total.Width * pct), total.Height), 4), b As New SolidBrush(Theme.CAccent) : g.FillPath(b, p) : End Using
        End If
    End Sub

    Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
        _spin.Stop()
        MyBase.OnFormClosed(e)
    End Sub
End Class
