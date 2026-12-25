Imports System.Threading.Tasks

' Copied from PastTint (polemarxos/PastTint, Core/Pic.vb). Kept as it is there, inside its own namespace, so the two
' stay easy to compare; LocalMind-specific glue is in RestoreTools.vb.
Namespace PastTintCore

''' <summary>A picture in memory: 3 bytes per pixel, blue green red, without gaps between rows.</summary>
Public Class Pic
    Public ReadOnly W As Integer, H As Integer
    Public ReadOnly D As Byte()
    Private _smaller As Pic

    Public Sub New(w As Integer, h As Integer, Optional data As Byte() = Nothing)
        If w < 1 OrElse h < 1 Then Throw New ArgumentException("Empty picture")
        Me.W = w : Me.H = h
        D = If(data, New Byte(w * h * 3 - 1) {})
        If D.Length <> w * h * 3 Then Throw New ArgumentException("Wrong picture size")
    End Sub

    Public Function Clone() As Pic
        Return New Pic(W, H, DirectCast(D.Clone(), Byte()))
    End Function

    ''' <summary>Half the size each step; level 0 is the picture itself. Used to draw it small without flicker.</summary>
    Public Function Level(n As Integer) As Pic
        Dim p = Me
        For i = 1 To n
            If p.W < 2 OrElse p.H < 2 Then Exit For
            SyncLock p
                If p._smaller Is Nothing Then p._smaller = p.Half()
            End SyncLock
            p = p._smaller
        Next
        Return p
    End Function

    Public Sub Changed()
        _smaller = Nothing
    End Sub

    Private Function Half() As Pic
        Dim r As New Pic(Math.Max(1, W \ 2), Math.Max(1, H \ 2))
        Dim src = D, dst = r.D, sw = W, dw = r.W
        Parallel.For(0, r.H, Sub(y)
                                 Dim a = y * 2 * sw * 3, b = a + sw * 3, o = y * dw * 3
                                 For x = 0 To dw * 3 - 1 Step 3
                                     For c = 0 To 2
                                         dst(o + x + c) = CByte((CInt(src(a + x * 2 + c)) + src(a + x * 2 + 3 + c) + src(b + x * 2 + c) + src(b + x * 2 + 3 + c) + 2) >> 2)
                                     Next
                                 Next
                             End Sub)
        Return r
    End Function

    ''' <summary>Any size: averages when it gets smaller, interpolates when it gets larger.</summary>
    Public Function Resize(nw As Integer, nh As Integer) As Pic
        If nw = W AndAlso nh = H Then Return Clone()
        Dim ratio = Math.Min(W / CDbl(nw), H / CDbl(nh))
        Dim src = Level(If(ratio >= 2, CInt(Math.Floor(Math.Log2(ratio))), 0))
        Dim r As New Pic(nw, nh)
        Dim fx = src.W / CDbl(nw), fy = src.H / CDbl(nh)
        ' a box as large as one new pixel, sampled 2 x 2
        Dim many = Math.Max(fx, fy) > 1.05
        Parallel.For(0, nh, Sub(y)
                                Dim v0 = 0.0F, v1 = 0.0F, v2 = 0.0F
                                For x = 0 To nw - 1
                                    Dim s0 = 0.0F, s1 = 0.0F, s2 = 0.0F
                                    If many Then
                                        For j = 0 To 1
                                            For i = 0 To 1
                                                src.Sample((x + 0.25 + 0.5 * i) * fx - 0.5, (y + 0.25 + 0.5 * j) * fy - 0.5, v0, v1, v2)
                                                s0 += v0 : s1 += v1 : s2 += v2
                                            Next
                                        Next
                                        s0 *= 0.25F : s1 *= 0.25F : s2 *= 0.25F
                                    Else
                                        src.Sample((x + 0.5) * fx - 0.5, (y + 0.5) * fy - 0.5, s0, s1, s2)
                                    End If
                                    Dim o = (y * nw + x) * 3
                                    r.D(o) = ToByte(s0) : r.D(o + 1) = ToByte(s1) : r.D(o + 2) = ToByte(s2)
                                Next
                            End Sub)
        Return r
    End Function

    ''' <summary>Bilinear; pixel centres are at whole numbers, outside the picture the edge repeats.</summary>
    Public Sub Sample(x As Double, y As Double, ByRef b As Single, ByRef g As Single, ByRef r As Single)
        If x < 0 Then x = 0 Else If x > W - 1 Then x = W - 1
        If y < 0 Then y = 0 Else If y > H - 1 Then y = H - 1
        Dim x0 = CInt(Fix(x)), y0 = CInt(Fix(y))
        Dim tx = CSng(x - x0), ty = CSng(y - y0)
        Dim i = (y0 * W + x0) * 3
        Dim dx = If(x0 < W - 1, 3, 0), dy = If(y0 < H - 1, W * 3, 0)
        Dim a00 = (1 - tx) * (1 - ty), a10 = tx * (1 - ty), a01 = (1 - tx) * ty, a11 = tx * ty
        b = D(i) * a00 + D(i + dx) * a10 + D(i + dy) * a01 + D(i + dx + dy) * a11
        g = D(i + 1) * a00 + D(i + dx + 1) * a10 + D(i + dy + 1) * a01 + D(i + dx + dy + 1) * a11
        r = D(i + 2) * a00 + D(i + dx + 2) * a10 + D(i + dy + 2) * a01 + D(i + dx + dy + 2) * a11
    End Sub

    Public Shared Function ToByte(v As Single) As Byte
        If v <= 0 Then Return 0
        If v >= 255 Then Return 255
        Return CByte(Fix(v + 0.5F))
    End Function

    Public Shared Function Luma(b As Single, g As Single, r As Single) As Single
        Return 0.114F * b + 0.587F * g + 0.299F * r
    End Function

    Public Function Rotate(quarters As Integer) As Pic
        quarters = ((quarters Mod 4) + 4) Mod 4
        If quarters = 0 Then Return Me
        Dim r As New Pic(If(quarters = 2, W, H), If(quarters = 2, H, W))
        For y = 0 To H - 1
            For x = 0 To W - 1
                Dim s = (y * W + x) * 3, t = Planes.Turned(x, y, W, H, quarters) * 3
                r.D(t) = D(s) : r.D(t + 1) = D(s + 1) : r.D(t + 2) = D(s + 2)
            Next
        Next
        Return r
    End Function

    Public Function Crop(x As Integer, y As Integer, cw As Integer, ch As Integer) As Pic
        Dim r As New Pic(cw, ch)
        For j = 0 To ch - 1
            Buffer.BlockCopy(D, ((y + j) * W + x) * 3, r.D, j * cw * 3, cw * 3)
        Next
        Return r
    End Function

    ''' <summary>True for black and white and for one-colour (sepia) photos.</summary>
    Public Function IsMono() As Boolean
        ' in a toned photo the colour only depends on the brightness, so inside one brightness step it hardly varies
        Dim n(31) As Double, s1(31) As Double, s2(31) As Double, q1(31) As Double, q2(31) As Double
        Dim stepSize = Math.Max(1, CInt(Math.Sqrt(CDbl(W) * H / 60000)))
        Dim p = Level(If(stepSize >= 2, 1, 0))
        For y = 0 To p.H - 1 Step stepSize
            For x = 0 To p.W - 1 Step stepSize
                Dim i = (y * p.W + x) * 3
                Dim k = CInt(Fix(Luma(p.D(i), p.D(i + 1), p.D(i + 2)))) \ 8
                Dim u = CInt(p.D(i + 2)) - p.D(i + 1), v = CInt(p.D(i)) - p.D(i + 1)
                n(k) += 1 : s1(k) += u : s2(k) += v : q1(k) += u * u : q2(k) += v * v
            Next
        Next
        Dim total = 0.0, spread = 0.0
        For k = 0 To 31
            If n(k) < 2 Then Continue For
            total += n(k)
            spread += q1(k) - s1(k) * s1(k) / n(k) + q2(k) - s2(k) * s2(k) / n(k)
        Next
        Return total = 0 OrElse Math.Sqrt(spread / total) < 9
    End Function

    ''' <summary>
    ''' True for a colour print whose dyes have faded: then even the darkest parts, which should be nearly black, have a strong tint.
    ''' </summary>
    Public Function IsFaded() As Boolean
        Dim lev = 0
        While Math.Max(W >> lev, H >> lev) > 700 : lev += 1 : End While
        Dim p = Level(lev), hist(255) As Integer, n = 0
        For i = 0 To p.D.Length - 3 Step 3 : hist(CInt(Fix(Luma(p.D(i), p.D(i + 1), p.D(i + 2))))) += 1 : n += 1 : Next
        Dim limit = 0, s = 0
        While limit < 255 AndAlso s + hist(limit) < n * 0.06 : s += hist(limit) : limit += 1 : End While
        Dim a = 0.0, b = 0.0, k = 0, l1 = 0F, a1 = 0F, b1 = 0F, light = 0.0
        For i = 0 To p.D.Length - 3 Step 3
            If Luma(p.D(i), p.D(i + 1), p.D(i + 2)) > limit Then Continue For
            LabColor.FromRgb(p.D(i + 2), p.D(i + 1), p.D(i), l1, a1, b1)
            a += a1 : b += b1 : light += l1 : k += 1
        Next
        ' real dark colours are darker than faded ones
        Return k > 0 AndAlso Math.Sqrt(a * a + b * b) / k > 15 AndAlso light / k > 14
    End Function

    ''' <summary>The part inside a black or white scan border, or the whole picture.</summary>
    Public Function InnerPart() As (X As Integer, Y As Integer, W As Integer, H As Integer)
        Dim lev = 0
        While Math.Max(W >> lev, H >> lev) > 1200 : lev += 1 : End While
        Dim p = Level(lev)
        Dim l = 0, t = 0, r = p.W - 1, b = p.H - 1
        Dim maxX = CInt(p.W * 0.16), maxY = CInt(p.H * 0.16)
        ' a border can have several layers (white paper, then a black frame), so look for the last border line near each edge
        For i = 0 To maxX : If Flat(p, i, 0, 0, 1) Then l = i + 1
        Next
        For i = 0 To maxX : If Flat(p, p.W - 1 - i, 0, 0, 1) Then r = p.W - 2 - i
        Next
        For i = 0 To maxY : If Flat(p, 0, i, 1, 0) Then t = i + 1
        Next
        For i = 0 To maxY : If Flat(p, 0, p.H - 1 - i, 1, 0) Then b = p.H - 2 - i
        Next
        If l = 0 AndAlso t = 0 AndAlso r = p.W - 1 AndAlso b = p.H - 1 Then Return (0, 0, W, H)
        Dim pad = Math.Max(2, p.W \ 200)
        If l > 0 Then l += pad
        If t > 0 Then t += pad
        If r < p.W - 1 Then r -= pad
        If b < p.H - 1 Then b -= pad
        Dim k = 1 << lev
        Return (l * k, t * k, Math.Min(W - l * k, (r - l + 1) * k), Math.Min(H - t * k, (b - t + 1) * k))
    End Function

    ''' <summary>A line counts as border when at least 90 % of it is nearly black or nearly white.</summary>
    Private Shared Function Flat(p As Pic, x As Integer, y As Integer, dx As Integer, dy As Integer) As Boolean
        Dim n = If(dx = 1, p.W, p.H), black = 0, white = 0
        ' leave out the ends: they cross the other borders
        Dim a = n \ 6, b = n - n \ 6
        For i = a To b - 1
            Dim o = ((y + dy * i) * p.W + x + dx * i) * 3
            Dim v = Luma(p.D(o), p.D(o + 1), p.D(o + 2))
            If v < 26 Then black += 1
            If v > 250 Then white += 1
        Next
        Return Math.Max(black, white) >= (b - a) * 0.9
    End Function
End Class

''' <summary>One-channel layers (masks and painted colour).</summary>
Public Module Planes
    ''' <summary>Index of a pixel after turning the picture by quarters, clockwise.</summary>
    Public Function Turned(x As Integer, y As Integer, w As Integer, h As Integer, quarters As Integer) As Integer
        Select Case quarters
            Case 1 : Return x * h + (h - 1 - y)
            Case 2 : Return (h - 1 - y) * w + (w - 1 - x)
            Case 3 : Return (w - 1 - x) * h + y
            Case Else : Return y * w + x
        End Select
    End Function

    Public Function Rotate(Of TItem)(a As TItem(), w As Integer, h As Integer, quarters As Integer) As TItem()
        If a Is Nothing Then Return Nothing
        Dim r(a.Length - 1) As TItem
        For y = 0 To h - 1
            For x = 0 To w - 1
                r(Turned(x, y, w, h, quarters)) = a(y * w + x)
            Next
        Next
        Return r
    End Function

    Public Function Crop(Of TItem)(a As TItem(), w As Integer, x As Integer, y As Integer, cw As Integer, ch As Integer) As TItem()
        If a Is Nothing Then Return Nothing
        Dim r(cw * ch - 1) As TItem
        For j = 0 To ch - 1
            Array.Copy(a, (y + j) * w + x, r, j * cw, cw)
        Next
        Return r
    End Function

    ''' <summary>Grows the marked parts by r pixels (square).</summary>
    Public Function Grow(m As Byte(), w As Integer, h As Integer, r As Integer) As Byte()
        If r < 1 Then Return DirectCast(m.Clone(), Byte())
        Dim t(m.Length - 1) As Byte, o(m.Length - 1) As Byte
        Parallel.For(0, h, Sub(y)
                               Dim last = -1000000
                               For x = 0 To w - 1
                                   If m(y * w + x) <> 0 Then last = x
                                   If x - last <= r Then t(y * w + x) = 255
                               Next
                               last = 1000000
                               For x = w - 1 To 0 Step -1
                                   If m(y * w + x) <> 0 Then last = x
                                   If last - x <= r Then t(y * w + x) = 255
                               Next
                           End Sub)
        Parallel.For(0, w, Sub(x)
                               Dim last = -1000000
                               For y = 0 To h - 1
                                   If t(y * w + x) <> 0 Then last = y
                                   If y - last <= r Then o(y * w + x) = 255
                               Next
                               last = 1000000
                               For y = h - 1 To 0 Step -1
                                   If t(y * w + x) <> 0 Then last = y
                                   If last - y <= r Then o(y * w + x) = 255
                               Next
                           End Sub)
        Return o
    End Function

    ''' <summary>Softens the edge of a mask but keeps the marked pixels fully marked.</summary>
    Public Function Feather(m As Byte(), w As Integer, h As Integer, r As Integer) As Byte()
        If r < 1 Then Return DirectCast(m.Clone(), Byte())
        Dim t(m.Length - 1) As Integer, o(m.Length - 1) As Byte
        Dim n = 2 * r + 1
        Parallel.For(0, h, Sub(y)
                               Dim s = 0
                               For x = -r To w - 1 + r
                                   If x + r < w AndAlso x + r >= 0 Then s += m(y * w + x + r)
                                   If x - r - 1 >= 0 AndAlso x - r - 1 < w Then s -= m(y * w + x - r - 1)
                                   If x >= 0 AndAlso x < w Then t(y * w + x) = s
                               Next
                           End Sub)
        Parallel.For(0, w, Sub(x)
                               Dim s = 0
                               For y = -r To h - 1 + r
                                   If y + r < h AndAlso y + r >= 0 Then s += t((y + r) * w + x)
                                   If y - r - 1 >= 0 AndAlso y - r - 1 < h Then s -= t((y - r - 1) * w + x)
                                   If y >= 0 AndAlso y < h Then o(y * w + x) = Math.Max(m(y * w + x), CByte(s \ (n * n)))
                               Next
                           End Sub)
        Return o
    End Function
End Module

''' <summary>Conversion between screen colours and CIE Lab (D65), with tables because it runs for every pixel.</summary>
Public Module LabColor
    Private ReadOnly Lin(255) As Single
    Private ReadOnly Gamma(8192) As Single
    Public ReadOnly GreyToL(255) As Single

    Sub New()
        For i = 0 To 255
            Dim v = i / 255.0
            Lin(i) = CSng(If(v <= 0.04045, v / 12.92, Math.Pow((v + 0.055) / 1.055, 2.4)))
            GreyToL(i) = CSng(116 * F(Lin(i)) - 16)
        Next
        For i = 0 To 8192
            Dim v = i / 8192.0
            Gamma(i) = CSng(255 * If(v <= 0.0031308, 12.92 * v, 1.055 * Math.Pow(v, 1 / 2.4) - 0.055))
        Next
    End Sub

    Private Function F(t As Double) As Double
        Return If(t > 0.008856452, Math.Cbrt(t), t * 7.787037 + 16.0 / 116)
    End Function

    Private Function Inv(t As Single) As Single
        Return If(t > 0.2068966F, t * t * t, (t - 16.0F / 116) * 0.1284185F)
    End Function

    Private Function Screen(v As Single) As Single
        If v <= 0 Then Return 0
        If v >= 1 Then Return 255
        Return Gamma(CInt(Fix(v * 8192 + 0.5F)))
    End Function

    ''' <summary>Lightness of a grey value from 0 to 255 with decimals.</summary>
    Public Function LFromGrey(v As Single) As Single
        If v <= 0 Then Return 0
        If v >= 255 Then Return 100
        Dim i = CInt(Fix(v))
        Return GreyToL(i) + (GreyToL(i + 1) - GreyToL(i)) * (v - i)
    End Function

    Public Sub FromRgb(r As Integer, g As Integer, b As Integer, ByRef l As Single, ByRef a As Single, ByRef bb As Single)
        Dim lr = Lin(r), lg = Lin(g), lb = Lin(b)
        Dim x = F((0.4124564 * lr + 0.3575761 * lg + 0.1804375 * lb) / 0.95047)
        Dim y = F(0.2126729 * lr + 0.7151522 * lg + 0.072175 * lb)
        Dim z = F((0.0193339 * lr + 0.119192 * lg + 0.9503041 * lb) / 1.08883)
        l = CSng(116 * y - 16) : a = CSng(500 * (x - y)) : bb = CSng(200 * (y - z))
    End Sub

    Public Sub ToRgb(l As Single, a As Single, b As Single, ByRef r As Single, ByRef g As Single, ByRef bl As Single)
        Dim fy = (l + 16) / 116
        Dim x = Inv(fy + a / 500) * 0.95047F, y = Inv(fy), z = Inv(fy - b / 200) * 1.08883F
        r = Screen(3.2404542F * x - 1.5371385F * y - 0.4985314F * z)
        g = Screen(-0.969266F * x + 1.8760108F * y + 0.041556F * z)
        bl = Screen(0.0556434F * x - 0.2040259F * y + 1.0572252F * z)
    End Sub

    ''' <summary>The most colour a tone can carry: nearly none in deep shadows and burnt-out whites.</summary>
    Public Function MostChroma(l As Single, cap As Single) As Single
        Dim k = l / 45
        If k > 1 Then k = 1
        If k < 0.12F Then k = 0.12F
        Dim w = (100 - l) / 12
        If w > 1 Then w = 1
        If w < 0 Then w = 0
        Return cap * k * w
    End Function
End Module

End Namespace
