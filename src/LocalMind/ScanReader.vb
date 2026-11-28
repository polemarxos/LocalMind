Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports Windows.Globalization
Imports Windows.Graphics.Imaging
Imports Windows.Media.Ocr
Imports Windows.Storage
Imports Windows.Storage.Streams

''' <summary>
''' 📄 Reads the text of scanned documents (PDFs made of page pictures) and photos of pages, with the text recognition
''' built into Windows 10/11: offline, nothing to download. Greek is read when the Greek language is installed in
''' Windows (Settings → Time &amp; language → Language).
''' </summary>
Public Module ScanReader

    Private Const MaxPages As Integer = 500

    ''' <summary>The recognizer: Greek when Windows has it (it reads Latin letters too), else the user's languages.</summary>
    Private Function Engine() As OcrEngine
        Dim langs = OcrEngine.AvailableRecognizerLanguages
        Dim greek = langs.FirstOrDefault(Function(l) l.LanguageTag.StartsWith("el", StringComparison.OrdinalIgnoreCase))
        Dim e = If(greek IsNot Nothing, OcrEngine.TryCreateFromLanguage(greek), Nothing)
        If e Is Nothing Then e = OcrEngine.TryCreateFromUserProfileLanguages()
        If e Is Nothing AndAlso langs.Count > 0 Then e = OcrEngine.TryCreateFromLanguage(langs(0))
        Return e
    End Function

    ''' <summary>Windows can read text from pictures on this PC.</summary>
    Public Function IsAvailable() As Boolean
        Try
            Return OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763) AndAlso Engine() IsNot Nothing
        Catch
            Return False
        End Try
    End Function

    Private Async Function ReadBitmapAsync(engine As OcrEngine, bmp As SoftwareBitmap) As Task(Of String)
        ' (the recognizer has a size limit: very large pages are scaled down first)
        If bmp.PixelWidth > OcrEngine.MaxImageDimension OrElse bmp.PixelHeight > OcrEngine.MaxImageDimension Then Return ""
        Dim r = Await engine.RecognizeAsync(bmp).AsTask()
        Return String.Join(vbLf, r.Lines.Select(Function(l) l.Text))
    End Function

    ''' <summary>The text of a scanned PDF, page by page ("page 3/12" through <paramref name="progress"/>).</summary>
    Public Async Function ReadPdfAsync(path As String, progress As Action(Of Integer, Integer), ct As CancellationToken) As Task(Of String)
        Dim engine = ScanReader.Engine()
        If engine Is Nothing Then Return ""
        Dim file = Await StorageFile.GetFileFromPathAsync(IO.Path.GetFullPath(path)).AsTask(ct)
        Dim pdf = Await Windows.Data.Pdf.PdfDocument.LoadFromFileAsync(file).AsTask(ct)
        Dim count = CInt(Math.Min(pdf.PageCount, MaxPages))
        Dim sb As New StringBuilder()
        For i = 0 To count - 1
            ct.ThrowIfCancellationRequested()
            progress?.Invoke(i + 1, count)
            Using page = pdf.GetPage(CUInt(i))
                Using stream As New InMemoryRandomAccessStream()
                    ' (about 200 dpi for an A4 page: sharp enough for small print, within the recognizer's limit)
                    Dim opts As New Windows.Data.Pdf.PdfPageRenderOptions() With {.DestinationWidth = CUInt(Math.Min(2400, OcrEngine.MaxImageDimension))}
                    Await page.RenderToStreamAsync(stream, opts).AsTask(ct)
                    Dim decoder = Await BitmapDecoder.CreateAsync(stream).AsTask(ct)
                    Using bmp = Await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied).AsTask(ct)
                        Dim text = Await ReadBitmapAsync(engine, bmp)
                        If Not String.IsNullOrWhiteSpace(text) Then
                            sb.AppendLine($"--- {Localizer.T("Page")} {i + 1} ---")
                            sb.AppendLine(text.Trim())
                            sb.AppendLine()
                        End If
                    End Using
                End Using
            End Using
        Next
        If pdf.PageCount > MaxPages Then sb.AppendLine($"[…{pdf.PageCount - MaxPages} more pages not read…]")
        Return sb.ToString().Trim()
    End Function

    ''' <summary>The text in a picture (a photo or screenshot of a page); "" when there is none.</summary>
    Public Async Function ReadImageAsync(path As String, ct As CancellationToken) As Task(Of String)
        Dim engine = ScanReader.Engine()
        If engine Is Nothing Then Return ""
        ' (WebP, HEIC… as PNG; very large photos scaled to the recognizer's limit, as a copy)
        Dim png = ImageTools.AsPng(path)
        Dim src = png
        Using img = Drawing.Image.FromFile(png)
            Dim scale = Math.Min(1.0, OcrEngine.MaxImageDimension / CDbl(Math.Max(img.Width, img.Height)))
            If scale < 1.0 Then
                src = IO.Path.Combine(IO.Path.GetTempPath(), "localmind-ocr-" & Guid.NewGuid().ToString("N").Substring(0, 8) & ".png")
                Using small As New Drawing.Bitmap(img, CInt(img.Width * scale), CInt(img.Height * scale))
                    small.Save(src, Drawing.Imaging.ImageFormat.Png)
                End Using
            End If
        End Using
        Try
            Dim file = Await StorageFile.GetFileFromPathAsync(IO.Path.GetFullPath(src)).AsTask(ct)
            Using stream = Await file.OpenAsync(FileAccessMode.Read).AsTask(ct)
                Dim decoder = Await BitmapDecoder.CreateAsync(stream).AsTask(ct)
                Using bmp = Await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied).AsTask(ct)
                    Return (Await ReadBitmapAsync(engine, bmp)).Trim()
                End Using
            End Using
        Finally
            If src <> png Then
                Try
                    IO.File.Delete(src)
                Catch
                End Try
            End If
        End Try
    End Function
End Module
