Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Linq
Imports System.Threading
Imports System.Windows.Forms

''' <summary>
''' The answer of Help → Check for updates (and the notice when the daily check installs a new engine): LocalMind and
''' every engine with its version, a link to each one's release notes, and for what was just updated the list of its
''' changes (from GitHub).
''' </summary>
Public Class UpdatesForm
    Inherits Form

    Public Sub New(appLine As String, engines As List(Of EngineChanges.EngineLine), footer As IEnumerable(Of String))
        Text = Localizer.T("Updates")
        Size = New Size(760, 560)
        StartPosition = FormStartPosition.CenterParent
        Theme.ApplyForm(Me)
        Dim t As New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 1, .AutoScroll = True, .Padding = New Padding(16, 12, 16, 8)}
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))

        ' LocalMind
        Dim head As New FlowLayoutPanel() With {.AutoSize = True, .WrapContents = False, .Margin = New Padding(0, 0, 0, 10)}
        head.Controls.Add(Theme.MakeLabel(appLine, bold:=True))
        head.Controls.Add(Link(Localizer.T("changelog ↗"), "https://github.com/polemarxos/LocalMind/blob/main/CHANGELOG.md"))
        t.Controls.Add(head)

        ' the engines: version · release notes / what changed
        t.Controls.Add(Theme.MakeLabel(Localizer.T("Engines"), bold:=True))
        For Each e In engines
            Dim row As New FlowLayoutPanel() With {.AutoSize = True, .WrapContents = False, .Margin = New Padding(10, 2, 0, 2)}
            Dim updated = Not String.IsNullOrEmpty(e.OldVersion)
            row.Controls.Add(Theme.MakeLabel(e.Name & ":  " & e.Version.Replace("✓", "").Trim() &
                                             If(updated, "   ⬆ " & String.Format(Localizer.T("updated from {0}"), e.OldVersion.Replace("✓", "").Trim()), "")))
            Dim url = EngineChanges.PageUrl(e)
            If url IsNot Nothing Then row.Controls.Add(Link(If(updated, Localizer.T("what changed ↗"), Localizer.T("release notes ↗")), url))
            t.Controls.Add(row)
            If updated Then
                ' the changes themselves, read from GitHub after the window opens
                Dim box As New TextBox() With {.Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical, .Width = 680, .Height = 150,
                                               .BackColor = Theme.CRaised, .ForeColor = Theme.CText, .BorderStyle = BorderStyle.None,
                                               .Margin = New Padding(28, 0, 0, 8), .Text = Localizer.T("Reading the changes from GitHub…")}
                t.Controls.Add(box)
                Dim line = e
                AddHandler Shown, Async Sub()
                                      Dim changes = Await EngineChanges.ChangesAsync(line, 40, CancellationToken.None)
                                      If box.IsDisposed Then Return
                                      box.Text = If(changes.Count = 0, Localizer.T("(the list of changes couldn't be read — use the link above)"),
                                                    String.Join(Environment.NewLine, changes.Select(Function(c) "•  " & c)))
                                  End Sub
            End If
        Next

        ' model list, model updates…
        Dim f = If(footer, Enumerable.Empty(Of String)()).Where(Function(x) Not String.IsNullOrWhiteSpace(x)).ToList()
        If f.Count > 0 Then
            Dim lbl = Theme.MakeLabel(String.Join(Environment.NewLine, f))
            lbl.Margin = New Padding(0, 12, 0, 0)
            t.Controls.Add(lbl)
        End If

        Dim buttons As New FlowLayoutPanel() With {.FlowDirection = FlowDirection.RightToLeft, .AutoSize = True, .Dock = DockStyle.Bottom, .Padding = New Padding(8)}
        Dim ok = Theme.MakeButton("OK", primary:=True, width:=100)
        AddHandler ok.Click, Sub() Close()
        buttons.Controls.Add(ok)
        AcceptButton = ok
        Controls.Add(t)
        Controls.Add(buttons)
    End Sub

    Private Shared Function Link(text As String, url As String) As LinkLabel
        Dim l As New LinkLabel() With {.Text = text, .AutoSize = True, .LinkColor = Theme.CAccent, .ActiveLinkColor = Theme.CAccent, .Margin = New Padding(12, 3, 0, 0)}
        AddHandler l.LinkClicked, Sub() ModelManagerForm.OpenUrl(url)
        Return l
    End Function
End Class
