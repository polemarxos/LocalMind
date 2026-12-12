Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>
''' 🔄 Model updates: the downloaded models that changed on Hugging Face or have a newer version on Civitai. Tick the
''' ones to update; each new file is downloaded and checked before the old one is deleted. "Skip" stops offering that
''' version.
''' </summary>
Public Class ModelUpdatesForm
    Inherits Form

    Private ReadOnly _list As New ListView() With {.Dock = DockStyle.Fill, .View = View.Details, .FullRowSelect = True, .CheckBoxes = True, .HideSelection = False}
    Private ReadOnly _status As Label
    Private ReadOnly _btnUpdate As Button, _btnSkip As Button, _btnCheck As Button
    Private _updates As List(Of ModelUpdate)
    Private _busy As Boolean

    Public Sub New(Optional found As List(Of ModelUpdate) = Nothing)
        Text = "🔄 " & Localizer.T("Model updates")
        Size = New Size(900, 460)
        StartPosition = FormStartPosition.CenterParent
        Theme.ApplyForm(Me)
        Theme.StyleListView(_list)
        _list.Columns.Add(Localizer.T("Model"), 330)
        _list.Columns.Add(Localizer.T("You have"), 170)
        _list.Columns.Add(Localizer.T("Available"), 250)
        _list.Columns.Add(Localizer.T("Download"), 90, HorizontalAlignment.Right)

        _status = Theme.MakeLabel("", dim_:=True)
        _status.Dock = DockStyle.Top
        _status.Padding = New Padding(10, 8, 10, 8)
        _status.AutoSize = False
        _status.Height = 52

        Dim buttons As New FlowLayoutPanel() With {.FlowDirection = FlowDirection.RightToLeft, .AutoSize = True, .Dock = DockStyle.Bottom, .Padding = New Padding(8)}
        Dim btnClose = Theme.MakeButton(Localizer.T("Later"), width:=100)
        AddHandler btnClose.Click, Sub() Close()
        _btnUpdate = Theme.MakeButton(Localizer.T("Update ticked"), primary:=True, width:=150)
        AddHandler _btnUpdate.Click, Async Sub() Await UpdateTickedAsync()
        _btnSkip = Theme.MakeButton(Localizer.T("Skip ticked"), width:=130)
        AddHandler _btnSkip.Click, Sub() SkipTicked()
        _btnCheck = Theme.MakeButton(Localizer.T("Check now"), width:=120)
        AddHandler _btnCheck.Click, Async Sub() Await CheckAsync()
        buttons.Controls.AddRange({btnClose, _btnUpdate, _btnSkip, _btnCheck})

        Controls.Add(_list)
        Controls.Add(_status)
        Controls.Add(buttons)
        AddHandler FormClosing, Sub(s, e)
                                    If _busy Then
                                        e.Cancel = True
                                        _status.Text = Localizer.T("Wait for the update to finish (it continues in Downloads if you stop it there).")
                                    End If
                                End Sub
        If found IsNot Nothing Then Fill(found) Else AddHandler Shown, Async Sub() Await CheckAsync()
    End Sub

    Private Sub Fill(found As List(Of ModelUpdate))
        _updates = found
        _list.Items.Clear()
        For Each u In found
            Dim it As New ListViewItem(If(u.Kind = "newer", "🆕 ", "♻ ") & u.Title) With {.Tag = u, .Checked = True}
            it.SubItems.Add(u.Current)
            it.SubItems.Add(u.Available)
            it.SubItems.Add(If(u.Size > 0, Downloader.FormatBytes(u.Size), "?"))
            it.ToolTipText = u.RelPath
            _list.Items.Add(it)
        Next
        _list.ShowItemToolTips = True
        _status.Text = If(found.Count = 0, Localizer.T("All your downloaded models are up to date."),
                          String.Format(Localizer.T("{0} update(s). ♻ = the same file, changed by its maker · 🆕 = a newer version. The new file is downloaded and checked first; only then is the old one deleted, and profiles move to the new one."), found.Count))
        _btnUpdate.Enabled = found.Count > 0
        _btnSkip.Enabled = found.Count > 0
    End Sub

    Private Async Function CheckAsync() As Task
        If _busy Then Return
        _busy = True
        SetButtons(False)
        Try
            _status.Text = Localizer.T("Checking your models…")
            Dim found = Await Task.Run(Function() ModelFiles.CheckAsync(Sub(t) Me.Post(Sub() _status.Text = Localizer.T("Checking your models…") & " " & t), CancellationToken.None))
            AppCore.Settings.LastModelUpdateCheck = DateTime.Now
            AppCore.SaveSettings()
            Fill(found)
        Catch ex As Exception
            _status.Text = "⚠ " & ex.Message
        Finally
            _busy = False
            SetButtons(True)
        End Try
    End Function

    Private Function Ticked() As List(Of ModelUpdate)
        Return _list.Items.Cast(Of ListViewItem)().Where(Function(i) i.Checked).Select(Function(i) CType(i.Tag, ModelUpdate)).ToList()
    End Function

    Private Sub SkipTicked()
        Dim t = Ticked()
        If t.Count = 0 Then Return
        For Each u In t
            ModelFiles.SkipUpdate(u)
        Next
        Fill(_updates.Except(t).ToList())
        _status.Text = String.Format(Localizer.T("{0} update(s) skipped: they won't be offered again (a later version will)."), t.Count)
    End Sub

    Private Async Function UpdateTickedAsync() As Task
        Dim t = Ticked()
        If t.Count = 0 OrElse _busy Then Return
        Dim total = t.Sum(Function(u) Math.Max(0L, u.Size))
        If Localizer.Box(Me, String.Format(Localizer.T("Update {0} model(s)? About {1} will be downloaded. Each old file is deleted only after its new one is downloaded and checked."), t.Count, Downloader.FormatBytes(total)),
                         Localizer.T("Model updates"), MessageBoxButtons.OKCancel, MessageBoxIcon.Question) <> DialogResult.OK Then Return
        _busy = True
        SetButtons(False)
        Dim lines As New List(Of String)()
        Dim done As New List(Of ModelUpdate)()
        For Each u In t
            Try
                _status.Text = "🔄 " & u.Title & "…"
                Dim line = Await ModelFiles.ApplyAsync(u, Sub(p, txt) Me.Post(Sub() _status.Text = $"🔄 {u.Title} · {txt}"), CancellationToken.None)
                lines.Add("✔ " & line)
                done.Add(u)
            Catch ex As OperationCanceledException
                lines.Add("✖ " & u.Title & ": " & Localizer.T("stopped"))
            Catch ex As Exception
                lines.Add("⚠ " & u.Title & ": " & ex.Message)
                FailureLog.Write("(model update) " & u.Title, u.RelPath, ex)
            End Try
        Next
        _busy = False
        SetButtons(True)
        Fill(_updates.Except(done).ToList())
        Localizer.Box(Me, String.Join(vbCrLf, lines), Localizer.T("Model updates"), MessageBoxButtons.OK, MessageBoxIcon.Information)
    End Function

    Private Sub SetButtons(enabled As Boolean)
        _btnUpdate.Enabled = enabled AndAlso _list.Items.Count > 0
        _btnSkip.Enabled = enabled AndAlso _list.Items.Count > 0
        _btnCheck.Enabled = enabled
    End Sub
End Class
