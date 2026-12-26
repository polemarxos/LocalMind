Imports System.IO
Imports System.Threading
Imports Microsoft.ML.OnnxRuntime
Imports Microsoft.ML.OnnxRuntime.Tensors

''' <summary>
''' 🎤 The singing voice taken out of a song (Kim Vocal 2, an MDX-Net model, 67 MB, run on the CPU), so that a video model
''' can move the lips with the voice and not with the drums. The song is cut into overlapping pieces, each piece goes
''' through the network as a spectrum, and the pieces are cross-faded together again.
''' </summary>
Public NotInheritable Class VocalSplitter
    Public Shared ReadOnly Model As New MediaFile With {.Repo = "seanghay/uvr_models", .Path = "Kim_Vocal_2.onnx", .Size = 66759214}
    Private Const ModelUrl As String = "https://huggingface.co/seanghay/uvr_models/resolve/6f4fc0cfb0717c9033ffed12471a53008f145b20/Kim_Vocal_2.onnx"

    Public Const Rate As Integer = 44100
    Public Const Chunk As Integer = 261120       ' samples per run (255 × 1024)
    Public Const Hop As Integer = 245760         ' distance between runs
    Public Const Fade As Integer = 15360         ' cross-fade between runs
    Public Const LeadIn As Integer = 15360       ' the first run starts this far before the song

    Private Const VHop As Integer = 1024
    Private Const VFrames As Integer = 256
    Private Const VBins As Integer = 3072
    Private Const VLevel As Single = 1.009F      ' the network answers slightly too quietly

    ''' <summary>Writes the song's voice to <paramref name="outputWav"/> (44.1 kHz stereo, 16 bit). Downloads the model the first time.</summary>
    Public Shared Async Function SplitAsync(song As String, outputWav As String, progress As Action(Of String), ct As CancellationToken) As Task
        Dim modelFile = MediaStudio.LocalPath(Model)
        If Not MediaStudio.IsPresent(Model) Then
            Await Downloader.DownloadFileAsync(ModelUrl, modelFile, Nothing,
                Sub(done, size, speed) progress?.Invoke($"{Localizer.T("Voice model")} {Downloader.FormatBytes(done)} / {Downloader.FormatBytes(Model.Size)}"), ct, Model.Size)
        End If
        Dim raw = Path.ChangeExtension(outputWav, ".f32")
        Try
            Await VideoTools.FfmpegAsync($"-hide_banner -loglevel error -y -i ""{song}"" -vn -ac 2 -ar {Rate} -f f32le ""{raw}""", ct)
            Await Task.Run(Sub()
                               Dim pcm = ReadStereo(raw)
                               Using opts As New SessionOptions()
                                   opts.EnableCpuMemArena = False
                                   opts.IntraOpNumThreads = Math.Max(1, Environment.ProcessorCount - 1)
                                   opts.LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR
                                   Using session As New InferenceSession(modelFile, opts)
                                       Dim net As New Network(session)
                                       Dim res = Split(pcm.Left, pcm.Right, Function(l, r) net.Run(l, r, ct),
                                                       Sub(done, count) progress?.Invoke(String.Format(Localizer.T("Taking the voice out of the song… {0}%"), done * 100 \ Math.Max(1, count))), ct)
                                       WriteWav(outputWav, res.Left, res.Right, Rate)
                                   End Using
                               End Using
                           End Sub, ct)
        Finally
            Try : File.Delete(raw) : Catch : End Try
        End Try
    End Function

    ''' <summary>
    ''' The pieces of the song through <paramref name="runChunk"/> (left, right of <see cref="Chunk"/> samples in; the same
    ''' out) and cross-faded together. Silent pieces are skipped.
    ''' </summary>
    Public Shared Function Split(left As Single(), right As Single(), runChunk As Func(Of Single(), Single(), Single()()),
                          progress As Action(Of Integer, Integer), ct As CancellationToken) As (Left As Single(), Right As Single())
        Dim total = left.Length
        Dim outL(total - 1) As Single, outR(total - 1) As Single, weight(total - 1) As Single
        Dim win = Window(Chunk, Fade)
        Dim count = CInt(Math.Max(1, (CLng(total) + LeadIn + Hop - 1) \ Hop))
        Dim l(Chunk - 1) As Single, r(Chunk - 1) As Single
        progress?.Invoke(0, count)
        For c = 0 To count - 1
            ct.ThrowIfCancellationRequested()
            Dim start = -LeadIn + c * Hop
            Dim silent = True
            For i = 0 To Chunk - 1
                Dim p = start + i
                If p >= 0 AndAlso p < total Then
                    l(i) = left(p) : r(i) = right(p)
                    If silent AndAlso (Math.Abs(l(i)) > 0.00001F OrElse Math.Abs(r(i)) > 0.00001F) Then silent = False
                Else
                    l(i) = 0 : r(i) = 0
                End If
            Next
            Dim o = If(silent, Nothing, runChunk(l, r))
            For i = 0 To Chunk - 1
                Dim p = start + i
                If p < 0 OrElse p >= total Then Continue For
                weight(p) += win(i)
                If o IsNot Nothing Then
                    outL(p) += o(0)(i) * win(i)
                    outR(p) += o(1)(i) * win(i)
                End If
            Next
            progress?.Invoke(c + 1, count)
        Next
        For p = 0 To total - 1
            If weight(p) > 0.00001F Then
                outL(p) /= weight(p)
                outR(p) /= weight(p)
            End If
        Next
        Return (outL, outR)
    End Function

    ''' <summary>Cross-fade weights of one piece.</summary>
    Public Shared Function Window(size As Integer, fadeLen As Integer) As Single()
        Dim w(size - 1) As Single
        For i = 0 To size - 1
            Dim d = Math.Min(i, size - 1 - i) + 1
            w(i) = If(d >= fadeLen, 1.0F, CSng(d / fadeLen))
        Next
        Return w
    End Function

    ''' <summary>The network: two channels of sound in, as a spectrum (4 × 3072 × 256), the voice's spectrum out.</summary>
    Private NotInheritable Class Network
        Private ReadOnly _session As InferenceSession
        Private ReadOnly _fft As New OddFft(15, 512)
        Private ReadOnly _hann As Single()

        Public Sub New(session As InferenceSession)
            _session = session
            _hann = Hann(_fft.Size)
        End Sub

        Public Function Run(left As Single(), right As Single(), ct As CancellationToken) As Single()()
            Dim x = ToSpectrum(left, right, _fft, _hann)
            Dim y() As Single
            Using ro As New RunOptions()
                Using ct.Register(Sub() ro.Terminate = True)
                    Dim name = _session.InputMetadata.Keys.First()
                    Using o = _session.Run({NamedOnnxValue.CreateFromTensor(name, New DenseTensor(Of Single)(x, {1, 4, VBins, VFrames}))}, _session.OutputNames, ro)
                        y = DirectCast(o.First().Value, DenseTensor(Of Single)).Buffer.ToArray()
                    End Using
                End Using
            End Using
            Return FromSpectrum(y, left.Length, _fft, _hann)
        End Function
    End Class

    ''' <summary>The network's input: per frame, the two channels as one complex transform, split back into both spectra.</summary>
    Public Shared Function ToSpectrum(left As Single(), right As Single(), fft As OddFft, hann As Single()) As Single()
        Dim size = fft.Size, len = left.Length
        Dim plane = VBins * VFrames
        Dim x(4 * plane - 1) As Single
        Parallel.For(0, VFrames, Sub(f)
                                     Dim re(size - 1) As Single, im(size - 1) As Single
                                     Dim start = f * VHop - size \ 2
                                     For i = 0 To size - 1
                                         Dim p = start + i
                                         If p < 0 Then p = -p
                                         If p >= len Then p = 2 * len - 2 - p
                                         re(i) = left(p) * hann(i)
                                         im(i) = right(p) * hann(i)
                                     Next
                                     fft.Forward(re, im)
                                     ' (the network was trained without the three lowest frequencies)
                                     For b = 3 To VBins - 1
                                         Dim m = size - b, k = b * VFrames + f
                                         x(k) = (re(b) + re(m)) * 0.5F
                                         x(plane + k) = (im(b) - im(m)) * 0.5F
                                         x(2 * plane + k) = (im(b) + im(m)) * 0.5F
                                         x(3 * plane + k) = (re(m) - re(b)) * 0.5F
                                     Next
                                 End Sub)
        Return x
    End Function

    ''' <summary>The network's answer back to sound (overlap-added frames).</summary>
    Public Shared Function FromSpectrum(y As Single(), len As Integer, fft As OddFft, hann As Single()) As Single()()
        Dim size = fft.Size, plane = VBins * VFrames
        Dim ol(len + size - 1) As Single, orr(len + size - 1) As Single, sum(len + size - 1) As Single
        Const lanes As Integer = 8           ' frames 8 apart (8192 samples) do not overlap
        For lane = 0 To lanes - 1
            Dim first = lane
            Parallel.For(0, VFrames \ lanes, Sub(q)
                                                 Dim f = first + q * lanes
                                                 Dim re(size - 1) As Single, im(size - 1) As Single
                                                 re(0) = y(f) : im(0) = y(2 * plane + f)
                                                 For b = 1 To VBins - 1
                                                     Dim k = b * VFrames + f
                                                     Dim lr = y(k), li = y(plane + k), rr = y(2 * plane + k), ri = y(3 * plane + k)
                                                     re(b) = lr - ri
                                                     im(b) = li + rr
                                                     re(size - b) = lr + ri
                                                     im(size - b) = rr - li
                                                 Next
                                                 fft.Inverse(re, im)
                                                 Dim start = f * VHop
                                                 For i = 0 To size - 1
                                                     ol(start + i) += re(i) * hann(i)
                                                     orr(start + i) += im(i) * hann(i)
                                                     sum(start + i) += hann(i) * hann(i)
                                                 Next
                                             End Sub)
        Next
        Dim a(len - 1) As Single, c(len - 1) As Single
        For i = 0 To len - 1
            Dim w = sum(i + size \ 2)
            If w > 0.00001F Then
                a(i) = ol(i + size \ 2) / w * VLevel
                c(i) = orr(i + size \ 2) / w * VLevel
            End If
        Next
        Return {a, c}
    End Function

    Public Shared Function Hann(n As Integer) As Single()
        Dim w(n - 1) As Single
        For i = 0 To n - 1
            w(i) = CSng(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n))
        Next
        Return w
    End Function

    Private Shared Function ReadStereo(raw As String) As (Left As Single(), Right As Single())
        Dim bytes = File.ReadAllBytes(raw)
        Dim frames = bytes.Length \ 8
        Dim l(frames - 1) As Single, r(frames - 1) As Single
        For i = 0 To frames - 1
            l(i) = BitConverter.ToSingle(bytes, i * 8)
            r(i) = BitConverter.ToSingle(bytes, i * 8 + 4)
        Next
        Return (l, r)
    End Function

    ''' <summary>A 16-bit stereo WAV file.</summary>
    Public Shared Sub WriteWav(path As String, left As Single(), right As Single(), sampleRate As Integer)
        Using fs As New FileStream(path, FileMode.Create, FileAccess.Write), bw As New BinaryWriter(fs)
            Dim dataLen = left.Length * 4
            bw.Write("RIFF".ToCharArray())
            bw.Write(36 + dataLen)
            bw.Write("WAVEfmt ".ToCharArray())
            bw.Write(16) : bw.Write(CShort(1)) : bw.Write(CShort(2)) : bw.Write(sampleRate) : bw.Write(sampleRate * 4) : bw.Write(CShort(4)) : bw.Write(CShort(16))
            bw.Write("data".ToCharArray())
            bw.Write(dataLen)
            For i = 0 To left.Length - 1
                bw.Write(CShort(Math.Clamp(Math.Round(left(i) * 32767.0), -32768, 32767)))
                bw.Write(CShort(Math.Clamp(Math.Round(right(i) * 32767.0), -32768, 32767)))
            Next
        End Using
    End Sub
End Class

''' <summary>Complex transform of (odd × power of two) points, e.g. 15 × 512 = 7680, the size the voice model needs.</summary>
Public NotInheritable Class OddFft
    Public ReadOnly Size As Integer
    Private ReadOnly _odd As Integer
    Private ReadOnly _m As Integer
    Private ReadOnly _cos() As Single, _sin() As Single
    Private ReadOnly _scos() As Single, _ssin() As Single
    Private ReadOnly _rev() As Integer

    Public Sub New(odd As Integer, m As Integer)
        If m < 2 OrElse (m And (m - 1)) <> 0 Then Throw New ArgumentException("m must be a power of two")
        _odd = odd : _m = m : Size = odd * m
        _cos = New Single(Size - 1) {} : _sin = New Single(Size - 1) {}
        For i = 0 To Size - 1
            _cos(i) = CSng(Math.Cos(2 * Math.PI * i / Size))
            _sin(i) = CSng(-Math.Sin(2 * Math.PI * i / Size))
        Next
        _scos = New Single(m \ 2 - 1) {} : _ssin = New Single(m \ 2 - 1) {}
        For i = 0 To m \ 2 - 1
            _scos(i) = CSng(Math.Cos(2 * Math.PI * i / m))
            _ssin(i) = CSng(-Math.Sin(2 * Math.PI * i / m))
        Next
        _rev = New Integer(m - 1) {}
        Dim bits = Numerics.BitOperations.Log2(CUInt(m))
        For i = 0 To m - 1
            Dim r = 0
            For b = 0 To bits - 1
                If (i And (1 << b)) <> 0 Then r = r Or (1 << (bits - 1 - b))
            Next
            _rev(i) = r
        Next
    End Sub

    Private Sub Radix2(re() As Single, im() As Single)
        Dim n = _m
        For i = 0 To n - 1
            Dim j = _rev(i)
            If j > i Then
                Dim tmp = re(i) : re(i) = re(j) : re(j) = tmp
                tmp = im(i) : im(i) = im(j) : im(j) = tmp
            End If
        Next
        Dim half = 1
        While half < n
            Dim stride = n \ (half * 2)
            For first = 0 To n - 1 Step half * 2
                Dim k = 0
                For a = first To first + half - 1
                    Dim b = a + half
                    Dim c = _scos(k), s = _ssin(k)
                    Dim xr = re(b) * c - im(b) * s
                    Dim xi = re(b) * s + im(b) * c
                    re(b) = re(a) - xr
                    im(b) = im(a) - xi
                    re(a) += xr
                    im(a) += xi
                    k += stride
                Next
            Next
            half *= 2
        End While
    End Sub

    Public Sub Forward(re() As Single, im() As Single)
        Dim a(_odd - 1)() As Single, b(_odd - 1)() As Single
        For r = 0 To _odd - 1
            Dim x(_m - 1) As Single, y(_m - 1) As Single
            For i = 0 To _m - 1
                x(i) = re(i * _odd + r)
                y(i) = im(i * _odd + r)
            Next
            Radix2(x, y)
            a(r) = x
            b(r) = y
        Next
        For k = 0 To Size - 1
            Dim j = k And (_m - 1)
            Dim sr = a(0)(j), si = b(0)(j)
            Dim tw = 0
            For r = 1 To _odd - 1
                tw += k
                If tw >= Size Then tw -= Size
                Dim c = _cos(tw), s = _sin(tw)
                sr += a(r)(j) * c - b(r)(j) * s
                si += a(r)(j) * s + b(r)(j) * c
            Next
            re(k) = sr
            im(k) = si
        Next
    End Sub

    ''' <summary>Inverse transform including the 1/N factor.</summary>
    Public Sub Inverse(re() As Single, im() As Single)
        Forward(im, re)
        Dim g = 1.0F / Size
        For i = 0 To Size - 1
            re(i) *= g
            im(i) *= g
        Next
    End Sub
End Class
