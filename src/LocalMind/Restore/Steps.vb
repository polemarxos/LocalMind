Imports System.Threading
Imports Microsoft.ML.OnnxRuntime.Tensors

' Copied from PastTint (polemarxos/PastTint, Core/Steps.vb). Kept as it is there, inside its own namespace, so the two
' stay easy to compare; LocalMind-specific glue is in RestoreTools.vb.
Namespace PastTintCore

    ''' <summary>Finds scratches, creases and dust.</summary>
    Public Module ScratchFinder
        ''' <summary>
        ''' Probability per pixel, 0 to 255, in the size of the photo. Looks twice: large for fine scratches, small for wide tears and holes.
        ''' </summary>
        Public Function Find(nets As Nets, p As Pic) As Byte()
            Dim side = Math.Min(If(nets.OnGpu, 1536, 1024), Math.Max(p.W, p.H))
            Dim a = Look(nets, p, side), b = Look(nets, p, side \ 2)
            For i = 0 To a.Length - 1
                If b(i) > a(i) Then a(i) = b(i)
            Next
            Return a
        End Function

        Private Function Look(nets As Nets, p As Pic, side As Integer) As Byte()
            Dim k = side / CDbl(Math.Max(p.W, p.H))
            Dim w = Math.Max(16, CInt(p.W * k / 16) * 16), h = Math.Max(16, CInt(p.H * k / 16) * 16)
            Dim s = p.Resize(w, h)
            Dim t As New DenseTensor(Of Single)({1, 1, h, w})
            Dim data(w * h - 1) As Single
            For i = 0 To w * h - 1
                data(i) = Pic.Luma(s.D(i * 3), s.D(i * 3 + 1), s.D(i * 3 + 2)) / 127.5F - 1
            Next
            data.AsSpan().CopyTo(t.Buffer.Span)
            Dim o = nets.Run("scratch", t).Values.First()
            Dim r(p.W * p.H - 1) As Byte
            Parallel.For(0, p.H, Sub(y)
                                     Dim fy = Math.Clamp((y + 0.5) * h / p.H - 0.5, 0, h - 1)
                                     Dim y0 = CInt(Fix(fy)), y1 = Math.Min(h - 1, y0 + 1), ty = CSng(fy - y0)
                                     For x = 0 To p.W - 1
                                         Dim fx = Math.Clamp((x + 0.5) * w / p.W - 0.5, 0, w - 1)
                                         Dim x0 = CInt(Fix(fx)), x1 = Math.Min(w - 1, x0 + 1), tx = CSng(fx - x0)
                                         Dim v = (o(y0 * w + x0) * (1 - tx) + o(y0 * w + x1) * tx) * (1 - ty) + (o(y1 * w + x0) * (1 - tx) + o(y1 * w + x1) * tx) * ty
                                         r(y * p.W + x) = Pic.ToByte(v * 255)
                                     Next
                                 End Sub)
            Return r
        End Function

        ''' <summary>0 for a photo with a few scratches, 1 for one that was folded or torn.</summary>
        Public Function Severity(found As Byte()) As Double
            If found Is Nothing Then Return 0
            Dim n = 0
            For Each v In found : If v > 102 Then n += 1
            Next
            Return Math.Clamp((n / CDbl(found.Length) - 0.012) / 0.03, 0, 1)
        End Function

        ''' <summary>
        ''' The parts to repair: what was found, plus what the user painted, minus what the user rubbed out (1 = add, 2 = keep).
        ''' In a badly damaged photo the marks get wider, because folds have a shadow next to them; but not on eyes, nose and mouth.
        ''' </summary>
        Public Function Mask(found As Byte(), user As Byte(), w As Integer, h As Integer, sensitivity As Double, Optional severity As Double = 0, Optional faces As List(Of Face) = Nothing) As Byte()
            Dim m(w * h - 1) As Byte
            If found IsNot Nothing Then
                Dim limit = CInt((0.8 - 0.7 * sensitivity - 0.15 * severity) * 255), side = Math.Max(w, h)
                For i = 0 To m.Length - 1
                    If found(i) > limit Then m(i) = 255
                Next
                Dim thin = m
                m = Planes.Grow(thin, w, h, Math.Max(1, CInt(side / 1024.0 * (2 + severity))))
                If severity > 0 Then
                    ' the thick parts: what is left after taking off the edge
                    Dim off(m.Length - 1) As Byte
                    For i = 0 To m.Length - 1 : If thin(i) = 0 Then off(i) = 255
                    Next
                    off = Planes.Grow(off, w, h, Math.Max(1, CInt(side / 512.0)))
                    For i = 0 To m.Length - 1 : off(i) = CByte(255 - off(i)) : Next
                    Dim wide = Planes.Grow(off, w, h, Math.Max(1, CInt(side / 1024.0 * 11 * severity)))
                    Dim careful = Features(faces, w, h)
                    For i = 0 To m.Length - 1
                        If wide(i) <> 0 AndAlso (careful Is Nothing OrElse careful(i) = 0) Then m(i) = 255
                    Next
                End If
            End If
            If user IsNot Nothing Then
                For i = 0 To m.Length - 1
                    If user(i) = 1 Then m(i) = 255
                    If user(i) = 2 Then m(i) = 0
                Next
            End If
            Return m
        End Function

        ''' <summary>Eyes, nose and mouth of every face.</summary>
        Private Function Features(faces As List(Of Face), w As Integer, h As Integer) As Byte()
            If faces Is Nothing OrElse faces.Count = 0 Then Return Nothing
            Dim r(w * h - 1) As Byte
            For Each f In faces
                Dim q = f.Points
                Dim eye = Math.Sqrt((q(2) - q(0)) ^ 2 + (q(3) - q(1)) ^ 2)
                Dim spots = {(q(0), q(1), 0.36, 0.26), (q(2), q(3), 0.36, 0.26), (q(4), q(5), 0.28, 0.28), ((q(6) + q(8)) / 2, (q(7) + q(9)) / 2, 0.62, 0.32)}
                For Each s In spots
                    Dim rx = s.Item3 * eye, ry = s.Item4 * eye
                    For y = Math.Max(0, CInt(s.Item2 - ry)) To Math.Min(h - 1, CInt(s.Item2 + ry))
                        For x = Math.Max(0, CInt(s.Item1 - rx)) To Math.Min(w - 1, CInt(s.Item1 + rx))
                            If ((x - s.Item1) / rx) ^ 2 + ((y - s.Item2) / ry) ^ 2 <= 1 Then r(y * w + x) = 255
                        Next
                    Next
                Next
            Next
            Return r
        End Function
    End Module

    ''' <summary>Fills the marked parts from their surroundings.</summary>
    Public Module Inpainter
        Private Const N As Integer = 512

        Public Function Fill(nets As Nets, p As Pic, mask As Byte(), severity As Double, progress As Action(Of Double), ct As CancellationToken) As Pic
            If Not mask.Any(Function(v) v <> 0) Then Return p
            ' a badly damaged photo is repaired at 512 pixels: the network then sees all of it at once and invents fewer folds
            Dim k = Math.Min(1.0, If(severity >= 0.5, 512.0, 2048.0) / Math.Max(p.W, p.H))
            Dim w = Math.Max(1, CInt(p.W * k)), h = Math.Max(1, CInt(p.H * k))
            Dim work = If(k < 1, p.Resize(w, h), p.Clone())
            Dim m(w * h - 1) As Byte
            For y = 0 To p.H - 1
                Dim yy = Math.Min(h - 1, CInt(Fix(y * CDbl(h) / p.H)))
                For x = 0 To p.W - 1
                    If mask(y * p.W + x) <> 0 Then m(yy * w + Math.Min(w - 1, CInt(Fix(x * CDbl(w) / p.W)))) = 255
                Next
            Next
            Dim total = 0
            For Each v In m : If v <> 0 Then total += 1
            Next
            Dim left = total
            Dim img As New DenseTensor(Of Single)({1, 3, N, N}), hole As New DenseTensor(Of Single)({1, 1, N, N})
            ' one window after the other: each one sees what the earlier ones already filled
            For y = 0 To h - 1
                For x = 0 To w - 1
                    If m(y * w + x) = 0 Then Continue For
                    ct.ThrowIfCancellationRequested()
                    Dim x0 = Math.Clamp(x - 150, 0, Math.Max(0, w - N)), y0 = Math.Clamp(y - 100, 0, Math.Max(0, h - N))
                    Dim a = img.Buffer.Span, b = hole.Buffer.Span
                    For j = 0 To N - 1
                        Dim sy = Mirror(y0 + j, h)
                        For i = 0 To N - 1
                            Dim sx = Mirror(x0 + i, w)
                            Dim o = (sy * w + sx) * 3, q = j * N + i
                            a(q) = work.D(o + 2) / 255.0F
                            a(N * N + q) = work.D(o + 1) / 255.0F
                            a(2 * N * N + q) = work.D(o) / 255.0F
                            b(q) = If(m(sy * w + sx) <> 0, 1.0F, 0.0F)
                        Next
                    Next
                    Dim r = nets.Run("lama", img, hole).Values.First()
                    ' keep a margin where the network had little to look at, except at the edges of the photo
                    Dim ax = If(x0 = 0, 0, 64), ay = If(y0 = 0, 0, 64)
                    Dim bx = If(x0 + N >= w, w - x0, N - 64), by = If(y0 + N >= h, h - y0, N - 64)
                    For j = ay To by - 1
                        For i = ax To bx - 1
                            Dim t = (y0 + j) * w + x0 + i
                            If m(t) = 0 Then Continue For
                            Dim q = j * N + i
                            work.D(t * 3 + 2) = Pic.ToByte(r(q)) : work.D(t * 3 + 1) = Pic.ToByte(r(N * N + q)) : work.D(t * 3) = Pic.ToByte(r(2 * N * N + q))
                            m(t) = 0
                            left -= 1
                        Next
                    Next
                    progress?.Invoke((total - left) / CDbl(total))
                Next
            Next
            work.Changed()
            Dim soft = Planes.Feather(mask, p.W, p.H, Math.Max(1, Math.Max(p.W, p.H) \ 900))
            Dim res = p.Clone()
            Dim fx = w / CDbl(p.W), fy = h / CDbl(p.H)
            Parallel.For(0, p.H, Sub(y)
                                     Dim s0 = 0.0F, s1 = 0.0F, s2 = 0.0F
                                     For x = 0 To p.W - 1
                                         Dim v = soft(y * p.W + x)
                                         If v = 0 Then Continue For
                                         work.Sample((x + 0.5) * fx - 0.5, (y + 0.5) * fy - 0.5, s0, s1, s2)
                                         Dim o = (y * p.W + x) * 3, t = v / 255.0F
                                         res.D(o) = Pic.ToByte(res.D(o) + (s0 - res.D(o)) * t)
                                         res.D(o + 1) = Pic.ToByte(res.D(o + 1) + (s1 - res.D(o + 1)) * t)
                                         res.D(o + 2) = Pic.ToByte(res.D(o + 2) + (s2 - res.D(o + 2)) * t)
                                     Next
                                 End Sub)
            Return res
        End Function

        Friend Function Mirror(i As Integer, n As Integer) As Integer
            If n = 1 Then Return 0
            Dim period = 2 * n - 2
            i = ((i Mod period) + period) Mod period
            Return If(i < n, i, period - i)
        End Function
    End Module

    ''' <summary>Removes grain and blur, and enlarges.</summary>
    Public Module Upscaler
        Private Const Core As Integer = 224, Pad As Integer = 16, N As Integer = Core + 2 * Pad

        Public Function Run(nets As Nets, p As Pic, scale As Integer, grain As Double, progress As Action(Of Double), ct As CancellationToken) As Pic
            Dim tw = p.W * scale, th = p.H * scale
            Dim amount = CSng(If(scale > 1, 0.5 + 0.5 * grain, grain))
            ' for a photo that keeps its size, a large scan is halved first: its finest pixels are only film grain
            Dim halve = scale = 1 AndAlso Math.Max(p.W, p.H) > 1600
            Dim src = If(halve, p.Resize((p.W + 1) \ 2, (p.H + 1) \ 2), p)
            Dim r = 4 \ If(halve, 2, scale)
            Dim id = If(nets.OnGpu, "x4plus", "x4fast")
            Dim out As New Pic(tw, th)
            Dim nx = (src.W + Core - 1) \ Core, ny = (src.H + Core - 1) \ Core
            Dim t As New DenseTensor(Of Single)({1, 3, N, N})
            Dim bw = p.W, bh = p.H
            For ty = 0 To ny - 1
                For tx = 0 To nx - 1
                    ct.ThrowIfCancellationRequested()
                    Dim x0 = tx * Core - Pad, y0 = ty * Core - Pad
                    Dim s = t.Buffer.Span
                    For j = 0 To N - 1
                        Dim sy = Inpainter.Mirror(y0 + j, src.H)
                        For i = 0 To N - 1
                            Dim o = (sy * src.W + Inpainter.Mirror(x0 + i, src.W)) * 3, q = j * N + i
                            s(q) = src.D(o + 2) / 255.0F
                            s(N * N + q) = src.D(o + 1) / 255.0F
                            s(2 * N * N + q) = src.D(o) / 255.0F
                        Next
                    Next
                    Dim net = nets.Run(id, t).Values.First()
                    Dim big = N * 4, plane = big * big, per = Core * 4 \ r
                    Dim ox = tx * per, oy = ty * per
                    Dim f = 255.0F / (r * r)
                    Parallel.For(0, Math.Min(per, th - oy),
                        Sub(j)
                            Dim b = 0.0F, g = 0.0F, rr = 0.0F
                            For i = 0 To Math.Min(per, tw - ox) - 1
                                Dim v0 = 0.0F, v1 = 0.0F, v2 = 0.0F
                                For jj = 0 To r - 1
                                    Dim q = (Pad * 4 + j * r + jj) * big + Pad * 4 + i * r
                                    For ii = 0 To r - 1
                                        v2 += net(q + ii) : v1 += net(plane + q + ii) : v0 += net(2 * plane + q + ii)
                                    Next
                                Next
                                p.Sample((ox + i + 0.5) / scale - 0.5, (oy + j + 0.5) / scale - 0.5, b, g, rr)
                                Dim o = ((oy + j) * tw + ox + i) * 3
                                out.D(o) = Pic.ToByte(b + (v0 * f - b) * amount)
                                out.D(o + 1) = Pic.ToByte(g + (v1 * f - g) * amount)
                                out.D(o + 2) = Pic.ToByte(rr + (v2 * f - rr) * amount)
                            Next
                        End Sub)
                    progress?.Invoke((ty * nx + tx + 1) / CDbl(nx * ny))
                Next
            Next
            Return out
        End Function
    End Module

    Public Class Face
        Public Property X As Double
        Public Property Y As Double
        Public Property W As Double
        Public Property H As Double
        Public Property Score As Double
        ''' <summary>Left eye, right eye, nose, left and right corner of the mouth (as seen in the picture): x, y, x, y…</summary>
        Public Property Points As Double()
    End Class

    ''' <summary>Finds faces with YuNet.</summary>
    Public Module FaceFinder
        Private Const N As Integer = 640

        Public Function Find(nets As Nets, p As Pic, ct As CancellationToken) As List(Of Face)
            Dim all As New List(Of Face)
            Dim side = Math.Max(p.W, p.H)
            Scan(nets, p, 0, 0, side, all)
            ' group photos: look again at quarters so that small faces are large enough to be seen
            If side > 900 Then
                Dim cell = CInt(side * 0.6)
                For Each y In Starts(p.H, cell)
                    For Each x In Starts(p.W, cell)
                        ct.ThrowIfCancellationRequested()
                        Scan(nets, p, x, y, cell, all)
                    Next
                Next
            End If
            Return Best(all)
        End Function

        Private Function Starts(size As Integer, cell As Integer) As Integer()
            Return If(size <= cell, {0}, {0, size - cell})
        End Function

        Private Sub Scan(nets As Nets, p As Pic, x0 As Integer, y0 As Integer, side As Integer, found As List(Of Face))
            Dim w = Math.Min(side, p.W - x0), h = Math.Min(side, p.H - y0)
            Dim k = N / CDbl(side)
            Dim part = If(w = p.W AndAlso h = p.H, p, p.Crop(x0, y0, w, h)).Resize(Math.Max(1, CInt(w * k)), Math.Max(1, CInt(h * k)))
            Dim t As New DenseTensor(Of Single)({1, 3, N, N})
            Dim s = t.Buffer.Span
            For y = 0 To Math.Min(N, part.H) - 1
                For x = 0 To Math.Min(N, part.W) - 1
                    Dim o = (y * part.W + x) * 3
                    For c = 0 To 2 : s(c * N * N + y * N + x) = part.D(o + c) : Next
                Next
            Next
            Dim r = nets.Run("yunet", t)
            For Each st In {8, 16, 32}
                Dim cols = N \ st, cls = r("cls_" & st), obj = r("obj_" & st), box = r("bbox_" & st), kps = r("kps_" & st)
                For i = 0 To cls.Length - 1
                    Dim score = Math.Sqrt(Math.Clamp(cls(i), 0, 1) * Math.Clamp(obj(i), 0, 1))
                    If score < 0.7 Then Continue For
                    Dim cx = i Mod cols, cy = i \ cols
                    Dim bw = Math.Exp(box(i * 4 + 2)) * st, bh = Math.Exp(box(i * 4 + 3)) * st
                    Dim f As New Face With {.Score = score, .W = bw / k, .H = bh / k, .Points = New Double(9) {}}
                    f.X = x0 + ((cx + box(i * 4)) * st - bw / 2) / k
                    f.Y = y0 + ((cy + box(i * 4 + 1)) * st - bh / 2) / k
                    For j = 0 To 4
                        f.Points(j * 2) = x0 + (cx + kps(i * 10 + j * 2)) * st / k
                        f.Points(j * 2 + 1) = y0 + (cy + kps(i * 10 + j * 2 + 1)) * st / k
                    Next
                    found.Add(f)
                Next
            Next
        End Sub

        Public Function Best(all As List(Of Face)) As List(Of Face)
            Dim keep As New List(Of Face)
            For Each f In all.OrderByDescending(Function(q) q.Score)
                If keep.All(Function(g) Overlap(f, g) < 0.35) Then keep.Add(f)
            Next
            Return keep
        End Function

        Private Function Overlap(a As Face, b As Face) As Double
            Dim w = Math.Min(a.X + a.W, b.X + b.W) - Math.Max(a.X, b.X), h = Math.Min(a.Y + a.H, b.Y + b.H) - Math.Max(a.Y, b.Y)
            If w <= 0 OrElse h <= 0 Then Return 0
            ' against the smaller one: a cut-off face at the edge of a quarter is the same face
            Return w * h / Math.Min(a.W * a.H, b.W * b.H)
        End Function
    End Module

    ''' <summary>Restores faces with GFPGAN and puts them back in place.</summary>
    Public Module FaceRestorer
        Private Const N As Integer = 512
        Private ReadOnly Model As Double() = {192.98138, 239.94708, 318.90277, 240.1936, 256.63416, 314.01935, 201.26117, 371.41043, 313.08905, 371.15118}

        ''' <summary>The turn, size and shift that best move the five points of a face onto the model: u = a·x − b·y + c, v = b·x + a·y + d.</summary>
        Public Function Align(points As Double()) As (A As Double, B As Double, C As Double, D As Double)
            Dim mx = 0.0, my = 0.0, mu = 0.0, mv = 0.0
            For i = 0 To 4
                mx += points(i * 2) / 5 : my += points(i * 2 + 1) / 5 : mu += Model(i * 2) / 5 : mv += Model(i * 2 + 1) / 5
            Next
            Dim p = 0.0, q = 0.0, s = 0.0
            For i = 0 To 4
                Dim x = points(i * 2) - mx, y = points(i * 2 + 1) - my, u = Model(i * 2) - mu, v = Model(i * 2 + 1) - mv
                p += x * u + y * v : q += x * v - y * u : s += x * x + y * y
            Next
            If s < 0.000001 Then Return (0, 0, 0, 0)
            Dim a = p / s, b = q / s
            Return (a, b, mu - a * mx + b * my, mv - b * mx - a * my)
        End Function

        ''' <summary>A copy of target with the restored faces. source is the photo before enlarging, target is scale times larger.</summary>
        Public Function Run(nets As Nets, source As Pic, target As Pic, scale As Integer, faces As List(Of Face), mono As Boolean, progress As Action(Of Double), ct As CancellationToken) As Pic
            Dim res = target.Clone()
            For n_ = 0 To faces.Count - 1
                ct.ThrowIfCancellationRequested()
                One(nets, source, res, scale, faces(n_), mono)
                progress?.Invoke((n_ + 1) / CDbl(faces.Count))
            Next
            Return res
        End Function

        ''' <summary>Too small faces would be invented, not restored; very large ones are already sharper than the network's 512 pixels.</summary>
        Public Function Usable(f As Face) As Boolean
            Dim m = Align(f.Points)
            Dim k = Math.Sqrt(m.A * m.A + m.B * m.B)
            Return k > 0.35 AndAlso k < 16
        End Function

        Private Sub One(nets As Nets, source As Pic, res As Pic, scale As Integer, f As Face, mono As Boolean)
            Dim m = Align(f.Points)
            Dim k2 = m.A * m.A + m.B * m.B, k = Math.Sqrt(k2)
            Dim lev = Math.Max(0, CInt(Math.Floor(Math.Log2(1 / k))))
            Dim src = source.Level(lev)
            Dim lx = source.W / CDbl(src.W), ly = source.H / CDbl(src.H)
            Dim t As New DenseTensor(Of Single)({1, 3, N, N})
            Dim s = t.Buffer.Span
            Dim b0 = 0.0F, g0 = 0.0F, r0 = 0.0F
            Dim n1 = 0.0, sIn = 0.0, qIn = 0.0
            For v = 0 To N - 1
                For u = 0 To N - 1
                    Dim x = (m.A * (u - m.C) + m.B * (v - m.D)) / k2, y = (-m.B * (u - m.C) + m.A * (v - m.D)) / k2
                    src.Sample((x + 0.5) / lx - 0.5, (y + 0.5) / ly - 0.5, b0, g0, r0)
                    Dim q = v * N + u
                    s(q) = r0 / 127.5F - 1 : s(N * N + q) = g0 / 127.5F - 1 : s(2 * N * N + q) = b0 / 127.5F - 1
                    If Central(u, v) Then
                        Dim l = Pic.Luma(b0, g0, r0)
                        n1 += 1 : sIn += l : qIn += l * l
                    End If
                Next
            Next
            Dim o = nets.Run("gfpgan", t).Values.First()
            For i = 0 To o.Length - 1 : o(i) = (Math.Clamp(o(i), -1.0F, 1.0F) + 1) * 127.5F : Next
            Dim sOut = 0.0, qOut = 0.0
            For v = 0 To N - 1
                For u = 0 To N - 1
                    Dim q = v * N + u
                    Dim l = Pic.Luma(o(2 * N * N + q), o(N * N + q), o(q))
                    If mono Then o(q) = l : o(N * N + q) = l : o(2 * N * N + q) = l
                    If Central(u, v) Then sOut += l : qOut += l * l
                Next
            Next
            ' same brightness and contrast as the photo has there
            Dim meanIn = sIn / n1, meanOut = sOut / n1
            Dim gain = CSng(Math.Clamp(Math.Sqrt(Math.Max(1, qIn / n1 - meanIn * meanIn) / Math.Max(1, qOut / n1 - meanOut * meanOut)), 0.6, 1.4))
            Dim shift = CSng(meanIn - meanOut * gain)
            ' where the 512 x 512 window lies in the photo
            Dim xs As New List(Of Double), ys As New List(Of Double)
            For Each c In {(0, 0), (N, 0), (0, N), (N, N)}
                xs.Add((m.A * (c.Item1 - m.C) + m.B * (c.Item2 - m.D)) / k2) : ys.Add((-m.B * (c.Item1 - m.C) + m.A * (c.Item2 - m.D)) / k2)
            Next
            Dim x0 = Math.Max(0, CInt(Math.Floor(xs.Min() * scale))), x1 = Math.Min(res.W - 1, CInt(Math.Ceiling(xs.Max() * scale)))
            Dim y0 = Math.Max(0, CInt(Math.Floor(ys.Min() * scale))), y1 = Math.Min(res.H - 1, CInt(Math.Ceiling(ys.Max() * scale)))
            If x1 < x0 OrElse y1 < y0 Then Return
            ' a face larger than 512 pixels in the photo has more detail than the result, so it gets less of it
            Dim most = CSng(Math.Clamp(k * 1.6, 0.25, 1))
            ' sepia: keep the tint by only changing the brightness
            Parallel.For(y0, y1 + 1, Sub(y)
                                         For x = x0 To x1
                                             Dim px = (x + 0.5) / scale - 0.5, py = (y + 0.5) / scale - 0.5
                                             Dim u = m.A * px - m.B * py + m.C, v = m.B * px + m.A * py + m.D
                                             Dim w = Weight(u, v) * most
                                             If w <= 0 Then Continue For
                                             Dim u0 = Math.Clamp(CInt(Math.Floor(u)), 0, N - 2), v0 = Math.Clamp(CInt(Math.Floor(v)), 0, N - 2)
                                             Dim tu = CSng(u - u0), tv = CSng(v - v0), q = v0 * N + u0
                                             Dim i = (y * res.W + x) * 3
                                             Dim was = Pic.Luma(res.D(i), res.D(i + 1), res.D(i + 2))
                                             For c = 0 To 2
                                                 Dim pl = (2 - c) * N * N + q
                                                 Dim nv = ((o(pl) * (1 - tu) + o(pl + 1) * tu) * (1 - tv) + (o(pl + N) * (1 - tu) + o(pl + N + 1) * tu) * tv) * gain + shift
                                                 If mono Then nv = res.D(i + c) + nv - was
                                                 res.D(i + c) = Pic.ToByte(res.D(i + c) + (nv - res.D(i + c)) * w)
                                             Next
                                         Next
                                     End Sub)
            res.Changed()
        End Sub

        Private Function Central(u As Integer, v As Integer) As Boolean
            Dim x = (u - 256) / 130.0, y = (v - 290) / 165.0
            Return x * x + y * y < 1
        End Function

        ''' <summary>1 on the face, falling to 0 before the edge of the window.</summary>
        Public Function Weight(u As Double, v As Double) As Single
            Dim x = (u - 256) / 225.0, y = (v - 268) / 235.0
            Dim d = Math.Sqrt(x * x + y * y)
            If d >= 1 Then Return 0
            If d <= 0.7 Then Return 1
            Dim t = (1 - d) / 0.3
            Return CSng(t * t * (3 - 2 * t))
        End Function
    End Module

    ''' <summary>Predicts the colours of a grey photo with DDColor.</summary>
    Public Module Colorizer
        Public Const Grid As Integer = 512

        ''' <summary>a and b of CIE Lab for 512 x 512 points: first all a, then all b. small is the photo in that size.</summary>
        Public Function Run(nets As Nets, model As String, small As Pic) As Single()
            Dim t As New DenseTensor(Of Single)({1, 3, Grid, Grid})
            Dim s = t.Buffer.Span
            Dim ls(Grid * Grid - 1) As Single
            For i = 0 To Grid * Grid - 1
                Dim v = Pic.Luma(small.D(i * 3), small.D(i * 3 + 1), small.D(i * 3 + 2))
                s(i) = v / 255 : s(Grid * Grid + i) = v / 255 : s(2 * Grid * Grid + i) = v / 255
                ls(i) = LabColor.LFromGrey(v)
            Next
            Dim ab = nets.Run(model, t).Values.First()
            Dim gain = If(model = "light", 0.85F, 1.0F)
            For i = 0 To Grid * Grid - 1
                Dim a = ab(i) * gain, b = ab(Grid * Grid + i) * gain
                Dim c = CSng(Math.Sqrt(a * a + b * b))
                If c < 0.001F Then Continue For
                Dim most = LabColor.MostChroma(ls(i), 60)
                Dim f = If(most < 0.001F, 0, CSng(most * Math.Tanh(c / most) / c))
                ab(i) = a * f : ab(Grid * Grid + i) = b * f
            Next
            Return ab
        End Function
    End Module

End Namespace
