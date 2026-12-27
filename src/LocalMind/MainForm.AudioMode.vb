Imports System.IO
Imports System.Threading
Imports System.Windows.Forms
Imports Newtonsoft.Json

' 🎵 Music mode and 🔊 Voice mode, next to 🖼 Picture mode: the message goes straight to the music or voice model,
' with no chat model in between (nothing rewritten, nothing to wait for, and the chat model never has to load).
'   🎵 the first line is the style, the lines after it the lyrics (none = instrumental); a recording attached sings them.
'   🗣 the message is spoken exactly as written, [cues] included; "@Name" first uses a saved voice, a recording attached
'      is copied, otherwise a new voice is made ([woman], [old man]… choose who speaks).
Partial Class MainForm

    Private _btnMusic As ToolStripButton
    Private _btnVoice As ToolStripButton

    Private Sub BuildAudioModeUi()
        _btnMusic = New ToolStripButton("🎵 Music mode") With {.CheckOnClick = True}
        _btnVoice = New ToolStripButton("🔊 Voice mode") With {.CheckOnClick = True}
        AddHandler _btnMusic.CheckedChanged, Sub() ModeChanged(_btnMusic)
        AddHandler _btnVoice.CheckedChanged, Sub() ModeChanged(_btnVoice)
        AddHandler _btnImage.CheckedChanged, Sub() ModeChanged(_btnImage)
    End Sub

    ''' <summary>One mode at a time; a mode whose model is not downloaded offers the Model Manager instead.</summary>
    Private Sub ModeChanged(b As ToolStripButton)
        If Not b.Checked Then
            If Not (_btnImage.Checked OrElse _btnMusic.Checked OrElse _btnVoice.Checked) Then SetStatus("Chat mode")
            Return
        End If
        If b Is _btnMusic AndAlso Not AudioStudio.Models().Any(Function(m) m.IsMusic AndAlso AudioStudio.IsInstalled(m)) Then
            b.Checked = False
            If Localizer.Box(Me, "No music model is downloaded yet. Open the Model Manager to get one?", "Music", MessageBoxButtons.YesNo, MessageBoxIcon.Question) = DialogResult.Yes Then OpenModelManagerAt("music")
            Return
        End If
        If b Is _btnVoice AndAlso Not ChatAgent.CanSpeak() Then
            b.Checked = False
            If Localizer.Box(Me, "No voice model is downloaded yet. Open the Model Manager to get one?", "Voice", MessageBoxButtons.YesNo, MessageBoxIcon.Question) = DialogResult.Yes Then OpenModelManagerAt("voice")
            Return
        End If
        For Each other In {_btnImage, _btnMusic, _btnVoice}
            If other IsNot b AndAlso other.Checked Then other.Checked = False
        Next
        If b Is _btnMusic Then SetStatus("Music mode: your message goes straight to the music model (first line = style, the rest = lyrics)")
        If b Is _btnVoice Then SetStatus("Voice mode: your message is spoken exactly as written")
    End Sub

    ''' <summary>Is a direct audio mode on? ("music", "voice" or "")</summary>
    Private Function AudioModeOn() As String
        If _btnMusic IsNot Nothing AndAlso _btnMusic.Checked Then Return "music"
        If _btnVoice IsNot Nothing AndAlso _btnVoice.Checked Then Return "voice"
        Return ""
    End Function

    ''' <summary>The message straight to the music or voice model — no chat model.</summary>
    Private Async Function GenerateAudioDirectAsync(kind As String, text As String, userMsg As ChatMessage) As Task
        If _isGenerating Then Return
        _isGenerating = True
        Dim busyJs = Js("setBusy(true)")
        btnSend.Enabled = False
        btnStop.Enabled = True
        btnRegenerate.Enabled = False
        _cts = New CancellationTokenSource()
        Dim ct = _cts.Token
        Dim msgId = "msg-" & Guid.NewGuid().ToString("N").Substring(0, 8)
        _streamMsgId = msgId
        Await Js($"appendAssistantStart('{msgId}')")
        Dim status = Sub(t As String)
                         If InvokeRequired Then
                             Me.Post(Sub() ShowImageStatus(msgId, t))
                         Else
                             ShowImageStatus(msgId, t)
                         End If
                     End Sub
        Dim recording = userMsg.AudioFiles?.LastOrDefault(Function(f) File.Exists(f))
        Dim content As String
        Dim sw = Diagnostics.Stopwatch.StartNew()
        Try
            If kind = "music" Then
                Dim song = ChatAgent.SplitSongText(text)
                content = If(recording IsNot Nothing AndAlso song.Lyrics.Length > 0,
                             Await ChatAgent.MakeSongWithVoiceAsync(song.Style, song.Lyrics, recording, Nothing, status, ct),
                             Await ChatAgent.MakeSongAsync(song.Style, song.Lyrics, status, ct))
            Else
                Dim said = ChatAgent.SplitVoiceText(text)
                If said.Words.Length = 0 Then Throw New Exception(Localizer.T("(Write what the voice should say.)"))
                content = Await ChatAgent.CloneVoiceAsync(said.Words, recording, said.VoiceName, "", status, ct)
            End If
            content &= $" · {sw.Elapsed.TotalSeconds:0}s"
        Catch oce As OperationCanceledException
            content = "_[stopped]_"
        Catch ex As Exception
            content = "⚠ Error: " & ex.Message
        Finally
            _isGenerating = False
            Dim busyOff = Js("setBusy(false)")
            btnSend.Enabled = True
            btnStop.Enabled = False
            btnRegenerate.Enabled = True
        End Try
        Dim msg As New ChatMessage With {.Role = "assistant", .Content = content, .Model = If(kind = "music", Localizer.T("Music model"), Localizer.T("Voice model"))}
        Await Js($"finalizeAssistant('{msgId}', {JsonConvert.SerializeObject(MarkdownRenderer.ToHtml(content))}, """", {JsonConvert.SerializeObject(MetaText(msg))});")
        _session.Messages.Add(msg)
        _session.UpdatedAt = DateTime.Now
        AppCore.History.Save(_session)
        RefreshChatList()
        SetStatus("Done")
    End Function
End Class
