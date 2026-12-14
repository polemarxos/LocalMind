Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Linq
Imports System.Threading
Imports System.Windows.Forms

''' <summary>
''' Help → Check for updates (and the notice when the daily check installs a new engine): one list — LocalMind, each
''' engine, the model list and your downloaded models — each line with its state (waiting, checking, downloading 45 %,
''' ✓ up to date, ⬆ updated, skipped, ⚠ failed). When the check ends the same list stays, every program gets a
''' "changelog ↗" link, and under it the changes of what was just updated (read from GitHub).
''' </summary>
Public Class UpdatesForm
    Inherits Form

    ''' <summary>The steps of a check, in order.</summary>
    Public Shared ReadOnly StepKeys As String() = {"app", "llama", "sd", "whisper", "ffmpeg", "pandoc", "list", "models"}

    Public Enum StepState
        Waiting
        Busy
        UpToDate
        Updated
        Skipped
        Failed
        ''' <summary>A newer version is out than the one installed (not installed yet).</summary>
        Newer
        ''' <summary>Not checked now (GitHub's hourly limit): checked again later.</summary>
        Later
    End Enum

    Private Class Row
        Public Icon As Label
        Public Detail As Label
        Public LinkCell As FlowLayoutPanel
        Public State As StepState = StepState.Waiting
    End Class

    Private ReadOnly _t As TableLayoutPanel
    Private ReadOnly _title As Label
    Private ReadOnly _note As Label
    Private ReadOnly _ok As Button
    Private ReadOnly _rows As New Dictionary(Of String, Row)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _spinner As New System.Windows.Forms.Timer() With {.Interval = 120}
    Private _spin As Integer
    Private Shared ReadOnly SpinFrames As String() = {"◐", "◓", "◑", "◒"}

    ''' <summary>True once the check has ended.</summary>
    Public ReadOnly Property Finished As Boolean

    Public Sub New()
        Text = Localizer.T("Updates")
        Size = New Size(920, 480)
        MinimumSize = New Size(640, 380)
        StartPosition = FormStartPosition.Manual
        ShowInTaskbar = False
        MinimizeBox = False
        Theme.ApplyForm(Me)
        _t = New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 1, .AutoScroll = True, .Padding = New Padding(18, 14, 18, 8)}
        _t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))

        _title = Theme.MakeLabel(Localizer.T("Checking for updates…"), bold:=True)
        _t.Controls.Add(_title)

        Dim grid As New TableLayoutPanel() With {.AutoSize = True, .ColumnCount = 4, .Margin = New Padding(4, 10, 0, 0)}
        grid.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 30))
        grid.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 290))
        grid.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 340))
        grid.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        For Each k In StepKeys
            Dim icon = Theme.MakeLabel("○", dim_:=True)
            icon.Font = New Font(Theme.UiFont.FontFamily, 11.0!)
            icon.Margin = New Padding(0, 5, 0, 5)
            Dim name = Theme.MakeLabel(StepName(k))
            name.Margin = New Padding(0, 7, 8, 5)
            Dim detail = Theme.MakeLabel(Localizer.T("waiting"), dim_:=True)
            detail.Margin = New Padding(0, 7, 8, 5)
            detail.MaximumSize = New Size(330, 0)
            Dim cell As New FlowLayoutPanel() With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .WrapContents = False, .Margin = New Padding(0, 4, 0, 0)}
            grid.Controls.AddRange({icon, name, detail, cell})
            _rows(k) = New Row With {.Icon = icon, .Detail = detail, .LinkCell = cell}
        Next
        _t.Controls.Add(grid)

        _note = Theme.MakeLabel(Localizer.T("You can close this window: the check goes on in the background."), dim_:=True)
        _note.Margin = New Padding(0, 16, 0, 0)
        _note.MaximumSize = New Size(740, 0)
        _t.Controls.Add(_note)

        Dim buttons As New FlowLayoutPanel() With {.FlowDirection = FlowDirection.RightToLeft, .AutoSize = True, .Dock = DockStyle.Bottom, .Padding = New Padding(8)}
        _ok = Theme.MakeButton(Localizer.T("Close"), primary:=True, width:=100)
        AddHandler _ok.Click, Sub() Close()
        buttons.Controls.Add(_ok)
        ' 📜 what was updated, and when (also the updates installed at start)
        Dim history = Theme.MakeButton(Localizer.T("History"), width:=100)
        AddHandler history.Click, Sub() ShowHistory()
        buttons.Controls.Add(history)
        AcceptButton = _ok
        CancelButton = _ok
        Controls.Add(_t)
        Controls.Add(buttons)
        AddHandler _spinner.Tick, AddressOf Spin
        AddHandler FormClosed, Sub() _spinner.Stop()
        _spinner.Start()
    End Sub

    ''' <summary>In the middle of LocalMind's window (also when shown without waiting for it to close).</summary>
    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        Try
            Dim area = If(Owner IsNot Nothing, Owner.Bounds, Screen.PrimaryScreen.WorkingArea)
            Dim scr = Screen.FromRectangle(area).WorkingArea
            Dim x = area.Left + (area.Width - Width) \ 2, y = area.Top + (area.Height - Height) \ 2
            Location = New Point(Math.Max(scr.Left, Math.Min(x, scr.Right - Width)), Math.Max(scr.Top, Math.Min(y, scr.Bottom - Height)))
        Catch
        End Try
    End Sub

    Private Shared Function StepName(key As String) As String
        Select Case key
            Case "app" : Return "LocalMind"
            Case "llama" : Return Localizer.T("Chat (llama.cpp)")
            Case "sd" : Return Localizer.T("Pictures & video (stable-diffusion.cpp)")
            Case "whisper" : Return Localizer.T("Speech to text (whisper.cpp)")
            Case "ffmpeg" : Return "FFmpeg"
            Case "pandoc" : Return Localizer.T("Document export (pandoc)")
            Case "list" : Return Localizer.T("Model list")
            Case "models" : Return Localizer.T("Your downloaded models")
            Case Else : Return key
        End Select
    End Function

    ''' <summary>Thread-safe: one line of the list.</summary>
    Public Sub SetStep(key As String, state As StepState, Optional detail As String = Nothing)
        If IsDisposed Then Return
        If InvokeRequired Then
            Try
                BeginInvoke(Sub() SetStep(key, state, detail))
            Catch
            End Try
            Return
        End If
        Dim row As Row = Nothing
        If Not _rows.TryGetValue(key, row) Then Return
        row.State = state
        Select Case state
            Case StepState.Waiting : row.Icon.Text = "○" : row.Icon.ForeColor = Theme.CDim
            Case StepState.Busy : row.Icon.Text = SpinFrames(_spin) : row.Icon.ForeColor = Theme.CAccent
            Case StepState.UpToDate : row.Icon.Text = "✓" : row.Icon.ForeColor = Theme.CGood
            Case StepState.Updated : row.Icon.Text = "⬆" : row.Icon.ForeColor = Theme.CGood
            Case StepState.Skipped : row.Icon.Text = "–" : row.Icon.ForeColor = Theme.CDim
            Case StepState.Failed : row.Icon.Text = "⚠" : row.Icon.ForeColor = Theme.CWarn
            Case StepState.Newer : row.Icon.Text = "●" : row.Icon.ForeColor = Theme.CAccent
            Case StepState.Later : row.Icon.Text = "⏳" : row.Icon.ForeColor = Theme.CDim
        End Select
        If detail IsNot Nothing Then row.Detail.Text = detail.Replace(vbCr, " ").Replace(vbLf, " ")
        row.Detail.ForeColor = If(state = StepState.Updated OrElse state = StepState.Busy OrElse state = StepState.Newer, Theme.CText, Theme.CDim)
    End Sub

    Private Sub Spin(sender As Object, e As EventArgs)
        _spin = (_spin + 1) Mod SpinFrames.Length
        For Each r In _rows.Values
            If r.State = StepState.Busy Then r.Icon.Text = SpinFrames(_spin)
        Next
    End Sub

    ''' <summary>
    ''' Thread-safe: the check has ended. The list stays; title = the outcome, links = (step → changelog address),
    ''' changes = the engines just updated (their list of changes is read from GitHub and shown under the list).
    ''' </summary>
    Public Sub Finish(title As String, links As Dictionary(Of String, String), changes As List(Of (Name As String, Line As EngineChanges.EngineLine)), note As String)
        If IsDisposed Then Return
        If InvokeRequired Then
            Try
                BeginInvoke(Sub() Finish(title, links, changes, note))
            Catch
            End Try
            Return
        End If
        _Finished = True
        _spinner.Stop()
        ' (a line still waiting was not part of this check)
        For Each kv In _rows
            If kv.Value.State = StepState.Waiting OrElse kv.Value.State = StepState.Busy Then SetStep(kv.Key, StepState.Skipped, "")
        Next
        _title.Text = title
        For Each kv In links
            Dim row As Row = Nothing
            If kv.Value Is Nothing OrElse Not _rows.TryGetValue(kv.Key, row) Then Continue For
            row.LinkCell.Controls.Clear()
            row.LinkCell.Controls.Add(Link(Localizer.T("changelog ↗"), kv.Value))
        Next
        ' ↩ an engine with a previous version that worked here: it can be put back by hand (a new one that works
        ' but is worse — slower songs, different pictures)
        For Each k In {"llama", "sd"}
            Dim row As Row = Nothing
            If Not _rows.TryGetValue(k, row) Then Continue For
            Dim info = PreviousOf(k)
            If info.Dir Is Nothing OrElse Not EngineHistory.HasPrevious(info.Dir) Then Continue For
            Dim prevVer = Strip(EngineHistory.Version(EngineHistory.PrevDir(info.Dir)))
            Dim key = k
            Dim back As LinkLabel = Nothing
            back = Link("↩ " & Localizer.T("previous version"), Nothing)
            AddHandler back.LinkClicked, Async Sub() Await GoBackAsync(key, info.Dir, info.Name, prevVer, back)
            row.LinkCell.Controls.Add(back)
        Next

        _t.SuspendLayout()
        _t.Controls.Remove(_note)
        For Each c In If(changes, New List(Of (Name As String, Line As EngineChanges.EngineLine))())
            Dim head = Theme.MakeLabel(String.Format(Localizer.T("What changed in {0}"), c.Name), bold:=True)
            head.Margin = New Padding(0, 16, 0, 4)
            _t.Controls.Add(head)
            Dim box As New TextBox() With {.Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical, .Width = 730, .Height = 150,
                                           .BackColor = Theme.CRaised, .ForeColor = Theme.CText, .BorderStyle = BorderStyle.None,
                                           .Margin = New Padding(4, 0, 0, 4), .Text = Localizer.T("Reading the changes from GitHub…")}
            _t.Controls.Add(box)
            Dim line = c.Line
            Dim fill As Action = Async Sub()
                                     Dim list = Await EngineChanges.ChangesAsync(line, 40, CancellationToken.None)
                                     If box.IsDisposed Then Return
                                     box.Text = If(list.Count = 0, Localizer.T("(the list of changes couldn't be read — use the changelog link above)"),
                                                   String.Join(Environment.NewLine, list.Select(Function(x) "•  " & x)))
                                 End Sub
            If Visible Then fill() Else AddHandler Shown, Sub() fill()
        Next
        If Not String.IsNullOrWhiteSpace(note) Then
            _note.Text = note
            _t.Controls.Add(_note)
        End If
        _t.ResumeLayout()
        ' (room for the lists of changes)
        If changes IsNot Nothing AndAlso changes.Count > 0 Then Height = Math.Min(Screen.FromControl(Me).WorkingArea.Height - 40, Height + 200 * changes.Count)
        _ok.Text = "OK"
    End Sub

    Private Sub ShowHistory()
        Dim lines = UpdateHistory.Recent()
        Using f As New Form() With {.Text = Localizer.T("Update history"), .Size = New Size(760, 440), .StartPosition = FormStartPosition.CenterParent,
                                    .ShowInTaskbar = False, .MinimizeBox = False}
            Theme.ApplyForm(f)
            Dim box As New TextBox() With {.Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical, .Dock = DockStyle.Fill, .WordWrap = False,
                                           .BackColor = Theme.CRaised, .ForeColor = Theme.CText, .BorderStyle = BorderStyle.None, .Font = New Font("Consolas", 9.5!),
                                           .Text = If(lines.Count = 0, Localizer.T("Nothing has been updated yet."), String.Join(Environment.NewLine, lines))}
            Dim pad As New Panel() With {.Dock = DockStyle.Fill, .Padding = New Padding(14, 12, 14, 4)}
            pad.Controls.Add(box)
            Dim bar As New FlowLayoutPanel() With {.Dock = DockStyle.Bottom, .FlowDirection = FlowDirection.RightToLeft, .AutoSize = True, .Padding = New Padding(8)}
            Dim ok = Theme.MakeButton("OK", primary:=True, width:=100)
            AddHandler ok.Click, Sub() f.Close()
            bar.Controls.Add(ok)
            f.AcceptButton = ok
            f.CancelButton = ok
            f.Controls.Add(pad)
            f.Controls.Add(bar)
            box.SelectionStart = 0
            f.ShowDialog(Me)
        End Using
    End Sub

    Private Shared Function Strip(v As String) As String
        Return If(v, "").Replace("✓", "").Trim()
    End Function

    ''' <summary>An engine's folder and its name in the version history (llama/cuda13, sd/cuda13).</summary>
    Private Shared Function PreviousOf(key As String) As (Dir As String, Name As String)
        Try
            Select Case key
                Case "llama"
                    Return (AppCore.Engine.VariantDir(), "llama/" & AppCore.Engine.EffectiveVariant)
                Case "sd"
                    Dim d = MediaStudio.EngineDir()
                    Return (d, "sd/" & IO.Path.GetFileName(d))
            End Select
        Catch
        End Try
        Return (Nothing, Nothing)
    End Function

    ''' <summary>↩ Puts the engine's previous version back (asks first; not while it is working).</summary>
    Private Async Function GoBackAsync(key As String, dir As String, name As String, prevVer As String, link As LinkLabel) As Task
        Dim cur = Strip(EngineHistory.Version(dir))
        If MessageBox.Show(Me, String.Format(Localizer.T("Go back to {0}?{2}{2}{1} will not be installed again; the next newer version will be."), prevVer, cur, Environment.NewLine),
                           Localizer.T("Previous version"), MessageBoxButtons.OKCancel, MessageBoxIcon.Question) <> DialogResult.OK Then Return
        If MediaStudio.IsBusy OrElse AudioStudio.IsBusy OrElse AppCore.Engine.ActiveRequests > 0 Then
            MessageBox.Show(Me, Localizer.T("The AI is working right now. Try again when it has finished."), Localizer.T("Previous version"), MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        link.Enabled = False
        ' (the chat engine is stopped first: its files are in use while it runs; it starts again with the next message)
        If key = "llama" Then
            Try
                Await AppCore.Engine.StopAsync()
            Catch
            End Try
        End If
        If EngineHistory.GoBack(dir, name) Then
            SetStep(key, StepState.Updated, cur & "  →  " & prevVer & "  ·  " & Localizer.T("went back"))
            link.Text = "✓ " & Localizer.T("went back")
        Else
            link.Enabled = True
            MessageBox.Show(Me, Localizer.T("Couldn't go back: the engine's files are in use. Close LocalMind's other windows and try again."), Localizer.T("Previous version"), MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End If
    End Function

    Private Shared Function Link(text As String, url As String) As LinkLabel
        Dim l As New LinkLabel() With {.Text = text, .AutoSize = True, .UseMnemonic = False, .LinkColor = Theme.CAccent, .ActiveLinkColor = Theme.CAccentHover,
                                       .Margin = New Padding(0, 0, 14, 0)}
        If url IsNot Nothing Then AddHandler l.LinkClicked, Sub() ModelManagerForm.OpenUrl(url)
        Return l
    End Function
End Class
