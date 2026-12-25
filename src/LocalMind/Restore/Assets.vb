Imports System.IO
Imports System.IO.Compression
Imports System.Net
Imports System.Net.Http
Imports System.Net.Http.Headers
Imports System.Security.Cryptography
Imports System.Threading

' Copied from PastTint (polemarxos/PastTint, Core/Assets.vb). Kept as it is there, inside its own namespace, so the two
' stay easy to compare; LocalMind-specific glue is in RestoreTools.vb.
Namespace PastTintCore

    ''' <summary>A file the app needs, with its exact version and checksum.</summary>
    Public Class Asset
        Public Property Id As String
        Public Property Title As String
        Public Property Url As String
        Public Property Sha256 As String
        Public Property Size As Long
        ''' <summary>Folder inside "tools".</summary>
        Public Property Folder As String
        ''' <summary>For archives: path inside the archive -> file name. Empty: the download itself is the file.</summary>
        Public Property Extract As Dictionary(Of String, String)
        Public Property FileName As String

        Public Function Target() As String
            Return Path.Combine(Paths.Tools, Folder, If(FileName, Extract.Values.First()))
        End Function

        Public Function IsInstalled() As Boolean
            Dim dir = Path.Combine(Paths.Tools, Folder)
            If Extract Is Nothing Then
                Dim f As New FileInfo(Path.Combine(dir, FileName))
                Return f.Exists AndAlso f.Length = Size
            End If
            Dim marker = Path.Combine(dir, Id & ".ok")
            Return Extract.Values.All(Function(v) File.Exists(Path.Combine(dir, v))) AndAlso File.Exists(marker) AndAlso File.ReadAllText(marker).Trim() = Sha256
        End Function

        Private Const Hf As String = "https://huggingface.co/"
        Private Const Nuget As String = "https://api.nuget.org/v3-flatcontainer/"

        Public Shared ReadOnly All As Asset() = {
            New Asset With {.Id = "onnxruntime", .Title = "ONNX Runtime", .Folder = "onnxruntime", .Size = 0,
                .Url = Nuget & "microsoft.ml.onnxruntime.directml/1.24.4/microsoft.ml.onnxruntime.directml.1.24.4.nupkg",
                .Sha256 = "57e9f11b73437bef7a309496135d4c1f96b1a8e9ddba60013fa27bfc1d788681",
                .Extract = New Dictionary(Of String, String) From {{"runtimes/win-x64/native/onnxruntime.dll", "onnxruntime.dll"}, {"runtimes/win-x64/native/onnxruntime_providers_shared.dll", "onnxruntime_providers_shared.dll"}}},
            New Asset With {.Id = "directml", .Title = "DirectML", .Folder = "onnxruntime", .Size = 0,
                .Url = Nuget & "microsoft.ai.directml/1.15.4/microsoft.ai.directml.1.15.4.nupkg",
                .Sha256 = "4e7cb7ddce8cf837a7a75dc029209b520ca0101470fcdf275c1f49736a3615b9",
                .Extract = New Dictionary(Of String, String) From {{"bin/x64-win/DirectML.dll", "DirectML.dll"}}},
            New Asset With {.Id = "scratch", .Title = "Scratch finder", .Folder = "models", .FileName = "scratch.onnx", .Size = 75378775,
                .Url = Hf & "Saimon8420/old-photo-scratch-detection-web/resolve/fdaf4799eaeb7f0ad50ea9e88ac86505486ce3be/scratch_detection_fp16w.onnx",
                .Sha256 = "842a7bb191664c3746a635f5a0b9734098d2558712d047e902ef8d39abb96541"},
            New Asset With {.Id = "lama", .Title = "LaMa", .Folder = "models", .FileName = "lama.onnx", .Size = 208044816,
                .Url = Hf & "Carve/LaMa-ONNX/resolve/c3c0c9e468934d62e79c329e35d82dd09ff8c444/lama_fp32.onnx",
                .Sha256 = "1faef5301d78db7dda502fe59966957ec4b79dd64e16f03ed96913c7a4eb68d6"},
            New Asset With {.Id = "yunet", .Title = "YuNet", .Folder = "models", .FileName = "yunet.onnx", .Size = 232589,
                .Url = Hf & "opencv/face_detection_yunet/resolve/3cc26e7f1014a5ee5d74a42acee58bafc9d0a310/face_detection_yunet_2023mar.onnx",
                .Sha256 = "8f2383e4dd3cfbb4553ea8718107fc0423210dc964f9f4280604804ed2552fa4"},
            New Asset With {.Id = "gfpgan", .Title = "GFPGAN 1.4", .Folder = "models", .FileName = "gfpgan.onnx", .Size = 340256686,
                .Url = Hf & "neurobytemind/GFPGANv1.4.onnx/resolve/e3fd467e3a83420614abb9bf0b1c2c3addd359bc/GFPGANv1.4.onnx",
                .Sha256 = "cd7311b8d9e13cdb1e208b12363182da58c7bf45e26d1aa67bbeac4751aae92e"},
            New Asset With {.Id = "x4plus", .Title = "Real-ESRGAN x4plus", .Folder = "models", .FileName = "realesrgan_x4plus.onnx", .Size = 67051616,
                .Url = Hf & "SceneWorks/real-esrgan-onnx/resolve/09f741bac80a246b407da3ee902bf5f3291b602f/real_esrgan_x4.onnx",
                .Sha256 = "5c586662929cbc686c1a5c38d9c060dbdb4ea5863a1f7672b8c0761e6b89c033"},
            New Asset With {.Id = "x4fast", .Title = "Real-ESRGAN x4v3", .Folder = "models", .FileName = "realesr_general_x4v3.onnx", .Size = 4871181,
                .Url = Hf & "Heliosoph/realesrgan-onnx/resolve/488e5dda07333179f229a6205d92135eea4c25e9/realesr-general-x4v3.onnx",
                .Sha256 = "09b757accd747d7e423c1d352b3e8f23e77cc5742d04bae958d4eb8082b76fa4"},
            New Asset With {.Id = "vivid", .Title = "DDColor (vivid)", .Folder = "models", .FileName = "ddcolor_vivid.onnx", .Size = 469652383,
                .Url = Hf & "irhamtri/ddcolor-onnx/resolve/82805083751b1b765da6b23d23d4f5006fe8ca83/ddcolor-large-512-mixed.onnx",
                .Sha256 = "bb1958f31b736ad40a070bae6a4f138dae731f71f8d98a72bea3e080c5c08402"},
            New Asset With {.Id = "soft", .Title = "DDColor (soft)", .Folder = "models", .FileName = "ddcolor_soft.onnx", .Size = 469662620,
                .Url = Hf & "irhamtri/ddcolor-onnx/resolve/69aab83e33f971e8683940681d307b9c71078911/ddcolor-paper-512-mixed.onnx",
                .Sha256 = "e527ae2b15e1101dfa12e1f8261af322d9ce531ea0b9a4cfcf291b9293e83a0a"},
            New Asset With {.Id = "artistic", .Title = "DDColor (artistic)", .Folder = "models", .FileName = "ddcolor_artistic.onnx", .Size = 469647497,
                .Url = Hf & "irhamtri/ddcolor-onnx/resolve/69aab83e33f971e8683940681d307b9c71078911/ddcolor-artistic-512-mixed.onnx",
                .Sha256 = "57976ad3000f7028a63b0cdef433a369e8dadbaee93af48db510923e1d83c808"},
            New Asset With {.Id = "light", .Title = "DDColor (light)", .Folder = "models", .FileName = "ddcolor_light.onnx", .Size = 122952682,
                .Url = Hf & "irhamtri/ddcolor-onnx/resolve/69aab83e33f971e8683940681d307b9c71078911/ddcolor-tiny-512-mixed.onnx",
                .Sha256 = "9b1cdc6b006d8802433349f7eebe16ac2a3f86f52d050d6ca5d8abd91c1b1a60"}}

        Public Shared Function ById(id As String) As Asset
            Return All.First(Function(a) a.Id = id)
        End Function

        Public Shared Function Missing(ids As IEnumerable(Of String)) As List(Of Asset)
            Return ids.Select(Function(i) ById(i)).Where(Function(a) Not a.IsInstalled()).ToList()
        End Function
    End Class

    Public Class DownloadProgress
        Public Property Title As String
        Public Property Done As Long
        Public Property Total As Long
        Public Property BytesPerSecond As Double
        Public Property Checking As Boolean
    End Class

    Public Module Downloader
        Private ReadOnly Http As HttpClient = MakeClient()

        Private Function MakeClient() As HttpClient
            Dim c As New HttpClient(New SocketsHttpHandler With {.ConnectTimeout = TimeSpan.FromSeconds(30), .AutomaticDecompression = DecompressionMethods.None}) With {.Timeout = Timeout.InfiniteTimeSpan}
            c.DefaultRequestHeaders.UserAgent.ParseAdd("PastTint/1.0")
            Return c
        End Function

        ''' <summary>Downloads, checks and unpacks every file that is missing.</summary>
        Public Async Function EnsureAsync(ids As IEnumerable(Of String), progress As Action(Of DownloadProgress), ct As CancellationToken) As Task
            For Each a In Asset.Missing(ids)
                Await FetchAsync(a, progress, ct).ConfigureAwait(False)
            Next
        End Function

        Private Async Function FetchAsync(a As Asset, progress As Action(Of DownloadProgress), ct As CancellationToken) As Task
            Dim dir = Path.Combine(Paths.Tools, a.Folder)
            Directory.CreateDirectory(dir)
            ' the checksum in the name means that a half download of another version is never continued
            Dim part = Path.Combine(dir, a.Id & "-" & a.Sha256.Substring(0, 8) & ".part")
            CheckSpace(dir, a, If(File.Exists(part), New FileInfo(part).Length, 0L))
            Log.Write("Downloading " & a.Id & " from " & a.Url)
            Dim attempt = 0
            Do
                attempt += 1
                Dim failure As Exception = Nothing
                Try
                    Await DownloadAsync(a, part, progress, ct).ConfigureAwait(False)
                Catch ex As OperationCanceledException When ct.IsCancellationRequested
                    Throw
                Catch ex As Exception When TypeOf ex Is HttpRequestException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is OperationCanceledException
                    failure = ex
                End Try
                If failure Is Nothing Then
                    progress?.Invoke(New DownloadProgress With {.Title = a.Title, .Done = 1, .Total = 1, .Checking = True})
                    Dim actual = Await HashAsync(part, ct).ConfigureAwait(False)
                    If actual = a.Sha256 Then Exit Do
                    File.Delete(part)
                    failure = New InvalidDataException(Lang.T("Το αρχείο που κατέβηκε δεν είναι σωστό: ", "The downloaded file is not correct: ") & a.Title)
                End If
                Log.Write($"Download of {a.Id}, attempt {attempt} failed", failure)
                If attempt >= 4 Then Throw New IOException(Lang.T("Δεν ολοκληρώθηκε η λήψη του ", "Could not download ") & a.Title & ". " & Lang.T("Έλεγξε τη σύνδεση και δοκίμασε ξανά: η λήψη θα συνεχίσει από εκεί που έμεινε.", "Check your connection and try again: the download continues where it stopped."), failure)
                Await Task.Delay(1500 * attempt, ct).ConfigureAwait(False)
            Loop
            Await Task.Run(Sub() Install(a, part, dir), ct).ConfigureAwait(False)
            Log.Write("Installed " & a.Id)
        End Function

        Private Sub CheckSpace(dir As String, a As Asset, already As Long)
            Dim free As Long
            Try
                free = New DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))).AvailableFreeSpace
            Catch
                Return
            End Try
            Dim need = Math.Max(a.Size, 60L << 20) * If(a.Extract Is Nothing, 1, 3) - already + (100L << 20)
            If free < need Then Throw New IOException(Lang.T($"Δεν υπάρχει αρκετός χώρος στον δίσκο: χρειάζονται {Fmt.Bytes(need)} και υπάρχουν {Fmt.Bytes(free)}.", $"Not enough disk space: {Fmt.Bytes(need)} needed, {Fmt.Bytes(free)} free."))
        End Sub

        Private Async Function DownloadAsync(a As Asset, part As String, progress As Action(Of DownloadProgress), ct As CancellationToken) As Task
            Dim have = If(File.Exists(part), New FileInfo(part).Length, 0L)
            If a.Extract Is Nothing AndAlso have = a.Size Then Return
            Using req As New HttpRequestMessage(HttpMethod.Get, a.Url)
                If have > 0 Then req.Headers.Range = New RangeHeaderValue(have, Nothing)
                Using resp = Await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(False)
                    If resp.StatusCode = HttpStatusCode.RequestedRangeNotSatisfiable Then Return ' already complete; the checksum decides
                    resp.EnsureSuccessStatusCode()
                    If resp.StatusCode <> HttpStatusCode.PartialContent Then have = 0
                    Dim total = have + If(resp.Content.Headers.ContentLength, 0L)
                    Dim clock = Stopwatch.StartNew()
                    Dim lastShown = -1000L, got = 0L
                    Using src = Await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(False),
                          dst As New FileStream(part, If(have > 0, FileMode.Append, FileMode.Create), FileAccess.Write, FileShare.None, 1 << 20)
                        Dim buf(131071) As Byte
                        Do
                            Dim n As Integer
                            ' a connection that goes quiet for 40 seconds counts as lost
                            Using quiet = CancellationTokenSource.CreateLinkedTokenSource(ct)
                                quiet.CancelAfter(TimeSpan.FromSeconds(40))
                                n = Await src.ReadAsync(buf.AsMemory(), quiet.Token).ConfigureAwait(False)
                            End Using
                            If n = 0 Then Exit Do
                            dst.Write(buf, 0, n)
                            got += n
                            If clock.ElapsedMilliseconds - lastShown > 200 Then
                                lastShown = clock.ElapsedMilliseconds
                                progress?.Invoke(New DownloadProgress With {.Title = a.Title, .Done = have + got, .Total = total, .BytesPerSecond = got / Math.Max(0.2, clock.Elapsed.TotalSeconds)})
                            End If
                        Loop
                    End Using
                    If total > 0 AndAlso have + got < total Then Throw New IOException("The connection closed early.")
                End Using
            End Using
        End Function

        Private Async Function HashAsync(file As String, ct As CancellationToken) As Task(Of String)
            Using fs As New FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, True)
                Return Convert.ToHexString(Await SHA256.HashDataAsync(fs, ct).ConfigureAwait(False)).ToLowerInvariant()
            End Using
        End Function

        Private Sub Install(a As Asset, part As String, dir As String)
            If a.Extract Is Nothing Then
                File.Move(part, Path.Combine(dir, a.FileName), True)
                Return
            End If
            Using z = ZipFile.OpenRead(part)
                For Each pair In a.Extract
                    Dim star = pair.Key.IndexOf("*"c)
                    Dim e = z.Entries.FirstOrDefault(Function(x) If(star < 0, x.FullName = pair.Key, x.FullName.StartsWith(pair.Key.Substring(0, star)) AndAlso x.FullName.EndsWith(pair.Key.Substring(star + 1))))
                    If e Is Nothing Then Throw New InvalidDataException(pair.Key & " is missing from the download of " & a.Title)
                    Dim target = Path.Combine(dir, pair.Value)
                    Directory.CreateDirectory(Path.GetDirectoryName(target))
                    e.ExtractToFile(target, True)
                Next
            End Using
            File.WriteAllText(Path.Combine(dir, a.Id & ".ok"), a.Sha256)
            File.Delete(part)
        End Sub
    End Module

End Namespace
