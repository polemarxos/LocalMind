Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.IO.Compression
Imports System.Linq
Imports System.Net.Http
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks
Imports Newtonsoft.Json.Linq

''' <summary>
''' Installs helper programs (whisper.cpp, stable-diffusion.cpp) from their official GitHub
''' releases into &lt;exe folder&gt;\Engine\&lt;name&gt;\&lt;variant&gt;.
''' </summary>
Public Module ExternalTools

    Public Class ToolPackage
        Public Property Name As String                 ' e.g. "whisper"
        Public Property Flavor As String              ' e.g. "cuda12"
        Public Property Repo As String                 ' owner/name on GitHub
        Public Property AssetPatterns As String()      ' all must be found in one release (main zip first)
        Public Property ExeName As String              ' e.g. "whisper-cli.exe"
    End Class

    Public Function ToolDir(p As ToolPackage) As String
        Return Path.Combine(AppPaths.EngineFolder, p.Name, p.Flavor)
    End Function

    Public Function FindExe(p As ToolPackage) As String
        Dim d = ToolDir(p)
        If Not Directory.Exists(d) Then Return Nothing
        Dim exe = If(OperatingSystem.IsWindows(), p.ExeName, Path.GetFileNameWithoutExtension(p.ExeName))
        Return Directory.EnumerateFiles(d, exe, SearchOption.AllDirectories).FirstOrDefault()
    End Function

    Public Function InstalledTag(p As ToolPackage) As String
        Dim f = Path.Combine(ToolDir(p), "version.txt")
        Return If(File.Exists(f), File.ReadAllText(f).Trim(), Nothing)
    End Function

    ''' <summary>The newest release with every asset the package needs: its files and its version (tag).</summary>
    Private Async Function FindReleaseAsync(p As ToolPackage, ct As CancellationToken) As Task(Of (Urls As List(Of (Url As String, Size As Long)), Tag As String))
        Dim rx = p.AssetPatterns.Select(Function(x) New Regex(x, RegexOptions.IgnoreCase)).ToArray()
        Dim urls As List(Of (Url As String, Size As Long)) = Nothing
        Dim tag As String = Nothing

        For Each rel In JArray.Parse(Await GitHubApi.GetTextAsync($"https://api.github.com/repos/{p.Repo}/releases?per_page=15", ct))
            If rel.Value(Of Boolean)("draft") Then Continue For
            Dim assets = CType(rel("assets"), JArray)
            Dim found As New List(Of (Url As String, Size As Long))
            For Each r In rx
                Dim a = assets.FirstOrDefault(Function(x) r.IsMatch(x.Value(Of String)("name")))
                If a Is Nothing Then Exit For
                found.Add((a.Value(Of String)("browser_download_url"), a.Value(Of Long)("size")))
            Next
            If found.Count = rx.Length Then
                urls = found
                tag = rel.Value(Of String)("tag_name")
                ' LocalMind's own engine builds keep one release tag: the zip name tells the version
                If tag.StartsWith("engines-", StringComparison.Ordinal) Then tag &= "/" & Path.GetFileName(New Uri(found(0).Url).LocalPath)
                Exit For
            End If
        Next
        If urls Is Nothing Then Throw New Exception($"No Windows build of {p.Name} ({p.Flavor}) found in the latest releases of {p.Repo}.")
        Return (urls, tag)
    End Function

    ''' <summary>
    ''' 🔄 Only checks: the version a newer build would bring (Nothing when the one here is the newest, isn't installed,
    ''' or that version failed on this PC before).
    ''' </summary>
    Public Async Function NewerAsync(p As ToolPackage, ct As CancellationToken) As Task(Of String)
        If FindExe(p) Is Nothing Then Return Nothing
        Dim found = Await FindReleaseAsync(p, ct)
        If found.Tag = InstalledTag(p) OrElse EngineHistory.IsBad(p.Name & "/" & p.Flavor, found.Tag) Then Return Nothing
        Return found.Tag
    End Function

    ''' <summary>Downloads the newest release that has every asset the package needs.</summary>
    Public Async Function InstallAsync(p As ToolPackage, progress As Action(Of String), ct As CancellationToken,
                                       Optional onlyIfNewer As Boolean = False) As Task(Of String)
        progress?.Invoke($"Looking for {p.Name} ({p.Flavor}) on GitHub…")
        Dim found = Await FindReleaseAsync(p, ct)
        Dim urls = found.Urls
        Dim tag = found.Tag
        If onlyIfNewer AndAlso FindExe(p) IsNot Nothing AndAlso tag = InstalledTag(p) Then Return tag
        ' (a version that failed on this PC before and was swapped back: wait for the next one)
        If onlyIfNewer AndAlso FindExe(p) IsNot Nothing AndAlso EngineHistory.IsBad(p.Name & "/" & p.Flavor, tag) Then Return InstalledTag(p)

        Dim target = ToolDir(p)
        Dim staging = target & ".new"
        If Directory.Exists(staging) Then Directory.Delete(staging, True)
        Directory.CreateDirectory(staging)
        Dim total = urls.Sum(Function(u) u.Size)
        Dim before As Long = 0
        For Each u In urls
            Dim zip = Path.Combine(staging, Path.GetFileName(New Uri(u.Url).LocalPath))
            Dim b = before
            Await Downloader.DownloadFileAsync(u.Url, zip, Nothing,
                Sub(done, size, speed) progress?.Invoke(Downloader.ProgressText($"{p.Name} {tag}", b + done, total, speed)), ct, u.Size)
            ZipFile.ExtractToDirectory(zip, staging, True)
            File.Delete(zip)
            before += u.Size
        Next
        File.WriteAllText(Path.Combine(staging, "version.txt"), tag)
        ' (a build that works here is kept as the previous one, to go back to if the new one fails)
        EngineHistory.Replace(target, staging)
        ' the builds for another GPU backend (after switching CUDA ↔ Vulkan ↔ CPU) are no longer used
        Try
            For Each other In Directory.GetDirectories(Path.GetDirectoryName(target))
                Dim name = Path.GetFileName(other.TrimEnd(Path.DirectorySeparatorChar))
                ' (the CPU build stays: speech falls back to it when the GPU build can't start)
                If Not String.Equals(other.TrimEnd(Path.DirectorySeparatorChar), target.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase) AndAlso
                   Not name.Equals("cpu", StringComparison.OrdinalIgnoreCase) AndAlso Not name.EndsWith(".new", StringComparison.OrdinalIgnoreCase) AndAlso
                   Not String.Equals(other.TrimEnd(Path.DirectorySeparatorChar), EngineHistory.PrevDir(target), StringComparison.OrdinalIgnoreCase) AndAlso
                   (p.Flavor <> "cpu") Then
                    Try : Directory.Delete(other, True) : Catch : End Try
                End If
            Next
        Catch
        End Try
        progress?.Invoke($"{p.Name} installed ({tag})")
        Return tag
    End Function


    ''' <summary>
    ''' An installed build whose program file is gone (an antivirus program, an unfinished update) is installed again.
    ''' Returns Nothing when all is well, the name when it was repaired, or "!" &amp; the name when it is still missing.
    ''' </summary>
    Public Async Function RepairIfBrokenAsync(p As ToolPackage, progress As Action(Of String), ct As CancellationToken) As Task(Of String)
        If InstalledTag(p) Is Nothing OrElse FindExe(p) IsNot Nothing Then Return Nothing
        Try
            Await InstallAsync(p, progress, ct)
        Catch ex As Exception When Not ct.IsCancellationRequested
        End Try
        Return If(FindExe(p) IsNot Nothing, p.Name, "!" & p.Name)
    End Function
    ''' <summary>Copies CUDA runtime DLLs from the llama.cpp CUDA 12 build when a tool lacks them.</summary>
    Public Sub ShareCudaRuntime(toolDir As String)
        Try
            Dim llama = Path.Combine(AppPaths.EngineFolder, "cuda12")
            If Not Directory.Exists(llama) Then Return
            Dim exeDir = Path.GetDirectoryName(Directory.EnumerateFiles(toolDir, "*.exe", SearchOption.AllDirectories).FirstOrDefault())
            If exeDir Is Nothing Then Return
            For Each dll In Directory.GetFiles(llama, "*.dll").Where(Function(f) Regex.IsMatch(Path.GetFileName(f), "^(cudart|cublas|cublasLt)64_\d+\.dll$", RegexOptions.IgnoreCase))
                Dim dest = Path.Combine(exeDir, Path.GetFileName(dll))
                If Not File.Exists(dest) Then File.Copy(dll, dest)
            Next
        Catch
        End Try
    End Sub
End Module
