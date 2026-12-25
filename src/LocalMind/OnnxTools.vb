Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Microsoft.ML.OnnxRuntime
Imports Microsoft.ML.OnnxRuntime.Tensors

''' <summary>
''' Small helper models run with ONNX Runtime on the CPU: background removal (BiRefNet: full 1024 or lite 512, MIT) and
''' depth maps for "copy the layout" (Depth Anything V2 small, Apache-2.0).
''' </summary>
Public Module OnnxTools
    Private ReadOnly Mean As Single() = {0.485F, 0.456F, 0.406F}
    Private ReadOnly Std As Single() = {0.229F, 0.224F, 0.225F}

    Private ReadOnly DepthFiles As MediaFile() = {
        New MediaFile With {.Repo = "onnx-community/depth-anything-v2-small-ONNX", .Path = "onnx/model.onnx", .Size = 127382},
        New MediaFile With {.Repo = "onnx-community/depth-anything-v2-small-ONNX", .Path = "onnx/model.onnx_data", .Size = 98798080}}

    ''' <summary>Connects these tools to the studio.</summary>
    Public Sub Register()
        MediaStudio.BackgroundRemover = AddressOf RemoveBackgroundAsync
        MediaStudio.DepthEstimator = AddressOf DepthMapAsync
        MediaStudio.EdgeDetector = AddressOf ImageTools.SaveEdges
        MediaStudio.ToolsRelease = AddressOf ReleaseModels
    End Sub

    Private Function Options() As SessionOptions
        ' (ONNX Runtime first: on Windows the DirectML build, downloaded the first time — see RestoreTools.EnsureOnnx)
        RestoreTools.EnsureOnnx()
        Dim o As New SessionOptions()
        o.EnableCpuMemArena = False         ' keeps RAM use low for a one-off run
        o.IntraOpNumThreads = Math.Max(1, Environment.ProcessorCount - 1)
        Return o
    End Function

    ' ✂ The background model stays loaded while pictures keep coming (many pictures at once), and is let go
    ' 90 s after the last one, so its memory (several GB for the full model) comes back.
    Private ReadOnly _cutLock As New Object()
    Private _cutSession As InferenceSession
    Private _cutFile As String
    Private _cutTimer As Threading.Timer

    ''' <summary>The loaded background model for this file (loads it, or swaps the other one out).</summary>
    Private Function CutoutSession(modelFile As String) As InferenceSession
        If _cutSession IsNot Nothing AndAlso String.Equals(_cutFile, modelFile, StringComparison.OrdinalIgnoreCase) Then Return _cutSession
        _cutSession?.Dispose()
        _cutSession = Nothing
        _cutFile = Nothing
        Using opts = Options()
            _cutSession = New InferenceSession(modelFile, opts)
        End Using
        _cutFile = modelFile
        Return _cutSession
    End Function

    ''' <summary>Lets go of the loaded background model (its memory comes back).</summary>
    Public Sub ReleaseModels()
        SyncLock _cutLock
            _cutTimer?.Dispose()
            _cutTimer = Nothing
            _cutSession?.Dispose()
            _cutSession = Nothing
            _cutFile = Nothing
        End SyncLock
    End Sub

    ''' <summary>The square side the model reads (1024 for the full model, 512 for the lite one), from the model itself.</summary>
    Public Function ModelSide(session As InferenceSession) As Integer
        Dim d = session.InputMetadata.Values.First().Dimensions
        Dim s = If(d.Length >= 4, d(d.Length - 1), 0)
        Return If(s > 0, s, 1024)
    End Function

    ''' <summary>
    ''' The see-through mask (0 = background, 255 = subject) of a picture: <paramref name="tensor"/> gives the picture
    ''' as the model's input for the side it reads (side × side, normalized, CHW). Returns the mask and its side.
    ''' </summary>
    Public Function AlphaFrom(modelFile As String, tensor As Func(Of Integer, Single()), Optional keepLoaded As Boolean = True) As (Alpha As Byte(), Side As Integer)
        SyncLock _cutLock
            _cutTimer?.Dispose()
            _cutTimer = Nothing
            Try
                Dim session = CutoutSession(modelFile)
                Dim side = ModelSide(session)
                Dim input = New DenseTensor(Of Single)(tensor(side), {1, 3, side, side})
                Using results = session.Run({NamedOnnxValue.CreateFromTensor(session.InputMetadata.Keys.First(), input)})
                    Dim o = results.First().AsEnumerable(Of Single)().ToArray()
                    Dim alpha = o.Select(Function(x) CByte(Math.Clamp(255.0 / (1.0 + Math.Exp(-x)), 0, 255))).ToArray()
                    Return (alpha, side)
                End Using
            Finally
                If keepLoaded AndAlso _cutSession IsNot Nothing Then
                    _cutTimer = New Threading.Timer(Sub(st) ReleaseModels(), Nothing, 90000, Threading.Timeout.Infinite)
                Else
                    _cutSession?.Dispose()
                    _cutSession = Nothing
                    _cutFile = Nothing
                End If
            End Try
        End SyncLock
    End Function

    Public Function RemoveBackgroundAsync(modelFile As String, picture As String, output As String) As Task
        Return Task.Run(Sub()
                            Dim r = AlphaFrom(modelFile, Function(side) ImageTools.ToTensor(picture, side, side, Mean, Std).Data)
                            ImageTools.ApplyAlpha(picture, r.Alpha, r.Side, r.Side, output)
                        End Sub)
    End Function

    ' ───────── 🙂 CodeFormer (faces) ─────────

    ''' <summary>
    ''' Faces repaired by CodeFormer: each tensor is a 512 × 512 face (RGB, -1…1, CHW); the answers are the same.
    ''' <paramref name="fidelity"/> 0 = cleanest, 1 = closest to the photo (0.7: still the same person).
    ''' </summary>
    Public Function FacesFrom(modelFile As String, tensors As List(Of Single()), Optional fidelity As Double = 0.7) As List(Of Single())
        Dim outs As New List(Of Single())()
        Using opts = Options()
            Using session As New InferenceSession(modelFile, opts)
                Dim names = session.InputMetadata.Keys.ToList()
                Dim xName = names.FirstOrDefault(Function(n) session.InputMetadata(n).ElementType Is GetType(Single))
                Dim wName = names.FirstOrDefault(Function(n) session.InputMetadata(n).ElementType Is GetType(Double))
                For Each face In tensors
                    Dim inputs As New List(Of NamedOnnxValue) From {NamedOnnxValue.CreateFromTensor(xName, New DenseTensor(Of Single)(face, {1, 3, 512, 512}))}
                    If wName IsNot Nothing Then inputs.Add(NamedOnnxValue.CreateFromTensor(wName, New DenseTensor(Of Double)(New Double() {fidelity}, Array.Empty(Of Integer)())))
                    Using results = session.Run(inputs)
                        Dim y = results.FirstOrDefault(Function(r) r.Name = "y")
                        If y Is Nothing Then y = results.First()
                        outs.Add(y.AsEnumerable(Of Single)().ToArray())
                    End Using
                Next
            End Using
        End Using
        Return outs
    End Function

    ''' <summary>Square face pictures repaired by CodeFormer, each saved as a 512 × 512 PNG.</summary>
    Public Function RestoreFacesAsync(modelFile As String, faces As List(Of String), outputs As List(Of String)) As Task
        Return Task.Run(Sub()
                            Dim half = {0.5F, 0.5F, 0.5F}
                            Dim ins = faces.Select(Function(f) ImageTools.ToTensor(f, 512, 512, half, half).Data).ToList()
                            Dim outs = FacesFrom(modelFile, ins)
                            For i = 0 To outs.Count - 1
                                ImageTools.SaveFromTensor(outs(i), 512, 512, outputs(i))
                            Next
                        End Sub)
    End Function

    Public Async Function DepthMapAsync(picture As String, output As String, progress As Action(Of Integer, String), ct As CancellationToken) As Task
        Dim missing = DepthFiles.Where(Function(f) Not MediaStudio.IsPresent(f)).ToList()
        For Each f In missing
            Dim url = $"https://huggingface.co/{f.Repo}/resolve/main/{f.Path}"
            Await Downloader.DownloadFileAsync(url, MediaStudio.LocalPath(f), Nothing,
                Sub(done, size, speed) progress?.Invoke(0, $"Depth model {Downloader.FormatBytes(done)} / {Downloader.FormatBytes(f.Size)}"), ct, f.Size)
        Next
        Await Task.Run(Sub()
                           Const S = 518                              ' multiple of 14, as the model expects
                           Dim t = ImageTools.ToTensor(picture, S, S, Mean, Std)
                           Using opts = Options()
                               Using session As New InferenceSession(MediaStudio.LocalPath(DepthFiles(0)), opts)
                                   Dim input = New DenseTensor(Of Single)(t.Data, {1, 3, S, S})
                                   Using results = session.Run({NamedOnnxValue.CreateFromTensor("pixel_values", input)})
                                       Dim d = results.First().AsEnumerable(Of Single)().ToArray()
                                       ImageTools.SaveGrey(d, S, S, t.OrigW, t.OrigH, output)
                                   End Using
                               End Using
                           End Using
                       End Sub, ct)
    End Function
End Module
