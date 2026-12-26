Imports System.IO
Imports System.Text
Imports System.Threading

''' <summary>
''' 🔍 Enlarging photos (the chat's "10 MP", Library → Enlarge): 4x-Nomos8kSC makes the picture bigger and removes JPEG blocks,
''' then SeedVR2 cleans it at its final size and gives it real, sharp detail — as ZoomClear's "Clean" does. SeedVR2 runs in
''' stable-diffusion.cpp's script mode, all parts of a picture with one loading of the model. Without a graphics card (or when
''' SeedVR2 fails) the Nomos picture is kept. Real-ESRGAN stays for videos.
''' </summary>
Public Module SeedTools
    Public Const RecipeId As String = "restore-seedvr2"
    Public Const EnlargerId As String = "upscale-nomos8ksc"

    Public Function Recipe() As MediaRecipe
        Return MediaStudio.Recipes().FirstOrDefault(Function(r) r.Id = RecipeId)
    End Function

    ''' <summary>7B Sharp from 11 GB of graphics memory, 3B on smaller cards (as ZoomClear).</summary>
    Public Function VariantFor(r As MediaRecipe, vramGb As Double) As MediaVariant
        If r Is Nothing Then Return Nothing
        Dim want = If(vramGb >= 11, "7B", "3B")
        Return If(r.Variants.FirstOrDefault(Function(v) v.Label.StartsWith(want)), r.Variants.Last())
    End Function

    ''' <summary>Is this PC able to run SeedVR2 in a sensible time (a graphics card with 3.5 GB or more)?</summary>
    Public Function Usable(vramGb As Double) As Boolean
        Return vramGb >= 3.5
    End Function

    ''' <summary>The side of the square parts SeedVR2 works on: smaller on smaller cards.</summary>
    Public Function PartSize(vramGb As Double) As Integer
        Return If(vramGb >= 15, 1024, If(vramGb >= 11.5, 768, 512))
    End Function

    Public Const Lap As Integer = 96

    ''' <summary>Where the parts of a long side begin: equal parts of at most size, overlapping by at least lap.</summary>
    Public Function Parts(length As Integer, size As Integer, lap As Integer) As Integer()
        If length <= size Then Return {0}
        Dim n = CInt(Math.Ceiling((length - lap) / CDbl(size - lap)))
        Return Enumerable.Range(0, n).Select(Function(i) CInt(Math.Round(i * (length - size) / CDbl(n - 1)))).ToArray()
    End Function

    ''' <summary>The cleaned parts put back together, faded into each other where they overlap.</summary>
    Public Function Merge(parts As IList(Of Pic), xs As Integer(), ys As Integer(), w As Integer, h As Integer, fullW As Integer, fullH As Integer) As Pic
        If parts.Count = 1 Then Return parts(0)
        Dim sum(fullW * fullH * 3 - 1) As Single, weight(fullW * fullH - 1) As Single
        Dim k = 0
        For Each y0 In ys
            For Each x0 In xs
                Dim t = parts(k)
                k += 1
                For y = 0 To h - 1
                    Dim wy = Math.Min(1.0F, Math.Min(If(y0 = 0, 1.0F, (y + 1) / CSng(Lap)), If(y0 + h >= fullH, 1.0F, (h - y) / CSng(Lap))))
                    For x = 0 To w - 1
                        Dim g = wy * Math.Min(1.0F, Math.Min(If(x0 = 0, 1.0F, (x + 1) / CSng(Lap)), If(x0 + w >= fullW, 1.0F, (w - x) / CSng(Lap))))
                        Dim i = (y0 + y) * fullW + x0 + x, j = (y * w + x) * 3
                        weight(i) += g
                        sum(i * 3) += t.D(j) * g : sum(i * 3 + 1) += t.D(j + 1) * g : sum(i * 3 + 2) += t.D(j + 2) * g
                    Next
                Next
            Next
        Next
        Dim r As New Pic(fullW, fullH)
        For i = 0 To weight.Length - 1
            Dim g = Math.Max(0.000001F, weight(i))
            r.D(i * 3) = Pic.ToByte(sum(i * 3) / g) : r.D(i * 3 + 1) = Pic.ToByte(sum(i * 3 + 1) / g) : r.D(i * 3 + 2) = Pic.ToByte(sum(i * 3 + 2) / g)
        Next
        Return r
    End Function

    ''' <summary>amount 0 = a, 1 = b. Both have the same size. (ZoomClear's Mixing.Blend)</summary>
    Public Function Blend(a As Pic, b As Pic, amount As Double) As Pic
        If amount <= 0 Then Return a.Clone()
        If amount >= 1 Then Return b.Clone()
        Dim r As New Pic(a.W, a.H), k = CSng(amount), row = a.W * 3
        Parallel.For(0, a.H, Sub(y)
                                 For i = y * row To y * row + row - 1
                                     r.D(i) = Pic.ToByte(a.D(i) + (CSng(b.D(i)) - a.D(i)) * k)
                                 Next
                             End Sub)
        Return r
    End Function

    ''' <summary>
    ''' Gives b the large-scale colours of a (the model's pictures come out a little warmer or darker). Only slow changes over
    ''' the whole picture. (ZoomClear's Mixing.MatchColors)
    ''' </summary>
    Public Function MatchColors(a As Pic, b As Pic) As Pic
        Const Most As Single = 10, Reach As Integer = 3
        Dim sw = Math.Max(2, Math.Min(24, a.W \ 24)), sh = Math.Max(2, Math.Min(24, a.H \ 24))
        Dim la = a.Resize(sw, sh), lb = b.Resize(sw, sh)
        Dim soft(sw * sh * 3 - 1) As Single
        For c = 0 To 2
            Dim ch = c, diff = Enumerable.Range(0, sw * sh).Select(Function(q) CSng(la.D(q * 3 + ch)) - lb.D(q * 3 + ch)).ToArray()
            Dim middle = diff.OrderBy(Function(v) v).ElementAt(diff.Length \ 2)
            For q = 0 To diff.Length - 1 : diff(q) = Math.Clamp(diff(q), middle - Most, middle + Most) : Next
            For y = 0 To sh - 1
                For x = 0 To sw - 1
                    Dim s = 0.0F, n = 0.0F
                    For j = Math.Max(0, y - Reach) To Math.Min(sh - 1, y + Reach)
                        For i = Math.Max(0, x - Reach) To Math.Min(sw - 1, x + Reach)
                            Dim k = 1.0F / (1 + (i - x) * (i - x) + (j - y) * (j - y))
                            s += diff(j * sw + i) * k : n += k
                        Next
                    Next
                    soft((y * sw + x) * 3 + c) = s / n
                Next
            Next
        Next
        Dim r As New Pic(b.W, b.H)
        Parallel.For(0, b.H, Sub(y)
                                 Dim v = Math.Clamp((y + 0.5) * sh / b.H - 0.5, 0, sh - 1), y0 = Math.Min(sh - 2, CInt(Math.Floor(v))), tv = CSng(v - y0)
                                 For x = 0 To b.W - 1
                                     Dim u = Math.Clamp((x + 0.5) * sw / b.W - 0.5, 0, sw - 1), x0 = Math.Min(sw - 2, CInt(Math.Floor(u))), tu = CSng(u - x0)
                                     Dim i = (y * b.W + x) * 3, q = (y0 * sw + x0) * 3
                                     For c = 0 To 2
                                         Dim d = (soft(q + c) * (1 - tu) + soft(q + 3 + c) * tu) * (1 - tv) + (soft(q + sw * 3 + c) * (1 - tu) + soft(q + sw * 3 + 3 + c) * tu) * tv
                                         r.D(i + c) = Pic.ToByte(b.D(i + c) + d)
                                     Next
                                 Next
                             End Sub)
        Return r
    End Function

    Private Function Quote(s As String) As String
        Return """" & s.Replace("\", "/").Replace("""", "\""") & """"
    End Function

    ''' <summary>The engine's script: after stable-diffusion.cpp's SeedVR2 example, without enlarging and for several pictures. (ZoomClear's SdEngine.SeedScript)</summary>
    Public Function Script(files As IList(Of (Input As String, Output As String)), dit As String, vae As String, waitInRam As Boolean) As String
        Dim sb As New StringBuilder
        Dim wait = If(waitInRam, ", params_backend = ""cpu""", "")
        sb.Append("# version: 0.0.0" & vbLf & vbLf)
        sb.Append("fn restore(path, target, dit, vae, embedding, rng) {
    frames = tensor::unsqueeze(image::load(path, channels = 3), axis = 3)
    shape = tensor::shape(frames)
    width = shape[1]
    height = shape[2]
    aligned_width = math::ceil_div(width, 16) * 16
    aligned_height = math::ceil_div(height, 16) * 16
    planar = tensor::permute(tensor::cast(frames, ""f32""), axes = [1, 2, 3, 0])
    pixels = tensor::div(planar, 255.0)
    padded = tensor::pad(pixels, [0, aligned_width - width, 0, aligned_height - height])
    ready = tensor::reshape(padded, [aligned_width, aligned_height, 1, 3, 1])
    encoded = vae_encode(vae, ready, rng = rng, posterior = ""mode"")
    condition_latent = vae_to_dit_latents(vae, encoded)
    encoded_shape = tensor::shape(encoded)
    mask = tensor::full([encoded_shape[0], encoded_shape[1], encoded_shape[2], 1, encoded_shape[4]], 1)
    condition = { crossattn = embedding, concat = tensor::concat([condition_latent, mask], axis = 3) }
    noise = tensor::randn_like(condition_latent, rng = rng)
    sigmas = tensor::vector([1.0, 0.0])
    latent = sample(noise, sigmas, predict = predictor(dit, condition), method = ""euler"", rng = rng)
    decoded = vae_decode(vae, dit_to_vae_latents(vae, latent), dtype = ""f32"")
    cropped = tensor::crop(decoded, axes = [0, 1, 2], start = [0, 0, 0], size = [width, height, 1])
    flat = tensor::reshape(cropped, [width, height, 1, 3])
    output = tensor::cast(tensor::mul(tensor::permute(flat, axes = [3, 0, 1, 2]), 255.0), ""u8"")
    return image::save(target, output[:, :, :, 0])
}

".Replace(vbCrLf, vbLf))
        sb.Append("fn main() {" & vbLf)
        sb.Append($"    dit = load_dit({Quote(dit)}{wait})" & vbLf & $"    vae = load_vae({Quote(vae)})" & vbLf)
        sb.Append("    rng = make_rng(""cuda"", seed = 42)" & vbLf & "    embedding = seedvr2::positive_embedding(dit)" & vbLf)
        For i = 0 To files.Count - 1
            sb.Append($"    saved{i} = restore({Quote(files(i).Input)}, {Quote(files(i).Output)}, dit, vae, embedding, rng)" & vbLf)
        Next
        sb.Append($"    return {{output_path = saved{files.Count - 1}}}" & vbLf & "}" & vbLf)
        Return sb.ToString()
    End Function

    ''' <summary>
    ''' Runs SeedVR2 on picture files that already have their final size (one loading of the model for all). progress gets the
    ''' share of finished files.
    ''' </summary>
    Public Async Function RunAsync(exe As String, cuda As Boolean, vramGb As Double, dit As String, vae As String,
                                   files As IList(Of (Input As String, Output As String)), folder As String,
                                   progress As Action(Of Double), ct As CancellationToken) As Task
        Dim scriptFile = Path.Combine(folder, "seedvr2.dgl")
        File.WriteAllText(scriptFile, Script(files, dit, vae, vramGb > 0 AndAlso vramGb < 15), New UTF8Encoding(False))
        Dim si As New ProcessStartInfo(exe) With {.UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True, .RedirectStandardError = True,
            .StandardOutputEncoding = Encoding.UTF8, .StandardErrorEncoding = Encoding.UTF8, .WorkingDirectory = Path.GetDirectoryName(exe)}
        For Each a In {"-M", "dgl", "--script", scriptFile, "-v"}
            si.ArgumentList.Add(a)
        Next
        If cuda Then
            si.ArgumentList.Add("--max-vram")
            si.ArgumentList.Add("-0.75")
        End If
        Dim lines As New Queue(Of String)
        Dim take = Sub(s As Object, e As DataReceivedEventArgs)
                       If e.Data Is Nothing Then Return
                       SyncLock lines
                           lines.Enqueue(e.Data)
                           If lines.Count > 160 Then lines.Dequeue()
                       End SyncLock
                   End Sub
        Dim code As Integer
        Using p As New Process With {.StartInfo = si}
            AddHandler p.OutputDataReceived, New DataReceivedEventHandler(Sub(s, e) take(s, e))
            AddHandler p.ErrorDataReceived, New DataReceivedEventHandler(Sub(s, e) take(s, e))
            p.Start()
            p.BeginOutputReadLine()
            p.BeginErrorReadLine()
            ' (the engine tells nothing about single parts, but each finished one is a new file)
            Using ct.Register(Sub()
                                  Try
                                      If Not p.HasExited Then p.Kill(True)
                                  Catch
                                  End Try
                              End Sub)
                While Not p.HasExited
                    Await Task.Delay(500).ConfigureAwait(False)
                    progress?.Invoke(Math.Min(0.97, files.Where(Function(f) File.Exists(f.Output)).Count() / CDbl(files.Count)))
                End While
                p.WaitForExit()
            End Using
            code = p.ExitCode
        End Using
        ct.ThrowIfCancellationRequested()
        Dim all As String
        SyncLock lines
            all = String.Join(vbLf, lines)
        End SyncLock
        ' (the diagnostics show the last picture job: SeedVR2's too)
        Try
            File.WriteAllText(Path.Combine(AppPaths.Roaming, "engine-last-job.log"),
                              DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") & " · exit " & code & " · SeedVR2 " & Path.GetFileName(dit) & $" · {files.Count} parts" & Environment.NewLine &
                              exe & " " & String.Join(" ", si.ArgumentList) & Environment.NewLine & Environment.NewLine & all.Replace(vbLf, Environment.NewLine))
        Catch
        End Try
        If code = 0 AndAlso files.All(Function(f) File.Exists(f.Output)) Then Return
        Dim why = all.Split(vbLf).Where(Function(l) l.Contains("[E]") OrElse l.Contains("ERROR", StringComparison.OrdinalIgnoreCase)).LastOrDefault()
        Dim ex As New Exception("SeedVR2: " & If(why?.Trim(), $"the engine stopped (code {code})"))
        ex.Data("engineLog") = all
        Throw ex
    End Function

    ''' <summary>SeedVR2 over a whole picture, part by part. savePng / loadPng do the picture files (PhotoFiles in the app).</summary>
    Public Async Function CleanAsync(p As Pic, exe As String, cuda As Boolean, vramGb As Double, dit As String, vae As String, folder As String,
                                     savePng As Action(Of Pic, String), loadPng As Func(Of String, Pic),
                                     progress As Action(Of Double), ct As CancellationToken) As Task(Of Pic)
        Dim size = PartSize(vramGb)
        Dim xs = Parts(p.W, size, Lap), ys = Parts(p.H, size, Lap)
        Dim w = Math.Min(size, p.W), h = Math.Min(size, p.H)
        Dim files As New List(Of (Input As String, Output As String))
        For Each y In ys
            For Each x In xs
                Dim n = files.Count
                files.Add((Path.Combine(folder, $"part{n}.png"), Path.Combine(folder, $"clean{n}.png")))
                savePng(p.Crop(x, y, w, h), files(n).Input)
            Next
        Next
        Await RunAsync(exe, cuda, vramGb, dit, vae, files, folder, progress, ct)
        Dim cleaned = files.Select(Function(f)
                                       Dim c = loadPng(f.Output)
                                       Return If(c.W = w AndAlso c.H = h, c, c.Resize(w, h))
                                   End Function).ToList()
        Return Merge(cleaned, xs, ys, w, h, p.W, p.H)
    End Function

    ''' <summary>
    ''' The whole job after the enlarger: plain = the original only scaled, enlarged = Nomos' picture at the same size. Half of the
    ''' plain picture goes into SeedVR2, so nothing the enlarger wiped away is lost; the result keeps the plain picture's colours.
    ''' (ZoomClear's "Clean")
    ''' </summary>
    Public Async Function FinishAsync(plain As Pic, enlarged As Pic, exe As String, cuda As Boolean, vramGb As Double, dit As String, vae As String, folder As String,
                                      savePng As Action(Of Pic, String), loadPng As Func(Of String, Pic),
                                      progress As Action(Of Double), ct As CancellationToken) As Task(Of Pic)
        Dim input = Blend(plain, enlarged, 0.6)
        Dim cleaned = Await CleanAsync(input, exe, cuda, vramGb, dit, vae, folder, savePng, loadPng, progress, ct)
        Return Blend(enlarged, MatchColors(plain, cleaned), 0.65)
    End Function

    Private Sub SavePng(p As Pic, file As String)
        Using b = PicFiles.ToBitmap(p)
            b.Save(file, Drawing.Imaging.ImageFormat.Png)
        End Using
    End Sub

    ''' <summary>
    ''' Enlarges a picture file in place to w×h: Nomos, then SeedVR2 at the final size when this PC
    ''' can. Returns the names of the models used ("4x-Nomos8kSC + SeedVR2 7B Sharp INT8"), or "" when nothing could be used.
    ''' </summary>
    Public Async Function EnlargeFileAsync(file As String, tw As Integer, th As Integer, status As Action(Of Integer, String), ct As CancellationToken) As Task(Of String)
        Dim work = Path.Combine(Path.GetTempPath(), "LocalMind", "enlarge-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(work)
        Try
            Dim original = PicFiles.Load(file)
            Dim factor = Math.Max(tw / CDbl(original.W), th / CDbl(original.H))
            Dim enlarged As Pic
            Dim used = ""
            Dim up = MediaStudio.Recipes().FirstOrDefault(Function(r) r.Id = EnlargerId)
            If up Is Nothing Then up = VideoMaker.InstalledUpscaler()
            If factor >= 1.5 AndAlso up IsNot Nothing Then
                Dim uv = If(MediaStudio.InstalledVariant(up), up.Variants.First())
                If Not MediaStudio.IsInstalled(up, uv) Then Await MediaStudio.DownloadAsync(up, uv, Sub(p, t) status?.Invoke(p, "⬇ " & t), ct)
                ' (the enlarger makes 4×: a large picture goes in smaller, so its result stays under 40 MP. One pass: for more
                ' than 4× the rest is plain scaling, and SeedVR2 gives the detail at the final size)
                Dim most = 2_500_000.0
                Dim feed = If(CDbl(original.W) * original.H > most,
                              original.Resize(Math.Max(1, CInt(original.W * Math.Sqrt(most / (CDbl(original.W) * original.H)))),
                                              Math.Max(1, CInt(original.H * Math.Sqrt(most / (CDbl(original.W) * original.H))))), original)
                Dim current = Path.Combine(work, "in.png")
                SavePng(feed, current)
                Dim outFile = Path.Combine(work, "up.png")
                Dim stepText = String.Format(Localizer.T("🔍 Enlarging to {0}×{1}…"), tw, th)
                Await MediaStudio.GenerateAsync(New MediaStudio.GenerateRequest With {
                    .Recipe = up, .Variant = uv, .Task = "upscale",
                    .InputImages = New List(Of String) From {current}, .InputImage = current, .OutputPath = outFile},
                    Sub(p, t) status?.Invoke(p, stepText), ct)
                Dim big = PicFiles.Load(outFile)
                enlarged = If(big.W = tw AndAlso big.H = th, big, big.Resize(tw, th))
                used = up.Name.Split("("c)(0).Trim()
            Else
                ' (a little larger only: SeedVR2 alone, on the plainly scaled picture)
                enlarged = original.Resize(tw, th)
            End If
            Dim result = enlarged
            Dim vram = HardwareInfo.Current().VramGB
            Dim seed = Recipe()
            If seed IsNot Nothing AndAlso Usable(vram) Then
                Try
                    Dim sv = VariantFor(seed, vram)
                    If Not MediaStudio.IsInstalled(seed, sv) Then Await MediaStudio.DownloadAsync(seed, sv, Sub(p, t) status?.Invoke(p, "⬇ " & t), ct)
                    Dim eng = Await MediaStudio.EngineExeAsync(Sub(t) status?.Invoke(0, t), ct)
                    Dim vaePart = seed.Parts.First(Function(x) x.Role = "vae")
                    Dim plain = original.Resize(tw, th)
                    Dim cleanText = Localizer.T("✨ Adding sharp detail (SeedVR2)…")
                    status?.Invoke(0, cleanText)
                    ' (the chat model's graphics memory is needed now)
                    If AppCore.Settings.Backend = BackendKind.BuiltIn AndAlso AppCore.Engine.CurrentModel IsNot Nothing Then Await AppCore.Engine.StopAsync()
                    result = Await FinishAsync(plain, enlarged, eng.Exe, eng.Cuda, vram, MediaStudio.LocalPath(sv), MediaStudio.LocalPath(vaePart), work,
                                               AddressOf SavePng,
                                               Function(f) PicFiles.Load(f),
                                               Sub(f) status?.Invoke(CInt(f * 100), cleanText), ct)
                    ModelFiles.MarkUsed("media:" & seed.Id)
                    used = If(used = "", "", used & " + ") & "SeedVR2 " & sv.Label.Split(" "c)(0)
                Catch ex As OperationCanceledException When ct.IsCancellationRequested
                    Throw
                Catch ex As Exception
                    ' (the enlarged picture is kept)
                    FailureLog.Write("enlarge", "SeedVR2", ex)
                End Try
            End If
            SavePng(result, file)
            Return used
        Finally
            Try
                Directory.Delete(work, True)
            Catch
            End Try
        End Try
    End Function
End Module
