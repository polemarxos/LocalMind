Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Runtime.InteropServices

' Copied from PastTint (polemarxos/PastTint, UI/Photo.vb). Kept as it is there, inside its own namespace, so the two
' stay easy to compare; LocalMind-specific glue is in RestoreTools.vb.
Namespace PastTintCore

''' <summary>Reads and writes picture files.</summary>
Public Module PhotoFiles
    Public ReadOnly Extensions As String() = {".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".tif", ".tiff", ".bmp", ".gif"}
    ''' <summary>Larger scans are reduced to this many pixels.</summary>
    Public Const MostPixels As Long = 40000000

    Public Function Load(file As String) As Pic
        ' through memory, so that the file is not locked; with its colour profile applied
        Using ms As New MemoryStream(IO.File.ReadAllBytes(file)), img As New Bitmap(ms, True)
            Turn(img)
            Dim p = ToPic(img)
            Dim n = CLng(p.W) * p.H
            If n <= MostPixels Then Return p
            Dim k = Math.Sqrt(MostPixels / CDbl(n))
            Return p.Resize(CInt(p.W * k), CInt(p.H * k))
        End Using
    End Function

    ''' <summary>Turns the picture the way the camera or scanner says it should be seen.</summary>
    Private Sub Turn(img As Bitmap)
        If Not img.PropertyIdList.Contains(&H112) Then Return
        Dim o = img.GetPropertyItem(&H112).Value
        If o Is Nothing OrElse o.Length = 0 OrElse o(0) < 2 OrElse o(0) > 8 Then Return
        img.RotateFlip({RotateFlipType.RotateNoneFlipX, RotateFlipType.Rotate180FlipNone, RotateFlipType.RotateNoneFlipY, RotateFlipType.Rotate90FlipX,
                        RotateFlipType.Rotate90FlipNone, RotateFlipType.Rotate270FlipX, RotateFlipType.Rotate270FlipNone}(o(0) - 2))
    End Sub

    Public Function ToPic(img As Bitmap) As Pic
        Dim p As New Pic(img.Width, img.Height)
        Dim src = img
        If img.PixelFormat <> PixelFormat.Format24bppRgb Then
            ' transparent parts become white
            src = New Bitmap(img.Width, img.Height, PixelFormat.Format24bppRgb)
            Using g = Graphics.FromImage(src)
                g.Clear(Color.White)
                g.DrawImage(img, New Rectangle(0, 0, img.Width, img.Height), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel)
            End Using
        End If
        Dim d = src.LockBits(New Rectangle(0, 0, p.W, p.H), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb)
        Try
            For y = 0 To p.H - 1 : Marshal.Copy(IntPtr.Add(d.Scan0, y * d.Stride), p.D, y * p.W * 3, p.W * 3) : Next
        Finally
            src.UnlockBits(d)
            If src IsNot img Then src.Dispose()
        End Try
        Return p
    End Function

    Public Function ToBitmap(p As Pic) As Bitmap
        Dim b As New Bitmap(p.W, p.H, PixelFormat.Format24bppRgb)
        Dim d = b.LockBits(New Rectangle(0, 0, p.W, p.H), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb)
        For y = 0 To p.H - 1 : Marshal.Copy(p.D, y * p.W * 3, IntPtr.Add(d.Scan0, y * d.Stride), p.W * 3) : Next
        b.UnlockBits(d)
        Return b
    End Function

    Public Function MakeThumb(p As Pic, size As Integer) As Bitmap
        Dim k = size / CDbl(Math.Min(p.W, p.H))
        Using b = ToBitmap(p.Resize(Math.Max(1, CInt(p.W * k)), Math.Max(1, CInt(p.H * k))))
            Dim r As New Bitmap(size, size)
            Using g = Graphics.FromImage(r)
                g.DrawImage(b, New Rectangle((size - b.Width) \ 2, (size - b.Height) \ 3, b.Width, b.Height))
            End Using
            Return r
        End Using
    End Function

    ''' <summary>Writes the picture with the resolution and the camera data (date, place…) of the original.</summary>
    Public Sub Save(p As Pic, file As String, original As String, scale As Integer)
        Dim tmp = file & ".tmp"
        Using b = ToBitmap(p)
            Try
                If original IsNot Nothing AndAlso IO.File.Exists(original) Then
                    Using ms As New MemoryStream(IO.File.ReadAllBytes(original)), o As New Bitmap(ms)
                        If o.HorizontalResolution > 1 AndAlso o.HorizontalResolution < 10000 Then b.SetResolution(o.HorizontalResolution * scale, o.VerticalResolution * scale)
                        If Not file.EndsWith(".png", StringComparison.OrdinalIgnoreCase) Then CopyData(o, b)
                    End Using
                End If
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is ExternalException OrElse TypeOf ex Is IOException
                Log.Write("The data of the original could not be copied", ex)
            End Try
            Select Case Path.GetExtension(file).ToLowerInvariant()
                Case ".png" : b.Save(tmp, ImageFormat.Png)
                Case ".tif", ".tiff"
                    Using e As New EncoderParameters(1)
                        e.Param(0) = New EncoderParameter(Encoder.Compression, CLng(EncoderValue.CompressionLZW))
                        b.Save(tmp, Codec(ImageFormat.Tiff), e)
                    End Using
                Case Else
                    Using e As New EncoderParameters(1)
                        e.Param(0) = New EncoderParameter(Encoder.Quality, 95L)
                        b.Save(tmp, Codec(ImageFormat.Jpeg), e)
                    End Using
            End Select
        End Using
        IO.File.Move(tmp, file, True)
    End Sub

    Private Sub CopyData(o As Bitmap, b As Bitmap)
        For Each it In o.PropertyItems
            Select Case it.Id
                Case &H10E, &H10F, &H110, &H131, &H132, &H13B, &H8298, &H9003, &H9004, &H920A, &H829A, &H829D, &H8827
                    b.SetPropertyItem(it)
                Case 1 To 31        ' place
                    b.SetPropertyItem(it)
            End Select
        Next
    End Sub

    Private Function Codec(f As ImageFormat) As ImageCodecInfo
        Return ImageCodecInfo.GetImageEncoders().First(Function(c) c.FormatID = f.Guid)
    End Function

    Public Function FreeName(folder As String, name As String, ext As String) As String
        Dim p = Path.Combine(folder, name & "." & ext)
        Dim i = 2
        While IO.File.Exists(p)
            p = Path.Combine(folder, $"{name} ({i}).{ext}")
            i += 1
        End While
        Return p
    End Function
End Module

End Namespace
