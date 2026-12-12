Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Linq
Imports System.Threading
Imports System.Windows.Forms

''' <summary>
''' Help → Check for updates (and the notice when the daily check installs a new engine).
''' While checking: a list of what is being checked (LocalMind, each engine, the model list, your models), each line with
''' its state — waiting, checking, downloading 45 %, up to date, updated, failed.
''' Then the answer: LocalMind and every engine with its version, a link to each one's release notes, and for what was
''' just updated the list of its changes (from GitHub).
''' </summary>
Public Class UpdatesForm
    Inherits Form

    ''' <summary>The steps of a check, in order.</summary>
    Public Shared ReadOnly StepKeys As String() = {"app", "llama", "sd", "whisper", "ffmpeg", "list", "models"}

    Public Enum StepState
        Waiting
        Busy
        UpToDate
        Updated
        Skipped
        Failed
    End Enum

    Private ReadOnly _t As TableLayoutPanel
    Private ReadOnly _ok As Button
    Private ReadOnly _rows As New Dictionary(Of String, (Icon As Label, Detail As Label))(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _spinner As New System.Windows.Forms.Timer() With {.Interval = 120}
    Private _spin As Integer
    Private Shared ReadOnly SpinFrames As String() = {"◐", "◓", "◑", "◒"}

    ''' <summary>True once the answer is shown.</summary>
    Public ReadOnly Property Finished As Boolean

    Private Sub New(dummy As Boolean)
        Text = Localizer.T("Updates")
        Size = New Size(760, 560)
        StartPosition = FormStartPosition.CenterParent
        ShowInTaskbar = False
        Theme.ApplyForm(Me)
        _t = New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 1, .AutoScroll = True, .Padding = New Padding(16, 12, 16, 8)}
        _t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        Dim buttons As New FlowLayoutPanel() With {.FlowDirection = FlowDirection.RightToLeft, .AutoSize = True, .Dock = DockStyle.Bottom, .Padding = New Padding(8)}
        _ok = Theme.MakeButton("OK", primary:=True, width:=100)
        AddHandler _ok.Click, Sub() Close()
        buttons.Controls.Add(_ok)
        AcceptButton = _ok
        CancelButton = _ok
        Controls.Add(_t)
        Controls.Add(buttons)
        AddHandler _spinner.Tick, AddressOf Spin
        AddHandler FormClosed, Sub() _spinner.Stop()
    End Sub

    ''' <summary>The answer straight away (the daily check's notice).</summary>
    Public Sub New(appLine As String, engines As List(Of EngineChanges.EngineLine), footer As IEnumerable(Of String))
        Me.New(True)
        BuildResult(appLine, engines, footer)
    End Sub

    ''' <summary>The list of what is being checked; <see cref="SetStep"/> moves it on, <see cref="ShowResult"/> ends it.</summary>
    Public Shared Function Checking() As UpdatesForm
        Dim f As New UpdatesForm(True)
        f.BuildChecklist()
        Return f
    End Function

    Private Shared Function StepName(key As String) As String
        Select Case key
            Case "app" : Return "LocalMind"
            Case "llama" : Return Localizer.T("Chat (llama.cpp)")
            Case "sd" : Return Localizer.T("Pictures & video (stable-diffusion.cpp)")
            Case "whisper" : Return Localizer.T("Speech to text (whisper.cpp)")
            Case "ffmpeg" : Return "FFmpeg"
            Case "list" : Return Localizer.T("Model list")
            Case "models" : Return Localizer.T("Your downloaded models")
            Case Else : Return key
        End Select
    End Function

    Private Sub BuildChecklist()
        _t.Controls.Add(Theme.MakeLabel(Localizer.T("Checking for updates…"), bold:=True))
        Dim grid As New TableLayoutPanel() With {.AutoSize = True, .ColumnCount = 3, .Margin = New Padding(6, 10, 0, 0)}
        grid.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 30))
        grid.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 290))
        grid.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        For Each k In StepKeys
            Dim icon = Theme.MakeLabel("○", dim_:=True)
            icon.Font = New Font(Theme.UiFont.FontFamily, 11.0!)
            icon.Margin = New Padding(0, 5, 0, 5)
            Dim name = Theme.MakeLabel(StepName(k))
            name.Margin = New Padding(0, 7, 8, 5)
            Dim detail = Theme.MakeLabel(Localizer.T("waiting"), dim_:=True)
            detail.Margin = New Padding(0, 7, 0, 5)
            detail.MaximumSize = New Size(380, 0)
            grid.Controls.AddRange({icon, name, detail})
            _rows(k) = (icon, detail)
        Next
        _t.Controls.Add(grid)
        Dim note = Theme.MakeLabel(Localizer.T("You can close this window: the check goes on in the background."), dim_:=True)
        note.Margin = New Padding(0, 16, 0, 0)
        _t.Controls.Add(note)
        _ok.Text = Localizer.T("Close")
        _spinner.Start()
    End Sub

    ''' <summary>Thread-safe: one line of the checklist.</summary>
    Public Sub SetStep(key As String, state As StepState, Optional detail As String = Nothing)
        If IsDisposed Then Return
        If InvokeRequired Then
            Try
                BeginInvoke(Sub() SetStep(key, state, detail))
            Catch
            End Try
            Return
        End If
        Dim row As (Icon As Label, Detail As Label) = Nothing
        If Not _rows.TryGetValue(key, row) Then Return
        row.Icon.Tag = If(state = StepState.Busy, "spin", Nothing)
        Select Case state
            Case StepState.Waiting : row.Icon.Text = "○" : row.Icon.ForeColor = Theme.CDim
            Case StepState.Busy : row.Icon.Text = SpinFrames(_spin) : row.Icon.ForeColor = Theme.CAccent
            Case StepState.UpToDate : row.Icon.Text = "✓" : row.Icon.ForeColor = Theme.CGood
            Case StepState.Updated : row.Icon.Text = "⬆" : row.Icon.ForeColor = Theme.CGood
            Case StepState.Skipped : row.Icon.Text = "–" : row.Icon.ForeColor = Theme.CDim
            Case StepState.Failed : row.Icon.Text = "⚠" : row.Icon.ForeColor = Theme.CWarn
        End Select
        If detail IsNot Nothing Then row.Detail.Text = detail.Replace(vbCr, " ").Replace(vbLf, " ")
        row.Detail.ForeColor = If(state = StepState.Updated OrElse state = StepState.Busy, Theme.CText, Theme.CDim)
    End Sub

    Private Sub Spin(sender As Object, e As EventArgs)
        _spin = (_spin + 1) Mod SpinFrames.Length
        For Each r In _rows.Values
            If TryCast(r.Icon.Tag, String) = "spin" Then r.Icon.Text = SpinFrames(_spin)
        Next
    End Sub

    ''' <summary>Thread-safe: replaces the checklist with the answer.</summary>
    Public Sub ShowResult(appLine As String, engines As List(Of EngineChanges.EngineLine), footer As IEnumerable(Of String))
        If IsDisposed Then Return
        If InvokeRequired Then
            Try
                BeginInvoke(Sub() ShowResult(appLine, engines, footer))
            Catch
            End Try
            Return
        End If
        _spinner.Stop()
        _rows.Clear()
        _t.SuspendLayout()
        For Each c In _t.Controls.Cast(Of Control)().ToList()
            c.Dispose()
        Next
        _t.Controls.Clear()
        _t.RowStyles.Clear()
        BuildResult(appLine, engines, footer)
        _t.ResumeLayout()
        Localizer.Apply(Me)
        Theme.Recolor(Me)
        _ok.Text = "OK"
        Activate()
    End Sub

    Private Sub BuildResult(appLine As String, engines As List(Of EngineChanges.EngineLine), footer As IEnumerable(Of String))
        _Finished = True
        ' LocalMind
        Dim head As New FlowLayoutPanel() With {.AutoSize = True, .WrapContents = False, .Margin = New Padding(0, 0, 0, 10)}
        head.Controls.Add(Theme.MakeLabel(appLine, bold:=True))
        head.Controls.Add(Link(Localizer.T("changelog ↗"), "https://github.com/polemarxos/LocalMind/blob/main/CHANGELOG.md"))
        _t.Controls.Add(head)

        ' the engines: version · release notes / what changed
        _t.Controls.Add(Theme.MakeLabel(Localizer.T("Engines"), bold:=True))
        For Each e In engines
            Dim row As New FlowLayoutPanel() With {.AutoSize = True, .WrapContents = False, .Margin = New Padding(10, 2, 0, 2)}
            Dim updated = Not String.IsNullOrEmpty(e.OldVersion)
            row.Controls.Add(Theme.MakeLabel(e.Name & ":  " & e.Version.Replace("✓", "").Trim() &
                                             If(updated, "   ⬆ " & String.Format(Localizer.T("updated from {0}"), e.OldVersion.Replace("✓", "").Trim()), "")))
            Dim url = EngineChanges.PageUrl(e)
            If url IsNot Nothing Then row.Controls.Add(Link(If(updated, Localizer.T("what changed ↗"), Localizer.T("release notes ↗")), url))
            _t.Controls.Add(row)
            If updated Then
                ' the changes themselves, read from GitHub
                Dim box As New TextBox() With {.Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical, .Width = 680, .Height = 150,
                                               .BackColor = Theme.CRaised, .ForeColor = Theme.CText, .BorderStyle = BorderStyle.None,
                                               .Margin = New Padding(28, 0, 0, 8), .Text = Localizer.T("Reading the changes from GitHub…")}
                _t.Controls.Add(box)
                Dim line = e
                Dim fill As Action = Async Sub()
                                         Dim changes = Await EngineChanges.ChangesAsync(line, 40, CancellationToken.None)
                                         If box.IsDisposed Then Return
                                         box.Text = If(changes.Count = 0, Localizer.T("(the list of changes couldn't be read — use the link above)"),
                                                       String.Join(Environment.NewLine, changes.Select(Function(c) "•  " & c)))
                                     End Sub
                If Visible Then fill() Else AddHandler Shown, Sub() fill()
            End If
        Next

        ' model list, model updates…
        Dim f = If(footer, Enumerable.Empty(Of String)()).Where(Function(x) Not String.IsNullOrWhiteSpace(x)).ToList()
        If f.Count > 0 Then
            Dim lbl = Theme.MakeLabel(String.Join(Environment.NewLine, f))
            lbl.Margin = New Padding(0, 12, 0, 0)
            _t.Controls.Add(lbl)
        End If
    End Sub

    Private Shared Function Link(text As String, url As String) As LinkLabel
        Dim l As New LinkLabel() With {.Text = text, .AutoSize = True, .LinkColor = Theme.CAccent, .ActiveLinkColor = Theme.CAccent, .Margin = New Padding(12, 3, 0, 0)}
        AddHandler l.LinkClicked, Sub() ModelManagerForm.OpenUrl(url)
        Return l
    End Function
End Class
