Imports System.Threading

' Copied from PastTint (polemarxos/PastTint, Core/Work.vb). Kept as it is there, inside its own namespace, so the two
' stay easy to compare; LocalMind-specific glue is in RestoreTools.vb.
Namespace PastTintCore

    ''' <summary>A photo that is being restored: the original, what the user painted, and the result of every step.</summary>
    Public Class Work
        Public Property Source As Pic
        Public Property Recipe As Recipe
        Public Property Mono As Boolean
        ''' <summary>A colour print whose dyes have faded: its colours are of no use any more.</summary>
        Public Property Faded As Boolean

        ''' <summary>Painted repairs: 0 nothing, 1 repair here, 2 leave this alone. Same size as Source.</summary>
        Public Property Marks As Byte()
        ''' <summary>Painted colours: how strongly, and the a and b of the colour.</summary>
        Public Property PaintAmount As Byte()
        Public Property PaintA As SByte()
        Public Property PaintB As SByte()

        ' results
        Public Property Found As Byte()
        Public Property Mask As Byte()
        Public Property Repaired As Pic
        Public Property Base As Pic
        Public Property Faced As Pic
        Public Property Faces As List(Of Face)
        ''' <summary>Faces found before the repair, to be careful with them.</summary>
        Private Features As List(Of Face)
        Public Property Ab As Single()
        Private _tone(2)() As Byte
        Private _maskKey, _repairKey, _baseKey, _faceKey, _abKey, _toneKey, _findKey As String
        Private _stamp As Integer = 1          ' changes with the source
        Private _marksStamp As Integer = 0
        Private _run As Recipe                 ' the recipe of the last run

        Public Sub New(source As Pic, recipe As Recipe)
            Me.Source = source
            Me.Recipe = recipe.Copy()
            Mono = source.IsMono()
            Faded = Not Mono AndAlso source.IsFaded()
            ' a photo that already has good colours keeps them
            If Not Mono AndAlso Not Faded Then Me.Recipe.Colorize = False
        End Sub

        Public ReadOnly Property HasResult As Boolean
            Get
                Return Faced IsNot Nothing
            End Get
        End Property

        Public ReadOnly Property ResultScale As Integer
            Get
                Return If(_run Is Nothing OrElse Faced Is Nothing, 1, _run.Scale)
            End Get
        End Property

        Public Sub MarksChanged()
            _marksStamp += 1
        End Sub

        Private Function Keys(r As Recipe) As (Repair As String, Base As String, Face As String, Ab As String)
            Dim marked = Marks IsNot Nothing AndAlso Marks.Any(Function(v) v = 1)
            Dim a = _stamp & "|" & If(r.Repair OrElse marked, r.Repair & "," & If(r.Repair, r.Sensitivity.ToString("0.00"), "") & "," & _marksStamp, "none")
            Dim b = a & "|" & r.Scale & "," & r.Grain.ToString("0.00")
            Dim c = b & "|" & r.Faces & "," & (Mono OrElse r.Colorize)
            Return (a, b, c, c & "|" & r.ColorModel)
        End Function

        ''' <summary>Runs the steps that are not up to date.</summary>
        Public Sub Run(nets As Nets, report As Action(Of StepReport), ct As CancellationToken)
            Dim r = Recipe.Copy()
            Dim k = Keys(r)
            Dim say = Sub(text As String, f As Double) report?.Invoke(New StepReport With {.Text = text, .Fraction = f})
            Dim repaired_ = Repaired, base_ = Base, faced_ = Faced, faces_ = Faces
            If k.Repair <> _repairKey OrElse repaired_ Is Nothing Then
                say(Lang.T("Εντοπισμός φθορών", "Looking for damage"), 0)
                If r.Repair Then FindDamage(nets)
                ct.ThrowIfCancellationRequested()
                Dim t = Lang.T("Επιδιόρθωση φθορών", "Repairing damage")
                Dim bad = If(r.Repair, ScratchFinder.Severity(Found), 0)
                If bad > 0 AndAlso Features Is Nothing Then
                    ' a first quick repair, only to see where the faces are
                    say(t, 0)
                    Dim quick = ScratchFinder.Mask(Found, Marks, Source.W, Source.H, r.Sensitivity)
                    Features = FaceFinder.Find(nets, Inpainter.Fill(nets, Source, quick, 1, Nothing, ct), ct)
                    _maskKey = Nothing
                End If
                Dim m = CurrentMask(r)
                repaired_ = Source
                If m IsNot Nothing Then
                    say(t, 0.2)
                    repaired_ = Inpainter.Fill(nets, Source, m, bad, Sub(f) say(t, If(bad > 0, 0.2 + f * 0.4, f)), ct)
                    If bad > 0 Then
                        ' what still looks like a fold is repaired once more
                        Dim rest = ScratchFinder.Find(nets, repaired_)
                        Dim again = ScratchFinder.Mask(rest, If(Marks Is Nothing, Nothing, Marks.Select(Function(v) If(v = 2, v, CByte(0))).ToArray()), Source.W, Source.H, r.Sensitivity, bad, Features)
                        repaired_ = Inpainter.Fill(nets, repaired_, again, bad, Sub(f) say(t, 0.7 + f * 0.3), ct)
                    End If
                End If
                base_ = Nothing
            End If
            If k.Base <> _baseKey OrElse base_ Is Nothing Then
                base_ = repaired_
                If r.UsesUpscaler Then
                    Dim t = If(r.Scale > 1, Lang.T("Καθαρισμός και μεγέθυνση", "Cleaning and enlarging"), Lang.T("Καθαρισμός", "Cleaning"))
                    say(t, 0)
                    base_ = Upscaler.Run(nets, repaired_, r.Scale, r.Grain, Sub(f) say(t, f), ct)
                End If
                faced_ = Nothing
            End If
            If k.Face <> _faceKey OrElse faced_ Is Nothing Then
                faced_ = base_
                faces_ = Nothing
                If r.Faces Then
                    Dim t = Lang.T("Πρόσωπα", "Faces")
                    say(t, 0)
                    faces_ = FaceFinder.Find(nets, repaired_, ct)
                    Dim good = faces_.Where(Function(f) FaceRestorer.Usable(f)).ToList()
                    If good.Count > 0 Then faced_ = FaceRestorer.Run(nets, repaired_, base_, r.Scale, good, Mono OrElse r.Colorize, Sub(f) say(t, f), ct)
                End If
            End If
            Dim ab_ = Ab
            If r.Colorize AndAlso (k.Ab <> _abKey OrElse ab_ Is Nothing) Then
                say(Lang.T("Χρωματισμός", "Colouring"), 0.1)
                ct.ThrowIfCancellationRequested()
                ' the network judges a photo by its tones, so it always sees the corrected ones
                Dim small = faced_.Resize(Colorizer.Grid, Colorizer.Grid)
                Dim tones = Curves(faced_, 1)
                For i = 0 To small.D.Length - 1 : small.D(i) = tones(i Mod 3)(small.D(i)) : Next
                ab_ = Colorizer.Run(nets, r.ColorModel, small)
            End If
            ct.ThrowIfCancellationRequested()
            ' everything worked: show it
            SyncLock Me
                Repaired = repaired_ : Base = base_ : Faced = faced_ : Faces = faces_ : Ab = ab_
                _repairKey = k.Repair : _baseKey = k.Base : _faceKey = k.Face
                If r.Colorize Then _abKey = k.Ab
                _run = r
                _toneKey = Nothing
            End SyncLock
            say("", 1)
        End Sub

        Public Sub FindDamage(nets As Nets)
            If _findKey = _stamp.ToString() AndAlso Found IsNot Nothing Then Return
            Found = ScratchFinder.Find(nets, Source)
            _findKey = _stamp.ToString()
        End Sub

        ''' <summary>What would be repaired now, or Nothing.</summary>
        Public Function CurrentMask(r As Recipe) As Byte()
            Dim key = _findKey & "|" & r.Repair & "|" & r.Sensitivity.ToString("0.00") & "|" & _marksStamp & "|" & _stamp
            If key <> _maskKey Then
                Mask = If((r.Repair AndAlso Found IsNot Nothing) OrElse Marks IsNot Nothing, ScratchFinder.Mask(If(r.Repair, Found, Nothing), Marks, Source.W, Source.H, r.Sensitivity, If(r.Repair, ScratchFinder.Severity(Found), 0), Features), Nothing)
                _maskKey = key
            End If
            Return Mask
        End Function

        ''' <summary>Frees the results; they can be made again.</summary>
        Public Sub Drop()
            Repaired = Nothing : Base = Nothing : Faced = Nothing : Ab = Nothing : Mask = Nothing
            _maskKey = Nothing : _repairKey = Nothing : _baseKey = Nothing : _faceKey = Nothing : _abKey = Nothing
        End Sub

        Private Sub NewSource(p As Pic)
            Source = p
            _stamp += 1
            Found = Nothing
            Faces = Nothing
            Features = Nothing
            Drop()
        End Sub

        Public Sub Rotate(quarters As Integer)
            Dim w = Source.W, h = Source.H
            Marks = Planes.Rotate(Marks, w, h, quarters)
            PaintAmount = Planes.Rotate(PaintAmount, w, h, quarters) : PaintA = Planes.Rotate(PaintA, w, h, quarters) : PaintB = Planes.Rotate(PaintB, w, h, quarters)
            NewSource(Source.Rotate(quarters))
            MarksChanged()
        End Sub

        Public Sub Crop(x As Integer, y As Integer, cw As Integer, ch As Integer)
            Dim w = Source.W
            Marks = Planes.Crop(Marks, w, x, y, cw, ch)
            PaintAmount = Planes.Crop(PaintAmount, w, x, y, cw, ch) : PaintA = Planes.Crop(PaintA, w, x, y, cw, ch) : PaintB = Planes.Crop(PaintB, w, x, y, cw, ch)
            NewSource(Source.Crop(x, y, cw, ch))
            MarksChanged()
        End Sub

        ' ---------- tones ----------

        ''' <summary>Three curves (blue, green, red) that use the whole range from black to white again and remove a tint.</summary>
        Public Shared Function Curves(p As Pic, amount As Double) As Byte()()
            Dim lev = 0
            While Math.Max(p.W >> lev, p.H >> lev) > 1400 : lev += 1 : End While
            Dim s = p.Level(lev)
            Dim hist(2, 255) As Integer, grey(255) As Integer
            Dim n = 0, even = 0
            ' without the outermost 5 %: borders and frames are not part of the photo
            For y = s.H \ 20 To s.H - 1 - s.H \ 20
                For x = s.W \ 20 To s.W - 1 - s.W \ 20
                    Dim i = (y * s.W + x) * 3
                    For c = 0 To 2 : hist(c, s.D(i + c)) += 1 : Next
                    n += 1
                Next
            Next
            Dim lo(2) As Double, hi(2) As Double, mid = 0.0
            For c = 0 To 2
                lo(c) = Percentile(hist, c, n, 0.004) : hi(c) = Percentile(hist, c, n, 0.996)
                If hi(c) - lo(c) < 24 Then lo(c) = 0 : hi(c) = 255 : even += 1       ' an even surface, nothing to stretch
                mid += Math.Clamp((Percentile(hist, c, n, 0.5) - lo(c)) / (hi(c) - lo(c)), 0.02, 1) / 3
            Next
            Dim gamma = If(even < 3 AndAlso mid < 0.42, Math.Clamp(Math.Log(0.42) / Math.Log(mid), 0.6, 1), 1)
            Dim r = {New Byte(255) {}, New Byte(255) {}, New Byte(255) {}}
            For c = 0 To 2
                For v = 0 To 255
                    Dim t = Math.Pow(Math.Clamp((v - lo(c)) / (hi(c) - lo(c)), 0, 1), gamma) * 255
                    r(c)(v) = Pic.ToByte(CSng(v + (t - v) * amount))
                Next
            Next
            Return r
        End Function

        Private Shared Function Percentile(h As Integer(,), c As Integer, n As Integer, q As Double) As Integer
            Dim want = n * q, s = 0
            For v = 0 To 255
                s += h(c, v)
                If s >= want Then Return v
            Next
            Return 255
        End Function

        Private Sub PrepareTone()
            Dim key = _baseKey & "|" & Recipe.Tone & "|" & Recipe.ToneAmount.ToString("0.00")
            If key = _toneKey Then Return
            _tone = Curves(Base, If(Recipe.Tone, Recipe.ToneAmount, 0))
            _toneKey = key
        End Sub

        ' ---------- drawing ----------

        ''' <summary>
        ''' Fills dst (one Integer per pixel, 0xFFRRGGBB) with a part of the result. x0, y0 and the step are in pixels of the result
        ''' (or of the photo when there is no result yet). Columns left of split show the original.
        ''' </summary>
        Public Sub Render(dst As Integer(), w As Integer, h As Integer, x0 As Double, y0 As Double, stepSize As Double, split As Integer, Optional showMask As Boolean = False)
            Dim sc As Double, original As Boolean, r = Recipe.Copy()
            Dim src As Pic, whole = Source
            Dim bas As Pic = Nothing, fac As Pic = Nothing, ab_ As Single()
            Dim sfx As Double, sfy As Double, rfx = 1.0, rfy = 1.0
            Dim tones(2)() As Byte
            SyncLock Me          ' a run may be finishing on another thread
                sc = ResultScale
                original = Not HasResult
                src = whole.Level(LevelFor(stepSize / sc))
                sfx = src.W / CDbl(whole.W) : sfy = src.H / CDbl(whole.H)
                ab_ = Ab
                If Not original Then
                    PrepareTone()
                    tones = _tone
                    Dim lev = LevelFor(stepSize)
                    bas = Base.Level(lev) : fac = Faced.Level(lev)
                    rfx = bas.W / CDbl(Base.W) : rfy = bas.H / CDbl(Base.H)
                End If
            End SyncLock
            Dim face = If(r.Faces, CSng(r.FaceStrength), 0.0F)
            Dim sameFace = fac Is bas OrElse face <= 0
            Dim tb = tones(0), tg = tones(1), tr = tones(2)
            Dim colour = Not original AndAlso r.Colorize AndAlso ab_ IsNot Nothing
            Dim sat = CSng(r.Saturation), warm = CSng(r.Warmth * 14)
            Dim pAmt = PaintAmount, pA_ = PaintA, pB_ = PaintB
            Dim paint = Not original AndAlso pAmt IsNot Nothing
            Dim fullW = whole.W * sc, fullH = whole.H * sc
            Dim msk = If(showMask, CurrentMask(r), Nothing)
            Dim sw = whole.W, sh = whole.H
            Dim recolour = colour OrElse Math.Abs(sat - 1) > 0.004F OrElse Math.Abs(warm) > 0.01F
            Const Q As Integer = Colorizer.Grid
            Parallel.For(0, h,
                Sub(j)
                    Dim y = y0 + (j + 0.5) * stepSize - 0.5
                    Dim b = 0.0F, g = 0.0F, rr = 0.0F, b2 = 0.0F, g2 = 0.0F, r2 = 0.0F
                    Dim o = j * w
                    Dim abY = 0, tyA = 0.0F
                    If colour Then
                        Dim fy = Math.Clamp((y + 0.5) / fullH * Q - 0.5, 0, Q - 1.001)
                        abY = CInt(Fix(fy)) : tyA = CSng(fy - abY)
                    End If
                    For i = 0 To w - 1
                        Dim x = x0 + (i + 0.5) * stepSize - 0.5
                        If original OrElse i < split Then
                            src.Sample(((x + 0.5) / sc) * sfx - 0.5, ((y + 0.5) / sc) * sfy - 0.5, b, g, rr)
                        Else
                            bas.Sample((x + 0.5) * rfx - 0.5, (y + 0.5) * rfy - 0.5, b, g, rr)
                            If Not sameFace Then
                                fac.Sample((x + 0.5) * rfx - 0.5, (y + 0.5) * rfy - 0.5, b2, g2, r2)
                                b += (b2 - b) * face : g += (g2 - g) * face : rr += (r2 - rr) * face
                            End If
                            b = Look(tb, b) : g = Look(tg, g) : rr = Look(tr, rr)
                            Dim pw = 0
                            Dim pi = 0
                            If paint Then
                                pi = Math.Clamp(CInt(Math.Floor((y + 0.5) / sc)), 0, sh - 1) * sw + Math.Clamp(CInt(Math.Floor((x + 0.5) / sc)), 0, sw - 1)
                                pw = pAmt(pi)
                            End If
                            If recolour OrElse pw > 0 Then
                                Dim l = 0.0F, a = 0.0F, bb = 0.0F
                                If colour Then
                                    l = LabColor.LFromGrey(Pic.Luma(b, g, rr))
                                    Dim fx = Math.Clamp((x + 0.5) / fullW * Q - 0.5, 0, Q - 1.001)
                                    Dim abX = CInt(Fix(fx)), tx = CSng(fx - abX), k = abY * Q + abX
                                    Dim c00 = (1 - tx) * (1 - tyA), c10 = tx * (1 - tyA), c01 = (1 - tx) * tyA, c11 = tx * tyA
                                    a = ab_(k) * c00 + ab_(k + 1) * c10 + ab_(k + Q) * c01 + ab_(k + Q + 1) * c11
                                    k += Q * Q
                                    bb = ab_(k) * c00 + ab_(k + 1) * c10 + ab_(k + Q) * c01 + ab_(k + Q + 1) * c11
                                Else
                                    LabColor.FromRgb(Pic.ToByte(rr), Pic.ToByte(g), Pic.ToByte(b), l, a, bb)
                                End If
                                If recolour Then
                                    ' warmth also stays out of pure black and white
                                    Dim most = If(warm = 0, 0.0F, LabColor.MostChroma(l, 1))
                                    a = a * sat + warm * 0.35F * most : bb = bb * sat + warm * most
                                End If
                                If pw > 0 Then
                                    Dim t = pw / 255.0F
                                    Dim ua = CSng(pA_(pi)), ub = CSng(pB_(pi))
                                    Dim c = CSng(Math.Sqrt(ua * ua + ub * ub)), most = LabColor.MostChroma(l, 90)
                                    If c > most Then ua *= most / c : ub *= most / c
                                    a += (ua - a) * t : bb += (ub - bb) * t
                                End If
                                LabColor.ToRgb(l, a, bb, rr, g, b)
                            End If
                        End If
                        If msk IsNot Nothing Then
                            Dim mx = CInt(Math.Floor((x + 0.5) / sc)), my = CInt(Math.Floor((y + 0.5) / sc))
                            If mx >= 0 AndAlso my >= 0 AndAlso mx < sw AndAlso my < sh AndAlso msk(my * sw + mx) <> 0 Then
                                b = b * 0.35F + 70 * 0.65F : g = g * 0.35F + 50 * 0.65F : rr = rr * 0.35F + 255 * 0.65F
                            End If
                        End If
                        dst(o + i) = &HFF000000 Or (CInt(Pic.ToByte(rr)) << 16) Or (CInt(Pic.ToByte(g)) << 8) Or Pic.ToByte(b)
                    Next
                End Sub)
        End Sub

        Private Shared Function Look(t As Byte(), v As Single) As Single
            If v <= 0 Then Return t(0)
            If v >= 255 Then Return t(255)
            Dim i = CInt(Fix(v))
            Return t(i) + (CInt(t(i + 1)) - t(i)) * (v - i)
        End Function

        Private Shared Function LevelFor(stepSize As Double) As Integer
            Return If(stepSize < 1.5, 0, CInt(Math.Floor(Math.Log2(stepSize / 0.75))))
        End Function

        ''' <summary>The finished picture in full size.</summary>
        Public Function Result() As Pic
            Dim w = If(HasResult, Base.W, Source.W), h = If(HasResult, Base.H, Source.H)
            Dim res As New Pic(w, h)
            Const Rows As Integer = 256
            Dim buf(w * Rows - 1) As Integer
            For y = 0 To h - 1 Step Rows
                Dim n = Math.Min(Rows, h - y), top = y
                Render(buf, w, n, 0, y, 1, 0)
                Parallel.For(0, n, Sub(j)
                                       For x = 0 To w - 1
                                           Dim c = buf(j * w + x), o = ((top + j) * w + x) * 3
                                           res.D(o) = CByte(c And 255) : res.D(o + 1) = CByte((c >> 8) And 255) : res.D(o + 2) = CByte((c >> 16) And 255)
                                       Next
                                   End Sub)
            Next
            Return res
        End Function
    End Class

    ''' <summary>The painting tools: they write into the layers of a Work.</summary>
    Public Module Brush
        ''' <summary>One round dab. mode 1 = repair here, 2 = leave alone, 0 = remove the mark.</summary>
        Public Sub Mark(w As Work, cx As Double, cy As Double, radius As Double, mode As Byte)
            If w.Marks Is Nothing Then w.Marks = New Byte(w.Source.W * w.Source.H - 1) {}
            Dim box = Area(w.Source, cx, cy, radius)
            For y = box.Top To box.Bottom
                For x = box.Left To box.Right
                    If (x - cx) * (x - cx) + (y - cy) * (y - cy) <= radius * radius Then w.Marks(y * w.Source.W + x) = mode
                Next
            Next
        End Sub

        ''' <summary>Colours a dab. With tolerance &lt; 1 only what is about as bright as the middle of the dab takes the colour,
        ''' so the paint stays inside a coat or a wall. a and b Nothing (erase) brings back the automatic colour.</summary>
        Public Sub Paint(w As Work, cx As Double, cy As Double, radius As Double, a As SByte, b As SByte, erase_ As Boolean, tolerance As Double, startGrey As Double)
            Dim s = w.Source, n = s.W * s.H
            If w.PaintAmount Is Nothing Then
                If erase_ Then Return
                w.PaintAmount = New Byte(n - 1) {} : w.PaintA = New SByte(n - 1) {} : w.PaintB = New SByte(n - 1) {}
            End If
            Dim box = Area(s, cx, cy, radius)
            For y = box.Top To box.Bottom
                For x = box.Left To box.Right
                    Dim d = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / Math.Max(0.5, radius)
                    If d >= 1 Then Continue For
                    Dim v = If(d < 0.6, 1.0, (1 - d) / 0.4)
                    Dim i = y * s.W + x
                    If tolerance < 1 Then
                        Dim diff = Math.Abs(Pic.Luma(s.D(i * 3), s.D(i * 3 + 1), s.D(i * 3 + 2)) - startGrey) / 255
                        v *= Math.Clamp((tolerance - diff) / Math.Max(0.01, tolerance * 0.35), 0, 1)
                    End If
                    Dim k = CInt(v * 255)
                    If k = 0 Then Continue For
                    If erase_ Then
                        w.PaintAmount(i) = CByte(Math.Min(CInt(w.PaintAmount(i)), 255 - k))
                    Else
                        ' the new colour covers the old one
                        Dim old = CInt(w.PaintAmount(i)), t = If(old = 0, 1.0, k / 255.0)
                        w.PaintA(i) = CSByte(Math.Round(w.PaintA(i) + (CInt(a) - w.PaintA(i)) * t))
                        w.PaintB(i) = CSByte(Math.Round(w.PaintB(i) + (CInt(b) - w.PaintB(i)) * t))
                        w.PaintAmount(i) = CByte(Math.Max(old, k))
                    End If
                Next
            Next
        End Sub

        Private Function Area(s As Pic, cx As Double, cy As Double, r As Double) As (Left As Integer, Top As Integer, Right As Integer, Bottom As Integer)
            Return (Math.Max(0, CInt(Math.Floor(cx - r))), Math.Max(0, CInt(Math.Floor(cy - r))), Math.Min(s.W - 1, CInt(Math.Ceiling(cx + r))), Math.Min(s.H - 1, CInt(Math.Ceiling(cy + r))))
        End Function
    End Module

End Namespace
