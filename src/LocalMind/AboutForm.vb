Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Linq
Imports System.Windows.Forms

''' <summary>Help → About: the app (icon, name, version), its components and their versions, links, and copy details.</summary>
Public Class AboutForm
    Inherits Form

    Private Const Repo As String = "https://github.com/polemarxos/LocalMind"

    Public Sub New()
        Text = Localizer.T("About LocalMind")
        FormBorderStyle = FormBorderStyle.FixedDialog
        MaximizeBox = False
        MinimizeBox = False
        ShowInTaskbar = False
        StartPosition = FormStartPosition.CenterParent
        ClientSize = New Size(560, 440)
        Theme.ApplyForm(Me)

        Dim version = Updater.CurrentVersion.ToString(3)
        Dim engines = EngineHistory.InstalledVersions()

        ' ── header: icon, name, version, what it is
        Dim header As New Panel() With {.Dock = DockStyle.Top, .Height = 116, .BackColor = Theme.CRaised}
        Dim icon As New PictureBox() With {.Size = New Size(64, 64), .Location = New Point(28, 26), .SizeMode = PictureBoxSizeMode.Zoom}
        Try
            icon.Image = Theme.AppIcon(64).ToBitmap()
        Catch
        End Try
        Dim name As New Label() With {.Text = "LocalMind", .AutoSize = True, .UseMnemonic = False, .Location = New Point(108, 24),
                                      .Font = New Font("Segoe UI Semibold", 17.0!), .ForeColor = Theme.CText, .BackColor = Theme.CRaised}
        Dim ver As New Label() With {.Text = String.Format(Localizer.T("Version {0}"), version) & "  ·  64-bit  ·  .NET " & Environment.Version.Major,
                                     .AutoSize = True, .UseMnemonic = False, .Location = New Point(111, 60), .Font = Theme.UiFont, .ForeColor = Theme.CDim, .BackColor = Theme.CRaised}
        Dim what As New Label() With {.Text = Localizer.T("Private AI on your own PC — chat, pictures, video, music and voice, with nothing sent to the cloud."),
                                      .AutoSize = True, .MaximumSize = New Size(420, 0), .UseMnemonic = False, .Location = New Point(111, 82),
                                      .Font = Theme.SmallFont, .ForeColor = Theme.CDim, .BackColor = Theme.CRaised}
        header.Controls.AddRange({icon, name, ver, what})
        Dim line As New Panel() With {.Dock = DockStyle.Top, .Height = 1, .BackColor = Theme.CBorder}

        ' ── components and their versions
        Dim body As New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 2, .Padding = New Padding(28, 18, 28, 0), .AutoScroll = True}
        body.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 300))
        body.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        Dim section = Theme.MakeLabel(Localizer.T("COMPONENTS"), dim_:=True)
        section.Font = New Font(Theme.SmallFont, FontStyle.Bold)
        section.Margin = New Padding(0, 0, 0, 6)
        body.Controls.Add(section)
        body.SetColumnSpan(section, 2)
        If engines.Count = 0 Then
            Dim none = Theme.MakeLabel(Localizer.T("No AI engine is installed yet."), dim_:=True)
            body.Controls.Add(none)
            body.SetColumnSpan(none, 2)
        End If
        For Each kv In engines.OrderBy(Function(x) x.Key)
            Dim k = Theme.MakeLabel(kv.Key, dim_:=True)
            k.Margin = New Padding(0, 4, 8, 4)
            Dim v = Theme.MakeLabel(kv.Value.Replace("✓", "").Trim())
            v.Margin = New Padding(0, 4, 0, 4)
            body.Controls.Add(k)
            body.Controls.Add(v)
        Next

        ' links
        Dim links As New FlowLayoutPanel() With {.AutoSize = True, .WrapContents = False, .Margin = New Padding(0, 16, 0, 0)}
        links.Controls.Add(Link("GitHub ↗", Repo))
        links.Controls.Add(Link(Localizer.T("Changelog ↗"), Repo & "/blob/main/CHANGELOG.md"))
        links.Controls.Add(Link(Localizer.T("Report a problem ↗"), Repo & "/issues"))
        body.Controls.Add(links)
        body.SetColumnSpan(links, 2)

        ' ── footer: copyright, Copy details, OK
        Dim footer As New Panel() With {.Dock = DockStyle.Bottom, .Height = 58}
        Dim copyright = Theme.MakeLabel("© " & DateTime.Now.Year & " polemarxos", dim_:=True)
        copyright.Location = New Point(28, 22)
        copyright.Margin = New Padding(0)
        Dim ok = Theme.MakeButton("OK", primary:=True, width:=96)
        ok.Location = New Point(ClientSize.Width - 28 - 96, 14)
        ok.Anchor = AnchorStyles.Top Or AnchorStyles.Right
        AddHandler ok.Click, Sub() Close()
        Dim copy = Theme.MakeButton(Localizer.T("Copy details"), width:=120)
        copy.Location = New Point(ok.Left - 8 - 120, 14)
        copy.Anchor = AnchorStyles.Top Or AnchorStyles.Right
        AddHandler copy.Click, Sub()
                                   Try
                                       Dim lines As New List(Of String) From {"LocalMind " & version, Repo}
                                       lines.AddRange(engines.OrderBy(Function(x) x.Key).Select(Function(x) x.Key & ": " & x.Value.Replace("✓", "").Trim()))
                                       lines.Add("Windows " & Environment.OSVersion.Version.ToString())
                                       Clipboard.SetText(String.Join(Environment.NewLine, lines))
                                       copy.Text = Localizer.T("Copied ✓")
                                   Catch
                                   End Try
                               End Sub
        footer.Controls.AddRange({copyright, copy, ok})
        Dim footLine As New Panel() With {.Dock = DockStyle.Bottom, .Height = 1, .BackColor = Theme.CBorder}

        Controls.Add(body)
        Controls.Add(line)
        Controls.Add(header)
        Controls.Add(footLine)
        Controls.Add(footer)
        AcceptButton = ok
        CancelButton = ok
    End Sub

    Private Shared Function Link(text As String, url As String) As LinkLabel
        Dim l As New LinkLabel() With {.Text = text, .AutoSize = True, .UseMnemonic = False, .LinkColor = Theme.CAccentHover, .ActiveLinkColor = Theme.CAccent,
                                       .LinkBehavior = LinkBehavior.HoverUnderline, .Margin = New Padding(0, 0, 22, 0)}
        AddHandler l.LinkClicked, Sub() ModelManagerForm.OpenUrl(url)
        Return l
    End Function
End Class
