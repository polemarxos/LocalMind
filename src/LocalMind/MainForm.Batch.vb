Imports System.IO
Imports System.Threading
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

' 🖼🖼 Many pictures, one instruction: the same change made to each picture of the message.
Partial Class MainForm
    ''' <summary>The same change for each picture of this message, when it asks for one (else None).</summary>
    Private Function BatchKindFor(m As ChatMessage, pictureMode As Boolean) As BatchPictures.BatchKind
        If m Is Nothing OrElse m.Role <> "user" OrElse m.PictureFiles Is Nothing OrElse m.PictureFiles.Count = 0 Then Return BatchPictures.BatchKind.None
        Dim count = m.PictureFiles.Where(AddressOf File.Exists).Count()
        Return BatchPictures.KindOf(BatchPictures.TypedText(m.Content), count, m.PicturesFromArchive, pictureMode)
    End Function

    ''' <summary>
    ''' Makes the change to each picture in turn: ✂ the background removed (BiRefNet), or ✏ the edit model with the
    ''' instruction (written once in English by the chat model). The results appear in the answer as they come, and
    ''' all of them go in one ZIP. A picture that fails is listed and the others go on; Stop keeps what is done.
    ''' </summary>
    Private Async Function RunBatchAsync(kind As BatchPictures.BatchKind, m As ChatMessage, backend As IChatBackend, ct As CancellationToken) As Task(Of String)
        Dim files = m.PictureFiles.Where(AddressOf File.Exists).ToList()
        Dim typed = BatchPictures.TypedText(m.Content)
        Dim cutout = kind = BatchPictures.BatchKind.Cutout
        Dim restore = kind = BatchPictures.BatchKind.Restore
        Dim icon = If(cutout, "✂", If(restore, "🩹", "✏"))
        Dim coloured = 0
        Dim results As New List(Of (Source As String, Made As String))()
        Dim failures As New List(Of String)()
        Dim sw = Stopwatch.StartNew()
        Dim prompt As String = Nothing
        Dim fatal As String = Nothing
        Dim stopped = False
        ChatAgent.StepCount = files.Count
        ChatAgent.StepIndex = 0
        Dim msgId = _streamMsgId
        Dim showSoFar = Sub()
                            Dim md = BatchPictures.Answer(kind, files.Count, results, Nothing, failures, prompt, sw.Elapsed, False)
                            _madeMarkdown = md
                            Me.Post(Sub() Js($"setMade('{msgId}', {JsonConvert.SerializeObject(MarkdownRenderer.ToHtml(md))});"))
                        End Sub
        ' 🩹 restoration: PastTint's networks, on the graphics card when there is one (the chat model makes room first)
        Dim nets As PastTintCore.Nets = Nothing
        Dim recipe As PastTintCore.Recipe = Nothing
        Dim colourAnyway = False
        If restore Then
            recipe = RestoreTools.RecipeFor(typed)
            colourAnyway = RestoreTools.AsksColour(typed)
            ToolStatus("🩹 " & Localizer.T("Getting ready…"))
            If AppCore.Settings.Backend = BackendKind.BuiltIn AndAlso AppCore.Engine.CurrentModel IsNot Nothing Then Await AppCore.Engine.StopAsync()
            nets = Await Task.Run(Function() RestoreTools.NewNets(), ct)
        ElseIf Not cutout Then
            ToolStatus("✏ " & Localizer.T("Writing the instruction for the pictures…"))
            prompt = Await EditInstructionAsync(backend, typed, ct)
        End If
        Dim work = BatchPictures.NewFolder()
        Try
            For i = 0 To files.Count - 1
                ct.ThrowIfCancellationRequested()
                ChatAgent.StepIndex = i
                Dim src = files(i)
                Dim where = $"{i + 1}/{files.Count} · {Path.GetFileName(src)}"
                Dim left = BatchPictures.TimeLeft(i, files.Count, sw.Elapsed)
                Dim lead = $"{icon} {where}" & If(left <> "", " · " & left, "")
                Try
                    ToolStatus(lead)
                    ' (phone photos stored sideways with a note to turn them: turned first, so the results stand upright)
                    ' (🩹 restoration turns the photo itself and keeps its camera data: the photo as it is, when it can read it)
                    Dim upright = If(restore AndAlso PastTintCore.PhotoFiles.Extensions.Contains(Path.GetExtension(src).ToLowerInvariant()), src, ImageTools.UprightCopy(src, work))
                    Dim made As String
                    If restore Then
                        Dim done = Await RestoreTools.RestoreAsync(upright, src, recipe, nets, colourAnyway, typed,
                                                                   Sub(p, t) ToolStatus(lead & " · " & t & If(p > 0 AndAlso p < 100, $" ({p}%)", "")), ct)
                        made = done.File
                        If done.Coloured Then coloured += 1
                    ElseIf cutout Then
                        made = Await MediaStudio.RemoveBackgroundAsync(upright, Sub(p, t) ToolStatus(lead & " · " & Localizer.T(t) & If(p > 0 AndAlso p < 100, $" ({p}%)", "")),
                                                                       ct, Path.GetFileNameWithoutExtension(src), typed)
                    Else
                        Dim size = MediaSize.From(New JObject(), typed)
                        Dim pmd = Await ChatAgent.MakePictureAsync(prompt, upright, Sub(t) ToolStatus(lead & " · " & t), ct, Nothing, size)
                        made = BatchPictures.MadeFile(pmd, MediaStudio.OutputFolder)
                        If made Is Nothing Then
                            ' (no edit model downloaded, …: the same for every picture, so stop here)
                            fatal = pmd.Trim()
                            Exit For
                        End If
                    End If
                    results.Add((src, made))
                Catch ex As OperationCanceledException
                    Throw
                Catch ex As Exception When Not ct.IsCancellationRequested
                    FailureLog.Write(typed, If(cutout, "remove background (many pictures)", If(restore, "restore photo", "edit (many pictures)")), ex)
                    failures.Add($"{Path.GetFileName(src)}: {ex.Message.Split({vbCr, vbLf}, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()}")
                End Try
                showSoFar()
            Next
        Catch ex As OperationCanceledException
            stopped = True
        Finally
            ' (the background model's memory comes back now)
            If cutout Then MediaStudio.ToolsRelease?.Invoke()
            nets?.Dispose()
            Try
                Directory.Delete(work, True)
            Catch
            End Try
        End Try
        Dim zipFile As String = Nothing
        Try
            ' (one picture: its own buttons are enough)
            If files.Count > 1 Then zipFile = BatchPictures.SaveResultsZip(results, If(cutout, "cutout", If(restore, "restored", "edited")), MediaStudio.OutputFolder)
        Catch ex As Exception
            failures.Add("ZIP: " & ex.Message)
        End Try
        Dim final = BatchPictures.Answer(kind, files.Count, results, zipFile, failures, prompt, sw.Elapsed, True)
        ' (colours made by AI are a guess)
        If coloured > 0 Then final &= vbCrLf & vbCrLf & "_🎨 " & Localizer.T("The colours are the AI's guess: skin, clothes and sky may not be exactly as they were.") & "_"
        If fatal IsNot Nothing Then final = fatal & If(results.Count > 0, vbCrLf & vbCrLf & final, "")
        If stopped Then final &= vbCrLf & vbCrLf & $"_[{Localizer.T("stopped")} · {results.Count}/{files.Count}]_"
        Return final
    End Function

    ''' <summary>
    ''' The user's words ("βγάλε τα γυαλιά από όλες") as one English instruction for the edit model, made for one
    ''' picture; the user's own words when the chat model can't be asked.
    ''' </summary>
    Private Async Function EditInstructionAsync(backend As IChatBackend, typed As String, ct As CancellationToken) As Task(Of String)
        Try
            Dim reply = Await AskOnceAsync(backend,
                "You turn a request about many pictures into ONE short English instruction for a picture-editing model. " &
                "The instruction is given to the model for each picture on its own, so describe the change to one picture " &
                "(""Make the photo black and white""), never ""all of them"" or ""these pictures"". Keep every detail the user asked for " &
                "and add nothing else. Reply with the instruction only, no quotes and no explanation.", typed, ct)
            reply = If(reply, "").Trim().Trim(""""c, "'"c, ChrW(&H201C), ChrW(&H201D), "`"c).Trim()
            ' (a thinking model's notes, if any came through)
            Dim close = reply.LastIndexOf("</think>", StringComparison.OrdinalIgnoreCase)
            If close >= 0 Then reply = reply.Substring(close + 8).Trim()
            If reply.Length >= 4 AndAlso reply.Length <= 600 Then Return reply
        Catch ex As OperationCanceledException When ct.IsCancellationRequested
            Throw
        Catch
        End Try
        Return typed
    End Function
End Class
