Imports System.Drawing
Imports System.Text.RegularExpressions
Imports System.Windows.Forms

''' <summary>
''' @ in the chat box: a list of the 🎭 characters, 📍 locations and 🎙 saved voices pops up under the cursor; typing
''' narrows it, ↑ ↓ pick, Enter or Tab writes "@Name ", Esc closes it.
''' [ in the chat box: the same list with the speech [cues] — 🧑 who speaks ([woman], [old man]…), 🎭 tones ([whisper],
''' [sad]…) and ⏸ breaks ([pause]…) — so nobody has to remember them; picking one writes "[whisper] ".
''' </summary>
Partial Class MainForm

    Private _mentionList As ListBox
    Private _mentionStart As Integer = -1
    Private _mentionHooked As Boolean

    Private Class MentionItem
        Public Property Name As String
        Public Property Icon As String
        Public Property Info As String
        ''' <summary>What is written when picked (Nothing = "@Name ").</summary>
        Public Property Insert As String
        Public Overrides Function ToString() As String
            Return Icon & " " & Name & If(String.IsNullOrEmpty(Info), "", "   ·  " & Info)
        End Function
    End Class

    ''' <summary>Called once the chat box exists.</summary>
    Private Sub HookMentions()
        If _mentionHooked Then Return
        _mentionHooked = True
        _mentionList = New ListBox() With {
            .Visible = False, .IntegralHeight = True, .BorderStyle = BorderStyle.FixedSingle,
            .BackColor = Theme.CRaised, .ForeColor = Theme.CText, .Font = txtInput.Font, .TabStop = False}
        Controls.Add(_mentionList)
        _mentionList.BringToFront()
        AddHandler txtInput.TextChanged, Sub() UpdateMentions()
        ' (Tab picks from the open list instead of leaving the chat box)
        AddHandler txtInput.PreviewKeyDown, Sub(s, e)
                                                If e.KeyCode = Keys.Tab AndAlso _mentionList.Visible Then e.IsInputKey = True
                                            End Sub
        AddHandler txtInput.KeyUp, Sub(s, e)
                                       If e.KeyCode = Keys.Left OrElse e.KeyCode = Keys.Right OrElse e.KeyCode = Keys.Home OrElse e.KeyCode = Keys.End Then UpdateMentions()
                                   End Sub
        AddHandler txtInput.Leave, Sub()
                                       ' (a click on the list moves the focus there first)
                                       BeginInvoke(Sub()
                                                       If Not _mentionList.Focused Then HideMentions()
                                                   End Sub)
                                   End Sub
        AddHandler _mentionList.MouseClick, Sub(s, e)
                                                Dim i = _mentionList.IndexFromPoint(e.Location)
                                                If i >= 0 Then _mentionList.SelectedIndex = i : PickMention()
                                            End Sub
        AddHandler _mentionList.KeyDown, Sub(s, e)
                                             If e.KeyCode = Keys.Enter OrElse e.KeyCode = Keys.Tab Then e.SuppressKeyPress = True : PickMention()
                                             If e.KeyCode = Keys.Escape Then e.SuppressKeyPress = True : HideMentions() : txtInput.Focus()
                                         End Sub
    End Sub

    ''' <summary>The names that start (or contain) what was typed after the @.</summary>
    Private Function MentionItems(typed As String) As List(Of MentionItem)
        Dim items As New List(Of MentionItem)()
        Try
            For Each m In CastLibrary.Load().Where(Function(x) Not String.IsNullOrWhiteSpace(x.Name)).OrderBy(Function(x) If(x.IsLocation, 1, 0)).ThenBy(Function(x) x.Name)
                items.Add(New MentionItem With {.Name = m.Name, .Icon = If(m.IsLocation, "📍", "🎭"),
                                                .Info = If(m.IsLocation, Localizer.T("location"), If(String.IsNullOrWhiteSpace(m.Voice), Localizer.T("character"), Localizer.T("character") & " · 🎙 " & m.Voice))})
            Next
            For Each v In VoiceLibrary.All()
                If items.Any(Function(x) x.Name.Equals(v.Name, StringComparison.OrdinalIgnoreCase)) Then Continue For
                items.Add(New MentionItem With {.Name = v.Name, .Icon = "🎙", .Info = Localizer.T("voice")})
            Next
        Catch
        End Try
        If typed = "" Then Return items
        Dim t = typed.Replace(" ", "").Replace("_", "")
        Dim key = Function(n As String) n.Replace(" ", "").Replace("_", "")
        Return items.Where(Function(x) key(x.Name).StartsWith(t, StringComparison.OrdinalIgnoreCase)).
                     Concat(items.Where(Function(x) Not key(x.Name).StartsWith(t, StringComparison.OrdinalIgnoreCase) AndAlso key(x.Name).IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0)).ToList()
    End Function

    ''' <summary>The speech [cues] that start (or contain) what was typed after the [, in English or in the app's language.</summary>
    Private Shared Function CueItems(typed As String) As List(Of MentionItem)
        Dim t = If(typed, "").Trim()
        Dim all = Voice.SpeechCues.Select(Function(c) New MentionItem With {
                      .Name = c.Cue, .Icon = If(c.Group = "voice", "🧑", If(c.Group = "break", "⏸", "🎭")),
                      .Info = Localizer.T(c.Info), .Insert = "[" & c.Cue & "] "}).ToList()
        If t = "" Then Return all
        Return all.Where(Function(x) x.Name.StartsWith(t, StringComparison.OrdinalIgnoreCase) OrElse x.Info.StartsWith(t, StringComparison.OrdinalIgnoreCase)).
                   Concat(all.Where(Function(x) Not (x.Name.StartsWith(t, StringComparison.OrdinalIgnoreCase) OrElse x.Info.StartsWith(t, StringComparison.OrdinalIgnoreCase)) AndAlso
                                                (x.Name.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0 OrElse x.Info.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0))).ToList()
    End Function

    ''' <summary>Shows, narrows or hides the list as the user types.</summary>
    Private Sub UpdateMentions()
        If _mentionList Is Nothing Then Return
        Dim caret = txtInput.SelectionStart
        Dim before = txtInput.Text.Substring(0, Math.Min(caret, txtInput.TextLength))
        ' an @ at the start or after a space / bracket / quote, and no space typed after it yet
        Dim m = Regex.Match(before, "(?:^|[\s(""'\u201C\u00AB])@([^\s@]{0,40})$")
        Dim items As List(Of MentionItem)
        If m.Success Then
            items = MentionItems(m.Groups(1).Value)
        Else
            ' a [ not closed yet: the speech cues
            m = Regex.Match(before, "(?:^|[\s(""'\u201C\u00AB\]])\[([^\[\]\r\n]{0,30})$")
            If Not m.Success Then HideMentions() : Return
            items = CueItems(m.Groups(1).Value)
        End If
        If items.Count = 0 Then HideMentions() : Return
        _mentionStart = m.Groups(1).Index - 1
        _mentionList.BeginUpdate()
        _mentionList.Items.Clear()
        _mentionList.Items.AddRange(items.Cast(Of Object)().ToArray())
        _mentionList.SelectedIndex = 0
        _mentionList.EndUpdate()
        ' under the @, inside the window
        Dim rows = Math.Min(8, items.Count)
        Dim w = Math.Max(260, items.Max(Function(i) TextRenderer.MeasureText(i.ToString(), _mentionList.Font).Width) + 30)
        _mentionList.Size = New Size(Math.Min(w, ClientSize.Width - 20), rows * _mentionList.ItemHeight + 4)
        Dim at = txtInput.GetPositionFromCharIndex(Math.Max(0, _mentionStart))
        Dim p = PointToClient(txtInput.PointToScreen(at))
        Dim lineH = TextRenderer.MeasureText("Ag", txtInput.Font).Height
        Dim y = p.Y - _mentionList.Height - 2                     ' (the chat box is at the bottom: open upwards)
        If y < 0 Then y = p.Y + lineH + 2
        Dim x = Math.Max(4, Math.Min(p.X, ClientSize.Width - _mentionList.Width - 4))
        _mentionList.Location = New Point(x, y)
        _mentionList.Visible = True
        _mentionList.BringToFront()
    End Sub

    Private Sub HideMentions()
        If _mentionList IsNot Nothing AndAlso _mentionList.Visible Then _mentionList.Visible = False
        _mentionStart = -1
    End Sub

    ''' <summary>Writes "@Name " in place of what was typed after the @.</summary>
    Private Sub PickMention()
        Dim it = TryCast(_mentionList.SelectedItem, MentionItem)
        If it Is Nothing OrElse _mentionStart < 0 Then HideMentions() : Return
        Dim start = _mentionStart
        Dim caret = Math.Min(txtInput.SelectionStart, txtInput.TextLength)
        If caret < start Then caret = start
        HideMentions()
        txtInput.Select(start, caret - start)
        txtInput.SelectedText = If(it.Insert, "@" & it.Name & " ")
        txtInput.Focus()
        HideMentions()
    End Sub

    ''' <summary>Keys for the open list (from the chat box's KeyDown). True when the key was used.</summary>
    Private Function MentionKeyDown(e As KeyEventArgs) As Boolean
        If _mentionList Is Nothing OrElse Not _mentionList.Visible Then Return False
        Select Case e.KeyCode
            Case Keys.Down
                _mentionList.SelectedIndex = Math.Min(_mentionList.Items.Count - 1, _mentionList.SelectedIndex + 1)
            Case Keys.Up
                _mentionList.SelectedIndex = Math.Max(0, _mentionList.SelectedIndex - 1)
            Case Keys.Enter, Keys.Tab
                If e.Control Then HideMentions() : Return False      ' (Ctrl+Enter still sends)
                PickMention()
            Case Keys.Escape
                HideMentions()
            Case Else
                Return False
        End Select
        e.SuppressKeyPress = True
        e.Handled = True
        Return True
    End Function
End Class
