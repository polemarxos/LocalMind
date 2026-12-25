Imports System
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Linq
Imports System.Runtime.InteropServices

''' <summary>Fast pixel work on pictures (Windows, System.Drawing): masks, blending, alpha.</summary>
Public Module ImageTools

    ''' <summary>Loads a picture without keeping the file locked. WebP, AVIF, HEIC, JPEG XL… (and the first frame of a
    ''' video) are converted to PNG first.</summary>
    Public Function Load(path As String) As Bitmap
        Dim src = AsPng(path)
        Using fs As New FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
            Using img = Image.FromStream(fs)
                Return New Bitmap(img)
            End Using
        End Using
    End Function

    ''' <summary>Every picture type LocalMind accepts (plus short videos, whose first frame is used).</summary>
    Public ReadOnly PictureExtensions As String() = {".png", ".jpg", ".jpeg", ".jfif", ".pjpeg", ".gif", ".bmp", ".dib", ".tif", ".tiff", ".ico",
                                                       ".webp", ".avif", ".heic", ".heif", ".jxl", ".tga", ".psd", ".jp2", ".svg"}
    Public ReadOnly MotionExtensions As String() = {".webm", ".mp4", ".mov", ".mkv", ".avi", ".m4v", ".apng"}

    Public Function IsPicture(path As String) As Boolean
        Return PictureExtensions.Contains(IO.Path.GetExtension(If(path, "")).ToLowerInvariant())
    End Function

    Public Function IsPictureOrClip(path As String) As Boolean
        Dim e = IO.Path.GetExtension(If(path, "")).ToLowerInvariant()
        Return PictureExtensions.Contains(e) OrElse MotionExtensions.Contains(e)
    End Function

    ''' <summary>File dialog filter for pictures (all types).</summary>
    Public Function DialogFilter(label As String, Optional withClips As Boolean = False) As String
        Dim exts = PictureExtensions.Concat(If(withClips, MotionExtensions, Array.Empty(Of String)())).Select(Function(x) "*" & x)
        Return label & "|" & String.Join(";", exts) & "|*.*|*.*"
    End Function

    ''' <summary>
    ''' The file itself when Windows can read it (PNG, JPEG, BMP, GIF, TIFF, ICO), otherwise a PNG copy made with
    ''' ffmpeg (kept in a cache folder, made again when the original changes). Video files give their first frame.
    ''' </summary>
    Public Function AsPng(path As String) As String
        If String.IsNullOrEmpty(path) OrElse Not File.Exists(path) Then Return path
        Dim ext = IO.Path.GetExtension(path).ToLowerInvariant()
        If {".png", ".jpg", ".jpeg", ".jfif", ".bmp", ".gif", ".tif", ".tiff", ".ico", ".dib"}.Contains(ext) Then
            ' (a wrong extension, e.g. a WebP saved as .jpg, is checked below)
            Try
                Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                    Using img = Image.FromStream(fs, False, False)
                    End Using
                End Using
                Return path
            Catch
            End Try
        End If
        Dim dir = IO.Path.Combine(IO.Path.GetTempPath(), "LocalMind-pictures")
        Directory.CreateDirectory(dir)
        Dim key = (path.ToLowerInvariant() & "|" & File.GetLastWriteTimeUtc(path).Ticks.ToString()).GetHashCode().ToString("x8")
        Dim outPng = IO.Path.Combine(dir, IO.Path.GetFileNameWithoutExtension(path) & "-" & key & ".png")
        If File.Exists(outPng) Then Return outPng
        Dim work = Threading.Tasks.Task.Run(Async Function()
                                                Await VideoTools.FfmpegAsync($"-hide_banner -loglevel error -y -i ""{path}"" -frames:v 1 ""{outPng}""", Threading.CancellationToken.None)
                                            End Function)
        work.GetAwaiter().GetResult()
        If Not File.Exists(outPng) Then Throw New IOException("Could not read the picture " & IO.Path.GetFileName(path))
        Return outPng
    End Function

    ''' <summary>
    ''' A copy of the picture standing the right way up, as a file the engines read (PNG / JPEG). Phone photos are
    ''' often stored sideways with a note (EXIF orientation) to turn them, which the engines don't read. The picture
    ''' itself (or its PNG) when nothing needs turning.
    ''' </summary>
    Public Function UprightCopy(path As String, folder As String) As String
        Dim src = AsPng(path)
        Dim o = 1
        Try
            Using fs As New FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                Using img = Image.FromStream(fs, False, False)
                    If img.PropertyIdList.Contains(&H112) Then o = BitConverter.ToUInt16(img.GetPropertyItem(&H112).Value, 0)
                End Using
            End Using
        Catch
        End Try
        If o <= 1 OrElse o > 8 Then Return src
        Dim turn = {RotateFlipType.RotateNoneFlipNone, RotateFlipType.RotateNoneFlipNone, RotateFlipType.RotateNoneFlipX,
                    RotateFlipType.Rotate180FlipNone, RotateFlipType.Rotate180FlipX, RotateFlipType.Rotate90FlipX,
                    RotateFlipType.Rotate90FlipNone, RotateFlipType.Rotate270FlipX, RotateFlipType.Rotate270FlipNone}(o)
        Directory.CreateDirectory(folder)
        Dim out = IO.Path.Combine(folder, IO.Path.GetFileNameWithoutExtension(path) & "-" & Guid.NewGuid().ToString("N").Substring(0, 6) & ".png")
        Using bmp = Load(src)
            bmp.RotateFlip(turn)
            bmp.Save(out, ImageFormat.Png)
        End Using
        Return out
    End Function

    ' ───────── 🔍 zoom ─────────

    ''' <summary>The part of a picture (in its pixels) saved as a PNG.</summary>
    Public Sub CropTo(picture As String, area As Rectangle, output As String)
        Using img = Load(picture)
            Dim r = Rectangle.Intersect(area, New Rectangle(0, 0, img.Width, img.Height))
            Using part As New Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb)
                Using g = Graphics.FromImage(part)
                    g.DrawImage(img, New Rectangle(0, 0, r.Width, r.Height), r, GraphicsUnit.Pixel)
                End Using
                part.Save(output, ImageFormat.Png)
            End Using
        End Using
    End Sub

    ''' <summary>A picture resized to exactly w × h (high quality), saved as a PNG.</summary>
    Public Sub SaveResized(picture As String, w As Integer, h As Integer, output As String)
        Using img = Load(picture)
            Using r = Resized(img, w, h)
                r.Save(output, ImageFormat.Png)
            End Using
        End Using
    End Sub

    ''' <summary>Width and height of a picture (0, 0 when it can't be read).</summary>
    Public Function SizeOf(picture As String) As Size
        Try
            Using fs As New FileStream(picture, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                Using img = Image.FromStream(fs, False, False)
                    Return img.Size
                End Using
            End Using
        Catch
            Return Size.Empty
        End Try
    End Function

    ''' <summary>
    ''' A copy of the picture (at most <paramref name="maxSide"/> on its longest side) with each area marked: a bright
    ''' frame, and a number when there are several.
    ''' </summary>
    Public Sub DrawAreas(picture As String, areas As List(Of Rectangle), output As String, Optional maxSide As Integer = 1600)
        Using img = Load(picture)
            Dim k = Math.Min(1.0, maxSide / CDbl(Math.Max(img.Width, img.Height)))
            Dim w = Math.Max(1, CInt(Math.Round(img.Width * k))), h = Math.Max(1, CInt(Math.Round(img.Height * k)))
            Using bmp = Resized(img, w, h)
                Using g = Graphics.FromImage(bmp)
                    g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias
                    Dim thick = Math.Max(3.0F, CSng(Math.Max(w, h) / 300.0))
                    For i = 0 To areas.Count - 1
                        Dim a = areas(i)
                        Dim r As New RectangleF(CSng(a.X * k), CSng(a.Y * k), CSng(a.Width * k), CSng(a.Height * k))
                        ' (a dark outline under the bright frame: seen on light and dark photos)
                        Using dark As New Pen(Color.FromArgb(170, 0, 0, 0), thick + 4)
                            g.DrawRectangle(dark, r.X, r.Y, r.Width, r.Height)
                        End Using
                        Using p As New Pen(Color.FromArgb(255, 250, 204, 21), thick)
                            g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height)
                        End Using
                        If areas.Count > 1 Then
                            Dim fs = Math.Max(12.0F, thick * 5)
                            Using f As New Font("Segoe UI", fs, FontStyle.Bold, GraphicsUnit.Pixel)
                                Dim label = (i + 1).ToString()
                                Dim sz = g.MeasureString(label, f)
                                Dim tag As New RectangleF(r.X, Math.Max(0, r.Y - sz.Height - 2), sz.Width + 8, sz.Height + 2)
                                Using bg As New SolidBrush(Color.FromArgb(255, 250, 204, 21))
                                    g.FillRectangle(bg, tag)
                                End Using
                                g.DrawString(label, f, Brushes.Black, tag.X + 4, tag.Y + 1)
                            End Using
                        End If
                    Next
                End Using
                bmp.Save(output, ImageFormat.Png)
            End Using
        End Using
    End Sub

    ''' <summary>
    ''' Puts repaired squares (e.g. faces from CodeFormer) back into a picture, each blended in with a soft oval edge so no
    ''' seam shows. Each patch is resized to its area.
    ''' </summary>
    Public Sub BlendPatches(picture As String, patches As List(Of (File As String, Area As Rectangle)), output As String)
        Using img = Load(picture)
            Dim w = img.Width, h = img.Height
            Dim px = Pixels(img)
            For Each p In patches
                Dim a = Rectangle.Intersect(p.Area, New Rectangle(0, 0, w, h))
                If a.Width < 2 OrElse a.Height < 2 Then Continue For
                Using src = Load(p.File)
                    Using fit = Resized(src, p.Area.Width, p.Area.Height)
                        Dim pp = Pixels(fit)
                        Dim cx = p.Area.Width / 2.0, cy = p.Area.Height / 2.0
                        For y = a.Top To a.Bottom - 1
                            For x = a.Left To a.Right - 1
                                Dim lx = x - p.Area.Left, ly = y - p.Area.Top
                                ' (1 inside the inner oval, fading to 0 at the square's edge)
                                Dim dx = (lx + 0.5 - cx) / cx, dy = (ly + 0.5 - cy) / cy
                                Dim d = Math.Sqrt(dx * dx + dy * dy)
                                Dim wgt = If(d <= 0.7, 1.0, If(d >= 1.0, 0.0, 0.5 + 0.5 * Math.Cos(Math.PI * (d - 0.7) / 0.3)))
                                If wgt <= 0 Then Continue For
                                Dim i = y * w + x
                                Dim o = px(i), n = pp(ly * p.Area.Width + lx)
                                Dim mix = Function(sh As Integer) CInt(Math.Round(((o >> sh) And &HFF) * (1 - wgt) + ((n >> sh) And &HFF) * wgt))
                                px(i) = (o And &HFF000000) Or (mix(16) << 16) Or (mix(8) << 8) Or mix(0)
                            Next
                        Next
                    End Using
                End Using
            Next
            Using res = FromPixels(px, w, h)
                res.Save(output, ImageFormat.Png)
            End Using
        End Using
    End Sub

    ''' <summary>A picture from model output in CHW order, values -1…1 (CodeFormer), saved as a PNG.</summary>
    Public Sub SaveFromTensor(values As Single(), w As Integer, h As Integer, output As String)
        Dim px(w * h - 1) As Integer
        Dim c = Function(v As Single) CInt(Math.Clamp(Math.Round((v + 1.0F) * 127.5F), 0, 255))
        For i = 0 To px.Length - 1
            px(i) = &HFF000000 Or (c(values(i)) << 16) Or (c(values(w * h + i)) << 8) Or c(values(2 * w * h + i))
        Next
        Using bmp = FromPixels(px, w, h)
            bmp.Save(output, ImageFormat.Png)
        End Using
    End Sub

    ''' <summary>ARGB pixels of a 32-bit copy of the bitmap.</summary>
    Public Function Pixels(bmp As Bitmap) As Integer()
        Using b32 = If(bmp.PixelFormat = PixelFormat.Format32bppArgb, Nothing, New Bitmap(bmp.Width, bmp.Height, PixelFormat.Format32bppArgb))
            Dim src = bmp
            If b32 IsNot Nothing Then
                Using g = Graphics.FromImage(b32)
                    g.DrawImage(bmp, 0, 0, bmp.Width, bmp.Height)
                End Using
                src = b32
            End If
            Dim data = src.LockBits(New Rectangle(0, 0, src.Width, src.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
            Dim px(src.Width * src.Height - 1) As Integer
            Marshal.Copy(data.Scan0, px, 0, px.Length)
            src.UnlockBits(data)
            Return px
        End Using
    End Function

    Public Function FromPixels(px As Integer(), w As Integer, h As Integer) As Bitmap
        Dim bmp As New Bitmap(w, h, PixelFormat.Format32bppArgb)
        Dim data = bmp.LockBits(New Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb)
        Marshal.Copy(px, 0, data.Scan0, px.Length)
        bmp.UnlockBits(data)
        Return bmp
    End Function

    ''' <summary>Box blur (3 passes ≈ Gaussian) of a 0–255 channel.</summary>
    Public Function Blur(ch As Byte(), w As Integer, h As Integer, radius As Integer) As Byte()
        If radius < 1 Then Return ch
        Dim a = ch.Select(Function(b) CSng(b)).ToArray()
        Dim tmp(a.Length - 1) As Single
        For pass = 1 To 3
            ' horizontal
            For y = 0 To h - 1
                Dim row = y * w
                Dim sum As Single = 0
                For x = -radius To radius
                    sum += a(row + Math.Clamp(x, 0, w - 1))
                Next
                For x = 0 To w - 1
                    tmp(row + x) = sum / (2 * radius + 1)
                    sum += a(row + Math.Min(w - 1, x + radius + 1)) - a(row + Math.Max(0, x - radius))
                Next
            Next
            ' vertical
            For x = 0 To w - 1
                Dim sum As Single = 0
                For y = -radius To radius
                    sum += tmp(Math.Clamp(y, 0, h - 1) * w + x)
                Next
                For y = 0 To h - 1
                    a(y * w + x) = sum / (2 * radius + 1)
                    sum += tmp(Math.Min(h - 1, y + radius + 1) * w + x) - tmp(Math.Max(0, y - radius) * w + x)
                Next
            Next
        Next
        Return a.Select(Function(v) CByte(Math.Clamp(CInt(v), 0, 255))).ToArray()
    End Function

    Private Function Resized(bmp As Bitmap, w As Integer, h As Integer) As Bitmap
        If bmp.Width = w AndAlso bmp.Height = h Then Return New Bitmap(bmp)
        Dim r As New Bitmap(w, h, PixelFormat.Format32bppArgb)
        Using g = Graphics.FromImage(r)
            g.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic
            g.PixelOffsetMode = Drawing2D.PixelOffsetMode.HighQuality
            g.DrawImage(bmp, 0, 0, w, h)
        End Using
        Return r
    End Function

    ''' <summary>
    ''' Puts the newly drawn area back into the original picture through a softened mask, so everything outside
    ''' the painted area stays pixel-perfect and the edges blend smoothly. Overwrites <paramref name="result"/>.
    ''' </summary>
    Public Sub CompositeInpaint(original As String, result As String, mask As String)
        Using orig = Load(original), gen0 = Load(result), m0 = Load(mask)
            Dim w = orig.Width, h = orig.Height
            Using gen = Resized(gen0, w, h), m = Resized(m0, w, h)
                Dim po = Pixels(orig), pg = Pixels(gen), pm = Pixels(m)
                Dim ch(pm.Length - 1) As Byte
                For i = 0 To pm.Length - 1
                    ch(i) = CByte((pm(i) >> 16) And &HFF)
                Next
                ' Grow the painted area a little, then feather it.
                Dim radius = Math.Max(2, Math.Max(w, h) \ 160)
                Dim grown = Blur(ch, w, h, radius)
                For i = 0 To grown.Length - 1
                    grown(i) = If(grown(i) > 8, CByte(255), CByte(0))
                Next
                Dim soft = Blur(grown, w, h, radius)
                Dim outPx(po.Length - 1) As Integer
                For i = 0 To po.Length - 1
                    Dim k = soft(i) / 255.0F
                    Dim a = po(i), b = pg(i)
                    Dim r = CInt(((a >> 16) And &HFF) * (1 - k) + ((b >> 16) And &HFF) * k)
                    Dim gg = CInt(((a >> 8) And &HFF) * (1 - k) + ((b >> 8) And &HFF) * k)
                    Dim bb = CInt((a And &HFF) * (1 - k) + (b And &HFF) * k)
                    outPx(i) = (&HFF << 24) Or (r << 16) Or (gg << 8) Or bb
                Next
                Using res = FromPixels(outPx, w, h)
                    res.Save(result, ImageFormat.Png)
                End Using
            End Using
        End Using
    End Sub

    ''' <summary>Applies a 0–255 alpha map (any size, resized) to a picture and saves it as a transparent PNG.</summary>
    Public Sub ApplyAlpha(picture As String, alpha As Byte(), aw As Integer, ah As Integer, output As String)
        Using img = Load(picture)
            Dim w = img.Width, h = img.Height
            Dim px = Pixels(img)
            ' Smoothly scale the small alpha map up to the picture size.
            Dim grey(alpha.Length - 1) As Integer
            For i = 0 To alpha.Length - 1
                Dim v = CInt(alpha(i))
                grey(i) = (&HFF << 24) Or (v << 16) Or (v << 8) Or v
            Next
            Dim big As Integer()
            Using small = FromPixels(grey, aw, ah)
                Using scaled = Resized(small, w, h)
                    big = Pixels(scaled)
                End Using
            End Using
            For i = 0 To px.Length - 1
                Dim al = (big(i) >> 16) And &HFF
                px(i) = (al << 24) Or (px(i) And &HFFFFFF)
            Next
            Using res = FromPixels(px, w, h)
                res.Save(output, ImageFormat.Png)
            End Using
        End Using
    End Sub

    ''' <summary>RGB of a picture resized to w × h, as floats 0–1 in CHW order (for ONNX models), normalized.</summary>
    Public Function ToTensor(picture As String, w As Integer, h As Integer, mean As Single(), std As Single()) As (Data As Single(), OrigW As Integer, OrigH As Integer)
        Using img = Load(picture)
            Using r = Resized(img, w, h)
                Dim px = Pixels(r)
                Dim t(3 * w * h - 1) As Single
                For i = 0 To px.Length - 1
                    t(i) = ((((px(i) >> 16) And &HFF) / 255.0F) - mean(0)) / std(0)
                    t(w * h + i) = ((((px(i) >> 8) And &HFF) / 255.0F) - mean(1)) / std(1)
                    t(2 * w * h + i) = (((px(i) And &HFF) / 255.0F) - mean(2)) / std(2)
                Next
                Return (t, img.Width, img.Height)
            End Using
        End Using
    End Function

    ''' <summary>Saves a single-channel float map (normalized to 0–255) as a grey PNG of the given size.</summary>
    Public Sub SaveGrey(values As Single(), w As Integer, h As Integer, outW As Integer, outH As Integer, output As String, Optional invert As Boolean = False)
        Dim mn = values.Min(), mx = values.Max()
        Dim scale = If(mx > mn, 255.0F / (mx - mn), 0)
        Dim px(values.Length - 1) As Integer
        For i = 0 To values.Length - 1
            Dim v = CInt((values(i) - mn) * scale)
            If invert Then v = 255 - v
            px(i) = (&HFF << 24) Or (v << 16) Or (v << 8) Or v
        Next
        Using small = FromPixels(px, w, h)
            Using big = Resized(small, outW, outH)
                big.Save(output, ImageFormat.Png)
            End Using
        End Using
    End Sub

    ''' <summary>Edge map (Sobel, thresholded) for "keep the outlines" control.</summary>
    Public Sub SaveEdges(picture As String, output As String)
        Using img = Load(picture)
            Dim w = img.Width, h = img.Height
            Dim px = Pixels(img)
            Dim g(px.Length - 1) As Single
            For i = 0 To px.Length - 1
                g(i) = 0.299F * ((px(i) >> 16) And &HFF) + 0.587F * ((px(i) >> 8) And &HFF) + 0.114F * (px(i) And &HFF)
            Next
            Dim outPx(px.Length - 1) As Integer
            For y = 1 To h - 2
                For x = 1 To w - 2
                    Dim i = y * w + x
                    Dim gx = -g(i - w - 1) - 2 * g(i - 1) - g(i + w - 1) + g(i - w + 1) + 2 * g(i + 1) + g(i + w + 1)
                    Dim gy = -g(i - w - 1) - 2 * g(i - w) - g(i - w + 1) + g(i + w - 1) + 2 * g(i + w) + g(i + w + 1)
                    Dim v = If(Math.Sqrt(gx * gx + gy * gy) > 110, 255, 0)
                    outPx(i) = (&HFF << 24) Or (v << 16) Or (v << 8) Or v
                Next
            Next
            For i = 0 To outPx.Length - 1
                If outPx(i) = 0 Then outPx(i) = &HFF << 24
            Next
            Using res = FromPixels(outPx, w, h)
                res.Save(output, ImageFormat.Png)
            End Using
        End Using
    End Sub
End Module
