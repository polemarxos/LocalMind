Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' 🔍 Finds things in a picture from a description: Qwen2.5-VL 7B (the vision part the picture edit model already uses)
''' run by llama.cpp's llama-mtmd-cli, asked for boxes in JSON. The picture is first resized to a size the model reads
''' as it is, so its numbers map back to the photo exactly.
''' </summary>
Public Module VisionLocator
    Public Const ModelRepo As String = "unsloth/Qwen2.5-VL-7B-Instruct-GGUF"
    Public Const ModelFile As String = "Qwen2.5-VL-7B-Instruct-Q4_K_M.gguf"
    Public Const ModelSize As Long = 4683072384
    Public Const ProjFile As String = "mmproj-F16.gguf"
    Public Const ProjSize As Long = 1354163040

    ''' <summary>Where the files go (the same folder the picture edit model's parts use, so they are shared).</summary>
    Public Function ModelFolder() As String
        Return Path.Combine(MediaStudio.Folder, ModelRepo.Replace("/", "__"))
    End Function

    ''' <summary>The Qwen2.5-VL 7B files already on this PC (any quantization in the folder), or Nothing.</summary>
    Public Function Installed() As (Model As String, Proj As String)?
        Dim d = ModelFolder()
        If Not Directory.Exists(d) Then Return Nothing
        Dim ggufs = Directory.GetFiles(d, "*.gguf")
        Dim proj = ggufs.Where(Function(f) Path.GetFileName(f).StartsWith("mmproj", StringComparison.OrdinalIgnoreCase)).
                         OrderBy(Function(f) If(Path.GetFileName(f).Contains("F16"), 0, 1)).FirstOrDefault()
        Dim model = ggufs.Where(Function(f) Not Path.GetFileName(f).StartsWith("mmproj", StringComparison.OrdinalIgnoreCase) AndAlso
                                            Path.GetFileName(f).IndexOf("Qwen2.5-VL", StringComparison.OrdinalIgnoreCase) >= 0).
                          OrderBy(Function(f) If(Path.GetFileName(f).Contains("Q4_K_M"), 0, 1)).FirstOrDefault()
        If model Is Nothing OrElse proj Is Nothing Then Return Nothing
        Return (model, proj)
    End Function

    ''' <summary>Downloads the two files (about 6 GB) when they aren't here yet.</summary>
    Public Async Function EnsureAsync(progress As Action(Of String), ct As CancellationToken) As Task(Of (Model As String, Proj As String))
        Dim have = Installed()
        If have.HasValue Then Return have.Value
        Dim d = ModelFolder()
        Directory.CreateDirectory(d)
        For Each f In {(ModelFile, ModelSize), (ProjFile, ProjSize)}
            Dim target = Path.Combine(d, f.Item1)
            If File.Exists(target) AndAlso New FileInfo(target).Length = f.Item2 Then Continue For
            Await Downloader.DownloadFileAsync($"https://huggingface.co/{ModelRepo}/resolve/main/{f.Item1}", target, Nothing,
                                               Sub(done, size, speed) progress?.Invoke(Downloader.ProgressText("Qwen2.5-VL " & f.Item1, done, size, speed)), ct, f.Item2)
        Next
        Return (Path.Combine(d, ModelFile), Path.Combine(d, ProjFile))
    End Function

    ''' <summary>llama.cpp's program for pictures (next to llama-server), or Nothing.</summary>
    Public Function CliExe() As String
        Try
            Dim server = AppCore.Engine.ServerExe()
            If String.IsNullOrEmpty(server) Then Return Nothing
            Dim exe = Path.Combine(Path.GetDirectoryName(server), If(OperatingSystem.IsWindows(), "llama-mtmd-cli.exe", "llama-mtmd-cli"))
            Return If(File.Exists(exe), exe, Nothing)
        Catch
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' Asks the vision model one question about a picture and returns its answer. <paramref name="seen"/> is the picture
    ''' as given (already at <see cref="ZoomTools.VisionSize"/>).
    ''' </summary>
    Public Async Function AskAsync(exe As String, model As String, proj As String, seen As String, question As String,
                                   ct As CancellationToken, Optional gpuLayers As Integer = 99) As Task(Of String)
        Dim psi As New ProcessStartInfo(exe) With {
            .UseShellExecute = False, .CreateNoWindow = True,
            .RedirectStandardOutput = True, .RedirectStandardError = True,
            .StandardOutputEncoding = Encoding.UTF8, .StandardErrorEncoding = Encoding.UTF8,
            .WorkingDirectory = Path.GetDirectoryName(exe)}
        ' (the question in a UTF-8 file: Greek words arrive as they are, whatever the Windows code page)
        Dim qFile = Path.Combine(Path.GetTempPath(), "localmind-vision-" & Guid.NewGuid().ToString("N") & ".txt")
        File.WriteAllText(qFile, question, New UTF8Encoding(False))
        For Each a In {"-m", model, "--mmproj", proj, "--image", seen, "-f", qFile,
                       "-n", "400", "--temp", "0", "-c", "8192", "-ngl", gpuLayers.ToString(), "--no-warmup"}
            psi.ArgumentList.Add(a)
        Next
        Try
        Using p As New Process() With {.StartInfo = psi}
            Dim outText As New StringBuilder(), errText As New StringBuilder()
            AddHandler p.OutputDataReceived, Sub(s, e)
                                                 If e.Data IsNot Nothing Then SyncLock outText : outText.AppendLine(e.Data) : End SyncLock
                                             End Sub
            AddHandler p.ErrorDataReceived, Sub(s, e)
                                                If e.Data IsNot Nothing Then SyncLock errText : errText.AppendLine(e.Data) : End SyncLock
                                            End Sub
            p.Start()
            p.BeginOutputReadLine()
            p.BeginErrorReadLine()
            Using reg = ct.Register(Sub()
                                        Try
                                            If Not p.HasExited Then p.Kill(True)
                                        Catch
                                        End Try
                                    End Sub)
                Await p.WaitForExitAsync(ct)
            End Using
            p.WaitForExit()
            If p.ExitCode <> 0 Then
                Dim tail = String.Join(vbLf, errText.ToString().Split({vbLf}, StringSplitOptions.RemoveEmptyEntries).Reverse().Take(6).Reverse())
                Throw New Exception($"The vision model stopped (exit {p.ExitCode}). {tail}".Trim())
            End If
            Return outText.ToString()
        End Using
        Finally
            Try
                File.Delete(qFile)
            Catch
            End Try
        End Try
    End Function
End Module
