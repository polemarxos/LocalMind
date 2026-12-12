Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms

''' <summary>📝 How a result in the chat was made: the prompt sent to the model (and lyrics), the model and its settings.
''' Copy the prompt, or put it in the chat box to change it and send it again.</summary>
Public Class PromptInfoForm
    Inherits Form

    ''' <summary>Set when "Use in chat" was pressed: the text to put in the chat box.</summary>
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property UseText As String

    Public Sub New(file As String, s As MediaStudio.SavedSettings)
        Text = Localizer.T("Prompt") & " — " & Path.GetFileName(file)
        Size = New Size(640, 560)
        MinimumSize = New Size(460, 380)
        StartPosition = FormStartPosition.CenterParent
        MinimizeBox = False
        ShowInTaskbar = False
        Theme.ApplyForm(Me)

        Dim kindName = Function(k As String) As String
                           Select Case k
                               Case "picture" : Return Localizer.T("Picture")
                               Case "video" : Return Localizer.T("Video")
                               Case "music" : Return Localizer.T("Song")
                               Case "voice" : Return Localizer.T("Speech")
                               Case Else : Return k
                           End Select
                       End Function
        Dim isMusic = s.Kind = "music"

        Dim t As New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 1, .Padding = New Padding(16, 12, 16, 4)}
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))

        ' the prompt (for a song: its style) and, under it, the lyrics or the negative prompt
        t.Controls.Add(Theme.MakeLabel(If(isMusic, Localizer.T("Style"), If(s.Kind = "voice", Localizer.T("Words"), Localizer.T("Prompt"))), bold:=True))
        t.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        t.Controls.Add(Box(If(s.Prompt, "")))
        t.RowStyles.Add(New RowStyle(SizeType.Percent, 60))
        Dim second = If(isMusic, s.Lyrics, s.Negative)
        If Not String.IsNullOrWhiteSpace(second) Then
            t.Controls.Add(Theme.MakeLabel(If(isMusic, Localizer.T("Lyrics"), Localizer.T("Negative prompt")), bold:=True))
            t.RowStyles.Add(New RowStyle(SizeType.AutoSize))
            t.Controls.Add(Box(second))
            t.RowStyles.Add(New RowStyle(SizeType.Percent, 40))
        End If

        ' the model and its settings, one short line each
        Dim lines As New List(Of String)()
        lines.Add(kindName(s.Kind) & If(String.IsNullOrWhiteSpace(s.Model), "", "  ·  " & s.Model))
        Dim detail As New List(Of String)()
        If s.Width > 0 AndAlso s.Height > 0 Then detail.Add($"{s.Width}×{s.Height}")
        If s.Frames > 0 Then detail.Add($"{s.Frames} {Localizer.T("frames")}")
        If s.Steps > 0 Then detail.Add($"{s.Steps} {Localizer.T("steps")}")
        If s.Cfg > 0 Then detail.Add($"CFG {s.Cfg:0.##}")
        If s.Seed > 0 Then detail.Add($"{Localizer.T("seed")} {s.Seed}")
        If s.Strength > 0 AndAlso s.Strength < 1 Then detail.Add($"{Localizer.T("strength")} {s.Strength:0.##}")
        If detail.Count > 0 Then lines.Add(String.Join("  ·  ", detail))
        If s.Loras IsNot Nothing AndAlso s.Loras.Count > 0 Then lines.Add("LoRA:  " & String.Join(",  ", s.Loras))
        Dim inputs = If(s.Inputs, New List(Of String)()).Where(Function(x) Not String.IsNullOrWhiteSpace(x)).Select(Function(x) Path.GetFileName(x)).ToList()
        If inputs.Count > 0 Then lines.Add(Localizer.T("Pictures used") & ":  " & String.Join(",  ", inputs))
        If s.Voices IsNot Nothing AndAlso s.Voices.Count > 0 Then lines.Add(Localizer.T("Voices used") & ":  " & s.Voices.Count)
        If s.Created > DateTime.MinValue Then lines.Add(s.Created.ToString("g"))
        Dim info = Theme.MakeLabel(String.Join(Environment.NewLine, lines), dim_:=True)
        info.Margin = New Padding(0, 10, 0, 4)
        info.MaximumSize = New Size(590, 0)
        t.Controls.Add(info)
        t.RowStyles.Add(New RowStyle(SizeType.AutoSize))

        ' buttons
        Dim bar As New FlowLayoutPanel() With {.Dock = DockStyle.Bottom, .FlowDirection = FlowDirection.RightToLeft, .AutoSize = True, .Padding = New Padding(12, 6, 12, 10)}
        Dim close = Theme.MakeButton(Localizer.T("Close"), width:=100)
        AddHandler close.Click, Sub() Me.Close()
        Dim use = Theme.MakeButton(Localizer.T("Use in chat"), primary:=True)
        AddHandler use.Click, Sub()
                                  UseText = If(s.Prompt, "")
                                  DialogResult = DialogResult.OK
                                  Me.Close()
                              End Sub
        Dim copy = Theme.MakeButton(Localizer.T("Copy prompt"))
        AddHandler copy.Click, Sub()
                                   Try
                                       Dim all = If(s.Prompt, "")
                                       If isMusic AndAlso Not String.IsNullOrWhiteSpace(s.Lyrics) Then all &= Environment.NewLine & Environment.NewLine & s.Lyrics
                                       If all.Length > 0 Then Clipboard.SetText(all)
                                       copy.Text = Localizer.T("Copied ✓")
                                   Catch
                                   End Try
                               End Sub
        bar.Controls.AddRange({close, use, copy})
        CancelButton = close
        Controls.Add(t)
        Controls.Add(bar)
    End Sub

    Private Shared Function Box(text As String) As TextBox
        Return New TextBox() With {.Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical, .Dock = DockStyle.Fill,
                                   .BackColor = Theme.CRaised, .ForeColor = Theme.CText, .BorderStyle = BorderStyle.None, .Font = Theme.InputFont,
                                   .Margin = New Padding(0, 4, 0, 8), .WordWrap = True,
                                   .Text = text.Replace(vbCrLf, vbLf).Replace(vbLf, vbCrLf)}
    End Function
End Class
