Imports System.Drawing
Imports System.Windows.Forms

''' <summary>
''' 🎬🎵 The music video before it is made: the story, its look, and every scene (when, which of your pictures, what
''' happens). Everything can be changed; "Make the video" starts it.
''' </summary>
Public Class MusicVideoForm
    Inherits Form

    Private ReadOnly _story As MusicVideo.Story
    Private ReadOnly _summary As New TextBox()
    Private ReadOnly _style As New TextBox()
    Private ReadOnly _grid As New DataGridView()
    Private ReadOnly _pictureCount As Integer
    Private _singing As Boolean

    Public Sub New(story As MusicVideo.Story, pictures As IList(Of String), songName As String, estimate As TimeSpan)
        _story = story
        _pictureCount = pictures.Count
        Text = Localizer.T("Music video — the story")
        StartPosition = FormStartPosition.CenterParent
        MinimizeBox = False
        ShowInTaskbar = False
        Theme.ApplyForm(Me)
        Dim scr = Screen.FromPoint(Cursor.Position).WorkingArea
        ClientSize = New Size(Math.Min(1100, scr.Width - 100), Math.Min(720, scr.Height - 120))
        MinimumSize = New Size(720, 480)

        Dim head = Theme.MakeLabel("🎬 " & If(String.IsNullOrWhiteSpace(story.Title), songName, story.Title), bold:=True)
        head.Dock = DockStyle.Top
        head.Padding = New Padding(12, 12, 12, 4)
        head.Font = New Font(head.Font.FontFamily, head.Font.Size + 3, FontStyle.Bold)
        Dim info = Theme.MakeLabel(String.Format(Localizer.T("{0} scenes · {1} · about {2} to make"), story.Scenes.Count,
                                                 MusicVideo.Clock(story.Scenes.Sum(Function(s) s.Length)), MusicVideo.AboutText(estimate)) &
                                   If(pictures.Count > 0, " · " & String.Format(Localizer.T("{0} of your pictures"), pictures.Count), ""), dim_:=True)
        info.Dock = DockStyle.Top
        info.Padding = New Padding(12, 0, 12, 8)

        Dim top As New TableLayoutPanel With {.Dock = DockStyle.Top, .ColumnCount = 2, .RowCount = 2, .Height = 132, .Padding = New Padding(8, 0, 8, 6)}
        top.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 90))
        top.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        top.RowStyles.Add(New RowStyle(SizeType.Absolute, 84))
        top.RowStyles.Add(New RowStyle(SizeType.Absolute, 34))
        _summary.Multiline = True
        _summary.ScrollBars = ScrollBars.Vertical
        _summary.Dock = DockStyle.Fill
        _summary.Text = story.Summary
        _style.Dock = DockStyle.Fill
        _style.Text = story.Style
        Theme.StyleInput(_summary)
        Theme.StyleInput(_style)
        top.Controls.Add(Theme.MakeLabel(Localizer.T("Story")), 0, 0)
        top.Controls.Add(_summary, 1, 0)
        top.Controls.Add(Theme.MakeLabel(Localizer.T("Visual style")), 0, 1)
        top.Controls.Add(_style, 1, 1)

        _grid.Dock = DockStyle.Fill
        _grid.AllowUserToAddRows = False
        _grid.AllowUserToDeleteRows = False
        _grid.RowHeadersVisible = False
        _grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells
        _grid.SelectionMode = DataGridViewSelectionMode.CellSelect
        Theme.StyleGrid(_grid)
        _grid.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "n", .HeaderText = "#", .ReadOnly = True, .Width = 40})
        _grid.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "time", .HeaderText = Localizer.T("Time"), .ReadOnly = True, .Width = 96})
        _grid.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "pics", .HeaderText = Localizer.T("Pictures"), .Width = 76,
                                                              .ToolTipText = Localizer.T("Your pictures in this scene, by number: e.g. 1, 3")})
        ' 🎤 lip sync asked for: which scenes the hero sings (tick or untick)
        _singing = story.Scenes.Any(Function(x) x.Sings)
        If _singing Then
            _grid.Columns.Add(New DataGridViewCheckBoxColumn With {.Name = "sings", .HeaderText = "🎤", .Width = 44,
                                                                   .ToolTipText = Localizer.T("The hero sings this scene (lip sync). Needs one of your pictures and 2–15 seconds.")})
        End If
        Dim promptCol As New DataGridViewTextBoxColumn With {.Name = "prompt", .HeaderText = Localizer.T("What happens"), .AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, .FillWeight = 70}
        promptCol.DefaultCellStyle.WrapMode = DataGridViewTriState.True
        _grid.Columns.Add(promptCol)
        Dim wordsCol As New DataGridViewTextBoxColumn With {.Name = "words", .HeaderText = Localizer.T("Words sung"), .ReadOnly = True, .AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, .FillWeight = 30}
        wordsCol.DefaultCellStyle.WrapMode = DataGridViewTriState.True
        wordsCol.DefaultCellStyle.ForeColor = Theme.CDim
        _grid.Columns.Add(wordsCol)
        For Each s In story.Scenes
            Dim row = _grid.Rows.Add(s.Index, MusicVideo.Clock(s.Start) & "–" & MusicVideo.Clock(s.Start + s.Length), String.Join(", ", s.Pictures))
            _grid.Rows(row).Cells("prompt").Value = s.Prompt
            _grid.Rows(row).Cells("words").Value = s.Words
            If _singing Then _grid.Rows(row).Cells("sings").Value = s.Sings
        Next

        Dim buttons As New FlowLayoutPanel With {.Dock = DockStyle.Bottom, .FlowDirection = FlowDirection.RightToLeft, .Height = 52, .Padding = New Padding(8)}
        Dim ok = Theme.MakeButton("🎬 " & Localizer.T("Make the video"), primary:=True)
        Dim cancel = Theme.MakeButton(Localizer.T("Cancel"))
        ok.DialogResult = DialogResult.OK
        cancel.DialogResult = DialogResult.Cancel
        buttons.Controls.AddRange({ok, cancel})
        AcceptButton = ok
        CancelButton = cancel
        Dim hint = Theme.MakeLabel(Localizer.T("Change anything: the story, the look, which pictures are in a scene, or what happens in it."), dim_:=True)
        hint.Dock = DockStyle.Bottom
        hint.Padding = New Padding(12, 6, 12, 0)

        Controls.Add(_grid)
        Controls.Add(top)
        Controls.Add(info)
        Controls.Add(head)
        Controls.Add(hint)
        Controls.Add(buttons)
        AddHandler FormClosing, Sub(s, e)
                                    If DialogResult = DialogResult.OK Then Save()
                                End Sub
    End Sub

    ''' <summary>The changes back into the story.</summary>
    Private Sub Save()
        _grid.EndEdit()
        _story.Summary = _summary.Text.Trim()
        _story.Style = _style.Text.Trim()
        For i = 0 To Math.Min(_grid.Rows.Count, _story.Scenes.Count) - 1
            Dim s = _story.Scenes(i)
            Dim p = Convert.ToString(_grid.Rows(i).Cells("prompt").Value).Trim()
            If p.Length > 0 Then s.Prompt = p
            s.Pictures = ParsePictures(Convert.ToString(_grid.Rows(i).Cells("pics").Value), _pictureCount)
            If _singing Then s.Sings = Convert.ToBoolean(If(_grid.Rows(i).Cells("sings").Value, False)) AndAlso MusicVideo.CanSing(s)
        Next
    End Sub

    ''' <summary>"1, 3" → {1, 3}; numbers that are not pictures are left out.</summary>
    Public Shared Function ParsePictures(text As String, count As Integer) As List(Of Integer)
        Dim l As New List(Of Integer)()
        For Each part In If(text, "").Split({","c, " "c, ";"c, "+"c}, StringSplitOptions.RemoveEmptyEntries)
            Dim k As Integer
            If Integer.TryParse(part.Trim(), k) AndAlso k >= 1 AndAlso k <= count AndAlso Not l.Contains(k) Then l.Add(k)
        Next
        Return l
    End Function
End Class
