Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms

''' <summary>
''' 🧹 Disk space: every downloaded model (chat, picture / video, voice / music, LoRA) with the space deleting it frees,
''' which profiles use it and when it was last used — biggest first, so unused ones can be deleted safely.
''' </summary>
Public Class DiskSpaceForm
    Inherits Form

    Private Class Row
        Public Property Kind As String
        Public Property Name As String
        Public Property Bytes As Long
        Public Property UsedBy As New List(Of String)()
        Public Property UsedKey As String
        Public Property Delete As Action
        Public Property Files As New List(Of String)()
    End Class

    Private ReadOnly _list As New ListView() With {.Dock = DockStyle.Fill, .View = View.Details, .FullRowSelect = True, .CheckBoxes = True, .HideSelection = False}
    Private ReadOnly _status As Label

    Public Sub New()
        Text = "🧹 " & Localizer.T("Disk space")
        Size = New Size(980, 560)
        StartPosition = FormStartPosition.CenterParent
        Theme.ApplyForm(Me)
        Theme.StyleListView(_list)
        _list.Columns.Add(Localizer.T("Model"), 360)
        _list.Columns.Add(Localizer.T("Kind"), 110)
        _list.Columns.Add(Localizer.T("Frees"), 90, HorizontalAlignment.Right)
        _list.Columns.Add(Localizer.T("Used by"), 230)
        _list.Columns.Add(Localizer.T("Last used"), 120)
        _status = Theme.MakeLabel("", dim_:=True)
        _status.Dock = DockStyle.Top
        _status.AutoSize = False
        _status.Height = 48
        _status.Padding = New Padding(10, 8, 10, 8)
        Dim buttons As New FlowLayoutPanel() With {.FlowDirection = FlowDirection.RightToLeft, .AutoSize = True, .Dock = DockStyle.Bottom, .Padding = New Padding(8)}
        Dim btnClose = Theme.MakeButton(Localizer.T("Close"), width:=100)
        AddHandler btnClose.Click, Sub() Close()
        Dim btnDelete = Theme.MakeButton(Localizer.T("Delete ticked"), primary:=True, width:=150)
        AddHandler btnDelete.Click, Sub() DeleteTicked()
        Dim btnUnused = Theme.MakeButton(Localizer.T("Tick the unused ones"), width:=180)
        AddHandler btnUnused.Click, Sub()
                                        For Each it As ListViewItem In _list.Items
                                            it.Checked = CType(it.Tag, Row).UsedBy.Count = 0
                                        Next
                                    End Sub
        buttons.Controls.AddRange({btnClose, btnDelete, btnUnused})
        Controls.Add(_list)
        Controls.Add(_status)
        Controls.Add(buttons)
        AddHandler Shown, Sub() Fill()
    End Sub

    Private Shared Function SizeOf(files As IEnumerable(Of String)) As Long
        Dim total As Long = 0
        For Each f In files.Distinct(StringComparer.OrdinalIgnoreCase)
            Try
                If File.Exists(f) Then total += New FileInfo(f).Length
            Catch
            End Try
        Next
        Return total
    End Function

    Private Function Collect() As List(Of Row)
        Dim rows As New List(Of Row)()
        Dim profiles = ProfileLibrary.All()

        ' 💬 chat models
        Dim mainChat = AppCore.Settings.LastModel
        For Each m In AppCore.Library.All()
            Dim files = If(m.Files IsNot Nothing AndAlso m.Files.Count > 0, m.Files.Select(Function(f) Path.Combine(m.Folder, f)).ToList(), New List(Of String) From {m.MainFile})
            Dim r As New Row With {.Kind = "💬 " & Localizer.T("Chat"), .Name = m.DisplayName, .Files = files, .Bytes = If(m.SizeBytes > 0, m.SizeBytes, SizeOf(files)),
                                   .UsedKey = "llm:" & m.MainFile}
            If String.Equals(mainChat, m.DisplayName, StringComparison.OrdinalIgnoreCase) OrElse String.Equals(mainChat, m.ToString(), StringComparison.OrdinalIgnoreCase) Then
                r.UsedBy.Add(Localizer.T("main chat model"))
            End If
            Dim keep = m
            r.Delete = Sub() AppCore.Library.Delete(keep)
            rows.Add(r)
        Next

        ' 🖼 🎬 picture / video models
        For Each rc In MediaStudio.Recipes()
            Dim v = MediaStudio.InstalledVariant(rc)
            If v Is Nothing Then Continue For
            Dim files = MediaStudio.FilesOnlyFor(rc, v)
            Dim r As New Row With {.Kind = If(rc.IsVideo, "🎬 " & Localizer.T("Video"), "🖼 " & Localizer.T("Picture")), .Name = rc.Name & " · " & v.Label,
                                   .Files = files, .Bytes = SizeOf(files), .UsedKey = "media:" & rc.Id}
            r.UsedBy.AddRange(profiles.Where(Function(p) p.Model = rc.Id).Select(Function(p) "⭐ " & p.Name))
            ' (tools aren't in profiles: upscaling and background removal use them directly)
            If rc.Kind = "upscale" Then r.UsedBy.Add(Localizer.T("🔍 Upscale"))
            If rc.Kind = "tool" Then r.UsedBy.Add(Localizer.T("🛠 tool") & " · " & rc.Name)
            If rc.Kind = "upscale" OrElse rc.Kind = "tool" Then r.Kind = "🛠 " & Localizer.T("Tool")
            Dim kr = rc, kv = v
            r.Delete = Sub() MediaStudio.DeleteVariant(kr, kv)
            rows.Add(r)
        Next

        ' 🗣 🎵 voice / music models
        For Each am In AudioStudio.Models()
            If Not AudioStudio.IsInstalled(am) Then Continue For
            Dim files = {am.Model, am.Mmproj}.Where(Function(f) f IsNot Nothing).Select(Function(f) AudioStudio.LocalPath(f)).ToList()
            Dim r As New Row With {.Kind = If(am.Kind = "music", "🎵 " & Localizer.T("Songs"), "🗣 " & Localizer.T("Voice")), .Name = am.Name,
                                   .Files = files, .Bytes = SizeOf(files), .UsedKey = "audio:" & am.Id}
            r.UsedBy.AddRange(profiles.Where(Function(p) p.Model = am.Id).Select(Function(p) "⭐ " & p.Name))
            Dim ka = am
            r.Delete = Sub() AudioStudio.Delete(ka)
            rows.Add(r)
        Next

        ' 🧩 LoRAs
        For Each l In LoraLibrary.All()
            Dim r As New Row With {.Kind = "🧩 LoRA", .Name = l.Name, .Files = New List(Of String) From {l.FullPath}, .Bytes = SizeOf({l.FullPath}),
                                   .UsedKey = "lora:" & l.Name}
            r.UsedBy.AddRange(profiles.Where(Function(p) p.Loras.Any(Function(x) x.Name.Equals(l.Name, StringComparison.OrdinalIgnoreCase))).Select(Function(p) "⭐ " & p.Name))
            If l.Enabled Then r.UsedBy.Add(Localizer.T("ticked in My LoRAs"))
            Dim kl = l
            r.Delete = Sub() LoraLibrary.Delete(kl)
            rows.Add(r)
        Next
        Return rows.OrderByDescending(Function(x) x.Bytes).ToList()
    End Function

    Private Sub Fill()
        Cursor = Cursors.WaitCursor
        Try
            Dim rows = Collect()
            _list.BeginUpdate()
            _list.Items.Clear()
            For Each r In rows
                Dim used = ModelFiles.LastUsedAt(r.UsedKey)
                Dim it As New ListViewItem(r.Name) With {.Tag = r}
                it.SubItems.Add(r.Kind)
                it.SubItems.Add(Downloader.FormatBytes(r.Bytes))
                it.SubItems.Add(If(r.UsedBy.Count = 0, "—", String.Join(", ", r.UsedBy)))
                it.SubItems.Add(If(used.HasValue, used.Value.ToString("d"), Localizer.T("not since this was added")))
                If r.UsedBy.Count = 0 Then it.ForeColor = Theme.CText Else it.ForeColor = Theme.CDim
                _list.Items.Add(it)
            Next
            _list.EndUpdate()
            Dim total = rows.Sum(Function(r) r.Bytes)
            Dim unused = rows.Where(Function(r) r.UsedBy.Count = 0).Sum(Function(r) r.Bytes)
            Dim free = ""
            Try
                free = " · " & String.Format(Localizer.T("{0} free on the drive"), Downloader.FormatBytes(New DriveInfo(Path.GetPathRoot(AppCore.Settings.EffectiveModelsFolder)).AvailableFreeSpace))
            Catch
            End Try
            _status.Text = String.Format(Localizer.T("Your models use {0}; {1} of it is in models no profile uses."), Downloader.FormatBytes(total), Downloader.FormatBytes(unused)) & free & vbCrLf &
                           Localizer.T("The Frees column leaves out files other models still need (shared VAEs, text encoders). Deleted models can be downloaded again.")
        Finally
            Cursor = Cursors.Default
        End Try
    End Sub

    Private Sub DeleteTicked()
        Dim ticked = _list.Items.Cast(Of ListViewItem)().Where(Function(i) i.Checked).Select(Function(i) CType(i.Tag, Row)).ToList()
        If ticked.Count = 0 Then Return
        Dim inUse = ticked.Where(Function(r) r.UsedBy.Count > 0).ToList()
        Dim msg = String.Format(Localizer.T("Delete {0} model(s) and free {1}?"), ticked.Count, Downloader.FormatBytes(ticked.Sum(Function(r) r.Bytes)))
        If inUse.Count > 0 Then
            msg &= vbCrLf & vbCrLf & "⚠ " & Localizer.T("These are still used — their profiles won't work until you pick another model or download them again:") & vbCrLf &
                   String.Join(vbCrLf, inUse.Select(Function(r) "  " & r.Name & "  (" & String.Join(", ", r.UsedBy) & ")"))
        End If
        If Localizer.Box(Me, msg, Localizer.T("Disk space"), MessageBoxButtons.OKCancel, If(inUse.Count > 0, MessageBoxIcon.Warning, MessageBoxIcon.Question)) <> DialogResult.OK Then Return
        Dim errors As New List(Of String)()
        For Each r In ticked
            Try
                r.Delete.Invoke()
                For Each f In r.Files
                    ModelFiles.ForgetFile(f)
                Next
            Catch ex As Exception
                errors.Add(r.Name & ": " & ex.Message)
            End Try
        Next
        Fill()
        If errors.Count > 0 Then Localizer.Box(Me, Localizer.T("Some couldn't be deleted (in use?):") & vbCrLf & String.Join(vbCrLf, errors), Localizer.T("Disk space"))
    End Sub
End Class
