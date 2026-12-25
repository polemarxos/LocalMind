Imports System.IO
Imports Microsoft.ML.OnnxRuntime
Imports Microsoft.ML.OnnxRuntime.Tensors

' Copied from PastTint (polemarxos/PastTint, Core/Nets.vb). Kept as it is there, inside its own namespace, so the two
' stay easy to compare; LocalMind-specific glue is in RestoreTools.vb.
Namespace PastTintCore

    ''' <summary>
    ''' Runs the networks. On a graphics card with enough memory they stay loaded, so the next photo starts at once; otherwise only
    ''' the last one is kept. If the graphics card fails, the processor takes over.
    ''' </summary>
    Public Class Nets
        Implements IDisposable

        Private Class Loaded
            Public Property Session As InferenceSession
            Public Property OnGpu As Boolean
        End Class

        Private ReadOnly _gpu As Integer
        Private ReadOnly _keep As Boolean
        Private ReadOnly _open As New Dictionary(Of String, Loaded)
        ''' <summary>Networks that did not work on the graphics card in this run of the program.</summary>
        Private Shared ReadOnly Failed As New HashSet(Of String)

        ''' <param name="gpuIndex">DirectML number of the graphics card, or -1 for the processor.</param>
        ''' <param name="keepLoaded">Leave the networks in the memory of the graphics card.</param>
        Public Sub New(gpuIndex As Integer, Optional keepLoaded As Boolean = False)
            _gpu = gpuIndex
            _keep = keepLoaded AndAlso gpuIndex >= 0
            Engines.UseOnnx()
        End Sub

        Public ReadOnly Property OnGpu As Boolean
            Get
                Return _gpu >= 0
            End Get
        End Property

        ''' <summary>Fixed sizes: DirectML prepares the whole network once instead of on every run.</summary>
        Private Shared ReadOnly Sizes As New Dictionary(Of String, (Name As String, Size As Long)()) From {
            {"lama", {("batch", 1L)}}, {"x4plus", {("h", 256L), ("w", 256L)}}, {"x4fast", {("batch_size", 1L), ("height", 256L), ("width", 256L)}}}

        Private Function Open(id As String, gpu As Boolean) As InferenceSession
            Dim hit As Loaded = Nothing
            If _open.TryGetValue(id, hit) Then
                If hit.OnGpu = gpu Then Return hit.Session
                hit.Session.Dispose()
                _open.Remove(id)
            End If
            If Not _keep Then CloseAll()
            Dim clock = Stopwatch.StartNew()
            Dim file = Asset.ById(id).Target()
            If Not IO.File.Exists(file) Then Throw New FileNotFoundException(Lang.T("Λείπει ένα αρχείο μοντέλου: ", "A model file is missing: ") & file)
            If id = "lama" Then file = LamaGraph(file)
            Using so As New SessionOptions
                ' the arena never gives memory back, and these models take turns
                so.EnableCpuMemArena = False
                so.EnableMemoryPattern = False
                so.ExecutionMode = ExecutionMode.ORT_SEQUENTIAL
                so.LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR
                If Sizes.ContainsKey(id) Then
                    For Each z In Sizes(id) : so.AddFreeDimensionOverrideByName(z.Name, z.Size) : Next
                End If
                If gpu Then
                    so.AppendExecutionProvider_DML(_gpu)
                Else
                    so.IntraOpNumThreads = Math.Max(1, If(Environment.ProcessorCount > 4, Environment.ProcessorCount - 1, Environment.ProcessorCount))
                End If
                Dim s As New InferenceSession(file, so)
                _open(id) = New Loaded With {.Session = s, .OnGpu = gpu}
                Log.Write($"Loaded {id} on the {If(gpu, "graphics card", "processor")} in {clock.Elapsed.TotalSeconds:0.0} s")
                Return s
            End Using
        End Function

        ''' <summary>
        ''' DirectML refuses a five-dimensional multiplication in the published LaMa file. This small graph does the same with four
        ''' dimensions and reads its weights from that file (made by scripts/lama_graph.py).
        ''' </summary>
        Private Shared Function LamaGraph(weights As String) As String
            Dim target = Path.Combine(Path.GetDirectoryName(weights), "lama_graph.onnx")
            Using src = GetType(Nets).Assembly.GetManifestResourceStream("lama_graph.onnx")
                If Not File.Exists(target) OrElse New FileInfo(target).Length <> src.Length Then
                    Using dst = File.Create(target) : src.CopyTo(dst) : End Using
                End If
            End Using
            Return target
        End Function

        Private Sub CloseAll()
            For Each l In _open.Values : l.Session.Dispose() : Next
            _open.Clear()
        End Sub

        ''' <summary>Returns all outputs by name.</summary>
        Public Function Run(id As String, ParamArray inputs As DenseTensor(Of Single)()) As Dictionary(Of String, Single())
            Dim gpu = OnGpu
            SyncLock Failed
                If Failed.Contains(id) Then gpu = False
            End SyncLock
            If gpu Then
                Try
                    Dim r = RunOn(id, True, inputs)
                    If r.Values.All(Function(v) Sane(v)) Then Return r
                    Log.Write(id & " gave unusable numbers on the graphics card, using the processor")
                Catch ex As Exception When TypeOf ex Is OnnxRuntimeException OrElse TypeOf ex Is EntryPointNotFoundException OrElse TypeOf ex Is Runtime.InteropServices.SEHException
                    Log.Write(id & " did not run on the graphics card, using the processor", ex)
                    ' other networks may be holding the memory it needed
                    CloseAll()
                End Try
                SyncLock Failed
                    Failed.Add(id)
                End SyncLock
            End If
            Return RunOn(id, False, inputs)
        End Function

        Private Shared Function Sane(v As Single()) As Boolean
            For i = 0 To v.Length - 1 Step Math.Max(1, v.Length \ 997)
                If Not Single.IsFinite(v(i)) Then Return False
            Next
            Return True
        End Function

        Private Function RunOn(id As String, gpu As Boolean, inputs As DenseTensor(Of Single)()) As Dictionary(Of String, Single())
            Dim session = Open(id, gpu)
            Dim names = session.InputNames
            Dim feed = inputs.Select(Function(t, i) NamedOnnxValue.CreateFromTensor(names(i), t)).ToList()
            Using res = session.Run(feed)
                Dim d As New Dictionary(Of String, Single())
                For Each r In res
                    Dim t = r.AsTensor(Of Single)()
                    Dim dense = TryCast(t, DenseTensor(Of Single))
                    d(r.Name) = If(dense IsNot Nothing, dense.Buffer.ToArray(), t.ToArray())
                Next
                Return d
            End Using
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            CloseAll()
        End Sub
    End Class

    Public Class StepReport
        Public Property Text As String
        ''' <summary>0 to 1 inside this step.</summary>
        Public Property Fraction As Double
    End Class

End Namespace
