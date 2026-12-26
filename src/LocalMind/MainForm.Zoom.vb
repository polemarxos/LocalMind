Imports System.Drawing
Imports System.IO
Imports System.Threading
Imports System.Windows.Forms

' 🔍 Zoom by words: the vision model finds what is described, the real part of the photo is cut out, enlarged and
' cleaned (4x-Nomos8kSC), faces repaired (CodeFormer). When nothing is found, or the user wants to mark it, the area
' window opens.
Partial Class MainForm
    ''' <summary>The picture and words of the zoom just answered (kept on the answer, for "no, the left one").</summary>
    Private _zoomDone As (Source As String, Request As String)?

    Public Class ZoomPlan
        Public Property Pictures As New List(Of String)()
        Public Property Request As String
        ''' <summary>The words of the zoom this message corrects (Nothing when it is a new one).</summary>
        Public Property Earlier As String
    End Class

    ''' <summary>
    ''' Is this message a zoom? Its pictures (attached, else the one of the last zoom, else the last made in the chat), or a
    ''' correction of the last zoom ("no, the left one", "I'll show you"). Nothing = not a zoom.
    ''' </summary>
    Private Function ZoomPlanFor(lastUser As ChatMessage) As ZoomPlan
        If lastUser Is Nothing OrElse lastUser.Role <> "user" Then Return Nothing
        Dim typed = BatchPictures.TypedText(lastUser.Content)
        If typed.Length = 0 Then Return Nothing
        Dim attached = If(lastUser.PictureFiles, New List(Of String)()).Where(AddressOf File.Exists).ToList()
        Dim prev = _session.Messages.Take(_session.Messages.Count - 1).LastOrDefault(Function(x) x.Role = "assistant")
        Dim prevSource = If(prev?.ZoomSource IsNot Nothing AndAlso File.Exists(prev.ZoomSource), prev.ZoomSource, Nothing)
        If ZoomTools.AsksZoom(typed) OrElse ZoomTools.AsksEnlarge(typed) Then
            Dim pics = attached
            If pics.Count = 0 AndAlso prevSource IsNot Nothing Then pics = New List(Of String) From {prevSource}
            If pics.Count = 0 Then
                Dim made = BatchPictures.LastPicture(_session.Messages.Where(Function(x) x.Role = "assistant").Select(Function(x) x.Content), MediaStudio.OutputFolder)
                If made IsNot Nothing Then pics = New List(Of String) From {made}
            End If
            If pics.Count = 0 Then Return Nothing
            Return New ZoomPlan With {.Pictures = pics.Take(10).ToList(), .Request = typed}
        End If
        If attached.Count = 0 AndAlso prevSource IsNot Nothing AndAlso
           (ZoomTools.IsCorrection(typed) OrElse ZoomTools.AsksToPick(typed) OrElse ZoomTools.AsksPreview(typed)) Then
            Return New ZoomPlan With {.Pictures = New List(Of String) From {prevSource}, .Request = typed, .Earlier = prev.ZoomRequest}
        End If
        Return Nothing
    End Function

    ''' <summary>
    ''' 🔍 The whole picture made bigger: 4x-Nomos8kSC, then SeedVR2 at the final size (as Library → Enlarge). 4× by default
    ''' (at most 16 MP), or the factor or megapixels asked for.
    ''' </summary>
    Private Async Function RunEnlargeAsync(plan As ZoomPlan, ct As CancellationToken) As Task(Of String)
        Dim work = BatchPictures.NewFolder()
        Dim answers As New List(Of String)()
        Try
            Dim n = 0
            For Each source In plan.Pictures
                ct.ThrowIfCancellationRequested()
                n += 1
                Dim pic = ImageTools.UprightCopy(source, work)
                Dim size = ImageTools.SizeOf(pic)
                If size.IsEmpty Then
                    answers.Add(String.Format(Localizer.T("_Couldn’t read the picture {0}._"), Path.GetFileName(source)))
                    Continue For
                End If
                Dim target = ZoomTools.EnlargeTarget(size.Width, size.Height, plan.Request)
                If target.Width < size.Width * 1.05 Then
                    answers.Add("_" & String.Format(Localizer.T("{0} is already {1}×{2}: ask for a size, e.g. '20 MP'."), Path.GetFileName(source), size.Width, size.Height) & "_")
                    Continue For
                End If
                Dim stem = Path.GetFileNameWithoutExtension(source)
                If stem.Length > 40 Then stem = stem.Substring(0, 40)
                Dim out = Path.Combine(MediaStudio.OutputFolder, $"{DateTime.Now:yyyyMMdd-HHmmss}-{stem}-enlarged.png")
                File.Copy(pic, out, True)
                Dim lead = If(plan.Pictures.Count > 1, $"{n}/{plan.Pictures.Count} · ", "")
                ' ✨ "enhance … and enlarge": the picture edit model goes over the picture first (as the zoom's detail pass)
                Dim detail = False
                If ZoomTools.AsksEnhance(plan.Request) Then
                    ToolStatus(lead & "✨ " & Localizer.T("Adding detail…"))
                    Dim md = Await ChatAgent.MakePictureAsync("Make this photo sharp and clear with fine, realistic detail. Keep everything exactly the same: the same people, faces, shapes, colours and composition. Do not add or remove anything.",
                                                              pic, Sub(t) ToolStatus(lead & "✨ " & t), ct)
                    Dim made = BatchPictures.MadeFile(md, MediaStudio.OutputFolder)
                    If made IsNot Nothing AndAlso File.Exists(made) Then
                        File.Copy(made, out, True)
                        detail = True
                    Else
                        ' (the edit model could not run: its answer says why, the picture is still enlarged)
                        answers.Add(md)
                    End If
                End If
                Dim used As String
                Try
                    used = Await SeedTools.EnlargeFileAsync(out, target.Width, target.Height,
                                                            Sub(p, t) ToolStatus(lead & t & If(p > 0 AndAlso p < 100, $" ({p}%)", "")), ct)
                Catch
                    Try : File.Delete(out)
                    Catch : End Try
                    Throw
                End Try
                If detail Then used = "Qwen Image Edit" & If(used = "", "", " + " & used)
                MediaStudio.SaveInfo(out, "picture", If(used = "", Localizer.T("🔍 Enlarge 4×"), used), plan.Request, Nothing)
                Dim sb As New System.Text.StringBuilder()
                sb.Append("**🔍 ").Append(Localizer.T("Enlarged")).Append($"** · {size.Width}×{size.Height} → {target.Width}×{target.Height} ({target.Width * CDbl(target.Height) / 1_000_000:0.#} MP)")
                sb.AppendLine().AppendLine()
                sb.Append($"![{ChatAgent.EscapeAlt(Localizer.T("Enlarged"))}](https://outputs.localmind/{Uri.EscapeDataString(Path.GetFileName(out))})")
                sb.AppendLine().AppendLine().Append("_").Append(If(used = "", Localizer.T("Only scaled: no enlarger could be used."), used)).Append("_")
                If detail Then sb.AppendLine().AppendLine().Append("_⚠ ").Append(Localizer.T("Cleaned with AI: small details (faces, letters, numbers) may not be exactly as they were.")).Append("_")
                answers.Add(sb.ToString())
            Next
        Finally
            MediaStudio.ToolsRelease?.Invoke()
            Try
                Directory.Delete(work, True)
            Catch
            End Try
        End Try
        Return String.Join(vbCrLf & vbCrLf & "---" & vbCrLf & vbCrLf, answers)
    End Function

    ''' <summary>Runs a function on the window's thread (the area window must open there) and waits for it.</summary>
    Private Function OnUi(Of T)(f As Func(Of T)) As T
        If InvokeRequired Then Return CType(Invoke(f), T)
        Return f()
    End Function

    ''' <summary>The zoom: for each picture, the areas (found or marked), each cut, enlarged, cleaned; the answer.</summary>
    Private Async Function RunZoomAsync(plan As ZoomPlan, ct As CancellationToken) As Task(Of String)
        Dim request = plan.Request
        ' (🔍 "upscale the photo": the whole picture bigger with SeedVR2, not a zoom)
        If plan.Earlier Is Nothing AndAlso ZoomTools.AsksEnlarge(request) Then Return Await RunEnlargeAsync(plan, ct)
        Dim factor = ZoomTools.FactorAsked(request)
        ' (every zoom: the picture edit model draws fine detail in first, then the enlarger cleans — the user's choice)
        Dim maxDetail = True
        Dim wantPick = ZoomTools.AsksToPick(request)
        Dim preview = ZoomTools.AsksPreview(request)
        Dim whole = ZoomTools.AsksWhole(request) AndAlso plan.Earlier Is Nothing AndAlso Not wantPick AndAlso Not preview
        Dim work = BatchPictures.NewFolder()
        Dim answers As New List(Of String)()
        Dim picked = False
        Try
            For Each source In plan.Pictures
                ct.ThrowIfCancellationRequested()
                Dim pic = ImageTools.UprightCopy(source, work)
                Dim size = ImageTools.SizeOf(pic)
                If size.IsEmpty Then
                    answers.Add(String.Format(Localizer.T("_Couldn’t read the picture {0}._"), Path.GetFileName(source)))
                    Continue For
                End If
                Dim areas As New List(Of (Box As Rectangle, Label As String))()
                Dim notFound As String = Nothing
                If whole Then
                    areas.Add((New Rectangle(Point.Empty, size), ""))
                ElseIf Not wantPick Then
                    ' 1. where it is (the vision model)
                    Try
                        areas = Await LocateAsync(pic, size, request, plan.Earlier, ct)
                    Catch ex As OperationCanceledException When ct.IsCancellationRequested
                        Throw
                    Catch ex As Exception
                        FailureLog.Write(request, "zoom: find the area", ex)
                        notFound = Localizer.T("The vision model couldn’t look at the picture:") & " " & ex.Message.Split({vbCr, vbLf}, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()
                    End Try
                End If
                ' 2. not found, "I'll show you", or "show me first": the area window
                If Not whole AndAlso (areas.Count = 0 OrElse wantPick OrElse preview) Then
                    Dim proposed = If(preview, areas.Select(Function(a) a.Box).ToList(), New List(Of Rectangle)())
                    Dim what = If(areas.Count = 0 AndAlso Not wantPick, request, Nothing)
                    ToolStatus("🔍 " & Localizer.T("Mark the area to zoom in on…"))
                    Dim chosen = OnUi(Function()
                                          Using f As New AreaPickerForm(pic, proposed, what)
                                              Return If(f.ShowDialog(Me) = DialogResult.OK, f.Areas.ToList(), New List(Of Rectangle)())
                                          End Using
                                      End Function)
                    If chosen.Count = 0 Then
                        ' (the vision model failed: why, then that nothing was marked)
                        If notFound IsNot Nothing Then answers.Add("_" & notFound & "_")
                        answers.Add("_" & If(areas.Count = 0 AndAlso Not wantPick AndAlso Not preview AndAlso notFound Is Nothing,
                                             String.Format(Localizer.T("'{0}' wasn’t found in the picture, and no area was marked."), request),
                                             Localizer.T("Zoom cancelled: no area was marked.")) & "_")
                        Continue For
                    End If
                    ' (the labels of the areas found stay when they were kept)
                    Dim kept = areas
                    areas = chosen.Select(Function(c) (c, kept.FirstOrDefault(Function(a) a.Box = c).Label)).ToList()
                    picked = Not (preview AndAlso chosen.SequenceEqual(proposed))
                    notFound = Nothing
                End If
                ' 3. each area: cut, enlarge, clean
                Dim results As New List(Of ZoomTools.ZoomResult)()
                Dim n = 0
                For Each a In areas.Take(6)
                    ct.ThrowIfCancellationRequested()
                    n += 1
                    Dim where = If(areas.Count > 1, $" {n}/{Math.Min(6, areas.Count)}", "")
                    results.Add(Await ZoomOneAsync(pic, size, a.Box, a.Label, request, factor, maxDetail, whole, where, work, ct))
                Next
                Dim marked As String = Nothing
                If Not whole AndAlso results.Count > 0 Then
                    marked = Path.Combine(MediaStudio.OutputFolder, $"{DateTime.Now:yyyyMMdd-HHmmss}-zoom-area.png")
                    ImageTools.DrawAreas(pic, areas.Take(6).Select(Function(x) x.Box).ToList(), marked)
                End If
                answers.Add(ZoomTools.Answer(marked, results, request, picked, notFound))
                _zoomDone = (source, If(plan.Earlier Is Nothing, request, plan.Earlier & " — " & request))
            Next
        Finally
            MediaStudio.ToolsRelease?.Invoke()
            Try
                Directory.Delete(work, True)
            Catch
            End Try
        End Try
        Return String.Join(vbCrLf & vbCrLf & "---" & vbCrLf & vbCrLf, answers.Where(Function(x) Not String.IsNullOrWhiteSpace(x)))
    End Function

    ''' <summary>The areas the vision model finds for the words (downloads it the first time; the chat model is let go first).</summary>
    Private Async Function LocateAsync(pic As String, size As Size, request As String, earlier As String, ct As CancellationToken) As Task(Of List(Of (Box As Rectangle, Label As String)))
        Dim exe = VisionLocator.CliExe()
        If exe Is Nothing Then Throw New Exception(Localizer.T("llama.cpp's picture program (llama-mtmd-cli) is missing: Help → Check for updates installs it."))
        ToolStatus("🔍 " & Localizer.T("Finding it in the picture…"))
        Dim files = Await VisionLocator.EnsureAsync(Sub(t) ToolStatus("🔍 " & t), ct)
        ' (the GPU for the vision model: the chat model is loaded again with the next message)
        If AppCore.Settings.Backend = BackendKind.BuiltIn AndAlso AppCore.Engine.CurrentModel IsNot Nothing Then Await AppCore.Engine.StopAsync()
        Dim seenSize = ZoomTools.VisionSize(size.Width, size.Height)
        Dim seen = Path.Combine(Path.GetDirectoryName(pic), "seen-" & Guid.NewGuid().ToString("N").Substring(0, 6) & ".png")
        ImageTools.SaveResized(pic, seenSize.Width, seenSize.Height, seen)
        ToolStatus("🔍 " & Localizer.T("Finding it in the picture…"))
        Dim reply = Await VisionLocator.AskAsync(exe, files.Model, files.Proj, seen, ZoomTools.LocatePrompt(request, earlier), ct)
        Return ZoomTools.ParseBoxes(reply, seenSize, size)
    End Function

    ''' <summary>One area: cut from the photo, (maximum detail: the edit model), enlarged 4× once or twice, faces repaired, saved.</summary>
    Private Async Function ZoomOneAsync(pic As String, size As Size, box As Rectangle, label As String, request As String, factor As Integer,
                                        maxDetail As Boolean, whole As Boolean, where As String, work As String, ct As CancellationToken) As Task(Of ZoomTools.ZoomResult)
        Dim area = If(whole, New Rectangle(Point.Empty, size), ZoomTools.CropArea(box, size))
        Dim crop = Path.Combine(work, $"crop-{Guid.NewGuid():N}.png")
        ImageTools.CropTo(pic, area, crop)
        Dim current = crop
        Dim res As New ZoomTools.ZoomResult With {.Label = label, .Area = area}
        ' ✨ maximum detail: the edit model draws fine detail in first (it may change small things)
        If maxDetail Then
            ToolStatus("✨ " & Localizer.T("Adding detail…") & where)
            Dim md = Await ChatAgent.MakePictureAsync("Make this photo sharp and clear with fine, realistic detail. Keep everything exactly the same: the same people, faces, shapes, colours and composition. Do not add or remove anything.",
                                                      current, Sub(t) ToolStatus("✨ " & t & where), ct)
            Dim made = BatchPictures.MadeFile(md, MediaStudio.OutputFolder)
            If made IsNot Nothing Then
                current = made
                res.Detail = True
            End If
        End If
        ' 🔍 enlarge and clean (4x-Nomos8kSC), once or twice
        Dim passes = ZoomTools.Passes(ImageTools.SizeOf(current), factor)
        Dim up = Await UpscalerAsync(ct)
        For i = 1 To passes
            ct.ThrowIfCancellationRequested()
            Dim outFile = Path.Combine(work, $"up{i}-{Guid.NewGuid():N}.png")
            Dim stepText = Localizer.T("Enlarging and cleaning…") & where & If(passes > 1, $" ({i}/{passes})", "")
            Await MediaStudio.GenerateAsync(New MediaStudio.GenerateRequest With {
                .Recipe = up.Recipe, .Variant = up.Variant, .Task = "upscale", .Prompt = request,
                .InputImages = New List(Of String) From {current}, .InputImage = current, .OutputPath = outFile},
                Sub(p, t) ToolStatus("🔍 " & stepText & If(p > 0 AndAlso p < 100, $" ({p}%)", "")), ct)
            current = outFile
        Next
        ' (the size asked for: the part × the zoom, at most 4096 on its longest side)
        Dim target = ZoomTools.ResultSize(area.Size, passes, factor)
        Dim now = ImageTools.SizeOf(current)
        If now <> target Then
            Dim fitted = Path.Combine(work, $"fit-{Guid.NewGuid():N}.png")
            ImageTools.SaveResized(current, target.Width, target.Height, fitted)
            current = fitted
        End If
        ' 🙂 faces (when a person is asked for): CodeFormer on each face big enough to matter
        If ZoomTools.MentionsPerson(request & " " & label) Then
            Try
                res.Faces = Await RepairFacesAsync(current, work, where, ct)
                If res.Faces > 0 Then current = Path.Combine(work, "faces.png")
            Catch ex As OperationCanceledException When ct.IsCancellationRequested
                Throw
            Catch ex As Exception
                FailureLog.Write(request, "zoom: faces", ex)
            End Try
        End If
        Dim name = String.Concat(If(label, "").Where(Function(c) Char.IsLetterOrDigit(c) OrElse c = " "c)).Trim().Replace(" ", "-")
        If name.Length > 30 Then name = name.Substring(0, 30)
        Dim final = Path.Combine(MediaStudio.OutputFolder, $"{DateTime.Now:yyyyMMdd-HHmmss}-zoom{If(name = "", "", "-" & name.ToLowerInvariant())}.png")
        Dim k = 2
        While File.Exists(final)
            final = Path.Combine(MediaStudio.OutputFolder, $"{DateTime.Now:yyyyMMdd-HHmmss}-zoom-{k}.png")
            k += 1
        End While
        File.Copy(current, final, True)
        MediaStudio.SaveSettingsFor(final, New MediaStudio.GenerateRequest With {.Recipe = up.Recipe, .Variant = up.Variant, .Task = "upscale", .Prompt = request,
                                                                               .InputImages = New List(Of String) From {pic}, .InputImage = pic}, "zoom", 0)
        res.File = final
        res.Size = ImageTools.SizeOf(final)
        Return res
    End Function

    ''' <summary>The enlarger for zooms: 4x-Nomos8kSC (downloaded the first time, 33 MB).</summary>
    Private Async Function UpscalerAsync(ct As CancellationToken) As Task(Of (Recipe As MediaRecipe, [Variant] As MediaVariant))
        Dim r = MediaStudio.Recipes().FirstOrDefault(Function(x) x.Id = "upscale-nomos8ksc")
        If r Is Nothing Then r = VideoMaker.InstalledUpscaler()
        If r Is Nothing Then r = MediaStudio.Recipes().FirstOrDefault(Function(x) x.IsUpscaler)
        If r Is Nothing Then Throw New Exception(Localizer.T("No picture enlarger is in the model list."))
        Dim v = If(MediaStudio.InstalledVariant(r), r.Variants.First())
        If Not MediaStudio.IsInstalled(r, v) Then
            Await MediaStudio.DownloadAsync(r, v, Sub(p, t) ToolStatus("⬇ " & t & If(p > 0, $" ({p}%)", "")), ct)
        End If
        Return (r, v)
    End Function

    ''' <summary>
    ''' 🙂 The faces in a zoomed picture (found by the vision model) repaired by CodeFormer and blended back in. Faces under
    ''' 48 pixels are left as they are. Writes work\faces.png; returns how many were repaired.
    ''' </summary>
    Private Async Function RepairFacesAsync(picture As String, work As String, where As String, ct As CancellationToken) As Task(Of Integer)
        Dim exe = VisionLocator.CliExe()
        Dim vis = VisionLocator.Installed()
        If exe Is Nothing OrElse Not vis.HasValue Then Return 0
        Dim r = MediaStudio.Recipes().FirstOrDefault(Function(x) x.Id = "face-codeformer")
        If r Is Nothing Then Return 0
        Dim v = r.Variants.First()
        ToolStatus("🙂 " & Localizer.T("Looking for faces…") & where)
        Dim size = ImageTools.SizeOf(picture)
        Dim seenSize = ZoomTools.VisionSize(size.Width, size.Height)
        Dim seen = Path.Combine(work, $"faces-seen-{Guid.NewGuid():N}.png")
        ImageTools.SaveResized(picture, seenSize.Width, seenSize.Height, seen)
        Dim reply = Await VisionLocator.AskAsync(exe, vis.Value.Model, vis.Value.Proj, seen, ZoomTools.FacesPrompt, ct)
        Dim faces = ZoomTools.ParseBoxes(reply, seenSize, size).Where(Function(f) Math.Min(f.Box.Width, f.Box.Height) >= 48).Take(12).ToList()
        If faces.Count = 0 Then Return 0
        If Not MediaStudio.IsInstalled(r, v) Then
            Await MediaStudio.DownloadAsync(r, v, Sub(p, t) ToolStatus("⬇ " & t & If(p > 0, $" ({p}%)", "")), ct)
        End If
        ToolStatus("🙂 " & Localizer.T("Repairing faces…") & where)
        Dim squares = faces.Select(Function(f) ZoomTools.FaceSquare(f.Box, size)).ToList()
        Dim ins As New List(Of String)(), outs As New List(Of String)()
        For Each sq In squares
            Dim f = Path.Combine(work, $"face-{Guid.NewGuid():N}.png")
            ImageTools.CropTo(picture, sq, f)
            ins.Add(f)
            outs.Add(f & ".fixed.png")
        Next
        Await OnnxTools.RestoreFacesAsync(MediaStudio.LocalPath(v), ins, outs)
        ImageTools.BlendPatches(picture, outs.Zip(squares, Function(o, s) (o, s)).ToList(), Path.Combine(work, "faces.png"))
        Return faces.Count
    End Function
End Class
