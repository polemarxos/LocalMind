Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Net.Http
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

''' <summary>Where a downloaded model file came from and which version of it this PC has.</summary>
Public Class ModelFileEntry
    ''' <summary>"huggingface" or "civitai".</summary>
    Public Property Source As String
    Public Property Repo As String
    Public Property Revision As String = "main"
    ''' <summary>The file's path inside the Hugging Face repo.</summary>
    Public Property RepoPath As String
    ''' <summary>The site's fingerprint of the file: SHA-256 (Git object id for small non-LFS files).</summary>
    Public Property Sha256 As String
    Public Property Size As Long
    Public Property CivitaiModelId As Long
    Public Property CivitaiVersionId As Long
    Public Property VersionName As String
    Public Property Downloaded As DateTime
    ''' <summary>An update the user chose to skip (its fingerprint or Civitai version), not offered again.</summary>
    Public Property SkipSha As String
    Public Property SkipVersionId As Long
    ''' <summary>A downloaded update that couldn't replace the file because it was in use: put in place at the next start.</summary>
    Public Property PendingFile As String
    Public Property PendingSha As String
End Class

''' <summary>An update found for a downloaded model file.</summary>
Public Class ModelUpdate
    Public Property RelPath As String
    Public Property Entry As ModelFileEntry
    ''' <summary>"replaced" (same file, new content) or "newer" (a newer Civitai version).</summary>
    Public Property Kind As String
    Public Property Title As String
    Public Property Current As String
    Public Property Available As String
    Public Property Size As Long
    Public Property NewSha As String
    Public Property NewVersion As Civitai.CivVersion
    Public Property CivModel As Civitai.CivModel
End Class

''' <summary>
''' 🔄 Data\model-files.json: for every downloaded model file, where it came from and the site's fingerprint of the
''' version downloaded (written when a download finishes). A weekly check compares them with Hugging Face (same file,
''' new content) and Civitai (newer versions); the user chooses what to update. Also keeps when each model was last
''' used, for 🧹 Disk space.
''' </summary>
Public Module ModelFiles

    Private Class Store
        Public Property Files As New Dictionary(Of String, ModelFileEntry)(StringComparer.OrdinalIgnoreCase)
        Public Property LastUsed As New Dictionary(Of String, DateTime)(StringComparer.OrdinalIgnoreCase)
    End Class

    Private ReadOnly _lock As New Object()
    Private _store As Store

    Private ReadOnly Property StoreFile As String
        Get
            Return Path.Combine(AppPaths.Roaming, "model-files.json")
        End Get
    End Property

    Private ReadOnly Property ModelsRoot As String
        Get
            Return AppCore.Settings.EffectiveModelsFolder
        End Get
    End Property

    Private Function LoadStore() As Store
        If _store IsNot Nothing Then Return _store
        Try
            If File.Exists(StoreFile) Then _store = JsonConvert.DeserializeObject(Of Store)(File.ReadAllText(StoreFile))
        Catch
        End Try
        If _store Is Nothing Then _store = New Store()
        ' (case-insensitive keys again after reading)
        _store.Files = New Dictionary(Of String, ModelFileEntry)(If(_store.Files, New Dictionary(Of String, ModelFileEntry)()), StringComparer.OrdinalIgnoreCase)
        _store.LastUsed = New Dictionary(Of String, DateTime)(If(_store.LastUsed, New Dictionary(Of String, DateTime)()), StringComparer.OrdinalIgnoreCase)
        Return _store
    End Function

    Private Sub SaveLocked()
        Try
            Directory.CreateDirectory(Path.GetDirectoryName(StoreFile))
            Dim tmp = StoreFile & ".tmp"
            File.WriteAllText(tmp, JsonConvert.SerializeObject(_store, Formatting.Indented))
            File.Move(tmp, StoreFile, True)
        Catch
        End Try
    End Sub

    ''' <summary>The file's path relative to the models folder, or Nothing when it is outside it.</summary>
    Public Function RelOf(fullPath As String) As String
        Try
            Dim r = Path.GetFullPath(ModelsRoot).TrimEnd(Path.DirectorySeparatorChar) & Path.DirectorySeparatorChar
            Dim f = Path.GetFullPath(fullPath)
            If Not f.StartsWith(r, StringComparison.OrdinalIgnoreCase) Then Return Nothing
            Return f.Substring(r.Length)
        Catch
            Return Nothing
        End Try
    End Function

    Public Function FileOf(rel As String) As String
        Return Path.Combine(ModelsRoot, rel)
    End Function

    '──────────────── recording ────────────────

    ''' <summary>
    ''' After a download finished: Hugging Face files are recorded from their address (repo, revision, path); the
    ''' fingerprint is read from the repo's file list in the background.
    ''' </summary>
    Public Sub RecordDownload(url As String, dest As String, Optional sha256 As String = Nothing)
        Try
            Dim rel = RelOf(dest)
            If rel Is Nothing OrElse Not File.Exists(dest) Then Return
            Dim m = Regex.Match(If(url, ""), "^https://huggingface\.co/(?<repo>[^/]+/[^/]+)/resolve/(?<rev>[^/]+)/(?<path>[^?#]+)", RegexOptions.IgnoreCase)
            If Not m.Success Then Return
            Dim e As New ModelFileEntry With {
                .Source = "huggingface", .Repo = m.Groups("repo").Value, .Revision = Uri.UnescapeDataString(m.Groups("rev").Value),
                .RepoPath = Uri.UnescapeDataString(m.Groups("path").Value), .Size = New FileInfo(dest).Length,
                .Sha256 = If(sha256, "").ToLowerInvariant(), .Downloaded = DateTime.Now}
            PutEntry(rel, e)
            If String.IsNullOrEmpty(e.Sha256) Then
                Dim unused = Task.Run(Async Function()
                                          Try
                                              Dim remote = Await RemoteFilesAsync(e.Repo, e.Revision, DirOf(e.RepoPath), CancellationToken.None)
                                              Dim rf As RemoteFile = Nothing
                                              If remote.TryGetValue(e.RepoPath, rf) AndAlso rf.Size = e.Size Then
                                                  e.Sha256 = rf.Oid
                                                  PutEntry(rel, e)
                                              End If
                                          Catch
                                          End Try
                                      End Function)
            End If
        Catch
        End Try
    End Sub

    ''' <summary>After a Civitai download finished: the model, the version and the file's SHA-256.</summary>
    Public Sub RecordCivitai(dest As String, modelId As Long, versionId As Long, versionName As String, sha256 As String)
        Try
            Dim rel = RelOf(dest)
            If rel Is Nothing OrElse Not File.Exists(dest) Then Return
            PutEntry(rel, New ModelFileEntry With {
                .Source = "civitai", .CivitaiModelId = modelId, .CivitaiVersionId = versionId, .VersionName = versionName,
                .Sha256 = If(sha256, "").ToLowerInvariant(), .Size = New FileInfo(dest).Length, .Downloaded = DateTime.Now})
        Catch
        End Try
    End Sub

    Private Sub PutEntry(rel As String, e As ModelFileEntry)
        SyncLock _lock
            Dim s = LoadStore()
            Dim old As ModelFileEntry = Nothing
            ' (a skipped update stays skipped when the same file is recorded again)
            If s.Files.TryGetValue(rel, old) AndAlso old IsNot e Then
                e.SkipSha = If(e.SkipSha, old.SkipSha)
                If e.SkipVersionId = 0 Then e.SkipVersionId = old.SkipVersionId
            End If
            s.Files(rel) = e
            SaveLocked()
        End SyncLock
    End Sub

    Public Sub ForgetFile(fullPath As String)
        Dim rel = RelOf(fullPath)
        If rel Is Nothing Then Return
        SyncLock _lock
            If LoadStore().Files.Remove(rel) Then SaveLocked()
        End SyncLock
    End Sub

    Public Function AllEntries() As List(Of KeyValuePair(Of String, ModelFileEntry))
        SyncLock _lock
            Return LoadStore().Files.ToList()
        End SyncLock
    End Function

    '──────────────── last used ────────────────

    ''' <summary>Notes that a model was used now ("llm:file", "media:recipe id", "audio:id", "lora:name").</summary>
    Public Sub MarkUsed(key As String)
        If String.IsNullOrEmpty(key) Then Return
        SyncLock _lock
            Dim s = LoadStore()
            Dim prev As DateTime
            ' (written at most once an hour per model)
            If s.LastUsed.TryGetValue(key, prev) AndAlso (DateTime.Now - prev).TotalHours < 1 Then Return
            s.LastUsed(key) = DateTime.Now
            SaveLocked()
        End SyncLock
    End Sub

    Public Function LastUsedAt(key As String) As DateTime?
        SyncLock _lock
            Dim d As DateTime
            If LoadStore().LastUsed.TryGetValue(key, d) Then Return d
        End SyncLock
        Return Nothing
    End Function

    '──────────────── at start ────────────────

    ''' <summary>
    ''' At every start, before any model loads: updates that waited because their file was in use are put in place,
    ''' and entries of files that were deleted are dropped.
    ''' </summary>
    Public Function ApplyPendingAndTidy() As List(Of String)
        Dim done As New List(Of String)()
        SyncLock _lock
            Dim s = LoadStore()
            Dim changed = False
            For Each kv In s.Files.ToList()
                Dim full = FileOf(kv.Key)
                Dim e = kv.Value
                If Not String.IsNullOrEmpty(e.PendingFile) Then
                    Try
                        If File.Exists(e.PendingFile) Then
                            If File.Exists(full) Then File.Delete(full)
                            File.Move(e.PendingFile, full)
                            e.Sha256 = e.PendingSha
                            e.Size = New FileInfo(full).Length
                            e.Downloaded = DateTime.Now
                            done.Add(Path.GetFileName(full))
                        End If
                        e.PendingFile = Nothing
                        e.PendingSha = Nothing
                        changed = True
                    Catch
                    End Try
                End If
                If Not File.Exists(full) AndAlso String.IsNullOrEmpty(e.PendingFile) Then
                    s.Files.Remove(kv.Key)
                    changed = True
                End If
            Next
            If changed Then SaveLocked()
        End SyncLock
        Return done
    End Function

    '──────────────── the check ────────────────

    Private Class RemoteFile
        Public Property Size As Long
        Public Property Oid As String
    End Class

    Private ReadOnly _http As New HttpClient() With {.Timeout = TimeSpan.FromSeconds(60)}

    Private Function DirOf(repoPath As String) As String
        Dim i = repoPath.LastIndexOf("/"c)
        Return If(i > 0, repoPath.Substring(0, i), "")
    End Function

    ''' <summary>The files of one folder of a Hugging Face repo: path → size and fingerprint.</summary>
    Private Async Function RemoteFilesAsync(repo As String, rev As String, dir As String, ct As CancellationToken) As Task(Of Dictionary(Of String, RemoteFile))
        Dim url = $"https://huggingface.co/api/models/{repo}/tree/{Uri.EscapeDataString(If(rev, "main"))}" & If(dir = "", "", "/" & String.Join("/", dir.Split("/"c).Select(AddressOf Uri.EscapeDataString)))
        Dim result As New Dictionary(Of String, RemoteFile)(StringComparer.Ordinal)
        Using req As New HttpRequestMessage(HttpMethod.Get, url)
            If Not String.IsNullOrWhiteSpace(AppCore.Settings.HuggingFaceToken) Then
                req.Headers.Authorization = New Net.Http.Headers.AuthenticationHeaderValue("Bearer", AppCore.Settings.HuggingFaceToken.Trim())
            End If
            Using resp = Await _http.SendAsync(req, ct)
                If Not resp.IsSuccessStatusCode Then Return result
                For Each f In JArray.Parse(Await resp.Content.ReadAsStringAsync(ct))
                    If f.Value(Of String)("type") <> "file" Then Continue For
                    Dim lfs = TryCast(f("lfs"), JObject)
                    result(f.Value(Of String)("path")) = New RemoteFile With {
                        .Size = If(lfs IsNot Nothing, lfs.Value(Of Long)("size"), f.Value(Of Long)("size")),
                        .Oid = If(lfs IsNot Nothing, lfs.Value(Of String)("oid"), f.Value(Of String)("oid"))}
                Next
            End Using
        End Using
        Return result
    End Function

    ''' <summary>
    ''' Compares every recorded file with its site. Hugging Face: same file, other fingerprint (or, for a file
    ''' recorded without one, another size). Civitai: a newer version of the model. Skipped versions aren't offered.
    ''' </summary>
    Public Async Function CheckAsync(progress As Action(Of String), ct As CancellationToken) As Task(Of List(Of ModelUpdate))
        Dim found As New List(Of ModelUpdate)()
        Dim all = AllEntries().Where(Function(kv) File.Exists(FileOf(kv.Key)) AndAlso String.IsNullOrEmpty(kv.Value.PendingFile)).ToList()

        ' Hugging Face: one file list per repo folder
        For Each grp In all.Where(Function(kv) kv.Value.Source = "huggingface").GroupBy(Function(kv) kv.Value.Repo & "|" & kv.Value.Revision & "|" & DirOf(kv.Value.RepoPath))
            ct.ThrowIfCancellationRequested()
            Dim first = grp.First().Value
            progress?.Invoke(first.Repo)
            Dim remote As Dictionary(Of String, RemoteFile)
            Try
                remote = Await RemoteFilesAsync(first.Repo, first.Revision, DirOf(first.RepoPath), ct)
            Catch ex As OperationCanceledException
                Throw
            Catch
                Continue For
            End Try
            For Each kv In grp
                Dim e = kv.Value
                Dim rf As RemoteFile = Nothing
                If Not remote.TryGetValue(e.RepoPath, rf) OrElse String.IsNullOrEmpty(rf.Oid) Then Continue For
                Dim localSize = New FileInfo(FileOf(kv.Key)).Length
                If String.IsNullOrEmpty(e.Sha256) Then
                    ' (recorded without a fingerprint: the same size means the same file — its fingerprint is noted now)
                    If rf.Size = localSize Then
                        e.Sha256 = rf.Oid
                        PutEntry(kv.Key, e)
                        Continue For
                    End If
                ElseIf String.Equals(e.Sha256, rf.Oid, StringComparison.OrdinalIgnoreCase) Then
                    Continue For
                End If
                If String.Equals(e.SkipSha, rf.Oid, StringComparison.OrdinalIgnoreCase) Then Continue For
                found.Add(New ModelUpdate With {
                    .RelPath = kv.Key, .Entry = e, .Kind = "replaced", .Title = Path.GetFileName(kv.Key),
                    .Current = String.Format(Localizer.T("downloaded {0}"), If(e.Downloaded = DateTime.MinValue, "?", e.Downloaded.ToString("d"))),
                    .Available = String.Format(Localizer.T("updated on Hugging Face ({0})"), e.Repo),
                    .Size = rf.Size, .NewSha = rf.Oid})
            Next
        Next

        ' Civitai: the model's versions (newest first)
        For Each grp In all.Where(Function(kv) kv.Value.Source = "civitai" AndAlso kv.Value.CivitaiVersionId > 0).GroupBy(Function(kv) kv.Value.CivitaiModelId)
            ct.ThrowIfCancellationRequested()
            Try
                Dim modelId = grp.Key
                If modelId <= 0 Then
                    Dim cv = Await Civitai.GetVersionAsync(grp.First().Value.CivitaiVersionId, ct)
                    If cv.Model Is Nothing Then Continue For
                    modelId = cv.Model.Id
                    For Each kv In grp
                        kv.Value.CivitaiModelId = modelId
                        PutEntry(kv.Key, kv.Value)
                    Next
                End If
                progress?.Invoke("Civitai #" & modelId)
                Dim res = Await Civitai.SearchAsync("", True, Nothing, True, Nothing, Nothing, ct, {modelId})
                Dim m = res.Items.FirstOrDefault()
                If m Is Nothing OrElse m.Versions.Count = 0 Then Continue For
                For Each kv In grp
                    Dim e = kv.Value
                    Dim mine = m.Versions.FindIndex(Function(v) v.Id = e.CivitaiVersionId)
                    ' (only versions listed before this one are newer; a version LocalMind can't run is not offered)
                    If mine <= 0 Then Continue For
                    Dim newer = m.Versions.Take(mine).FirstOrDefault(Function(v) v.BestFile() IsNot Nothing AndAlso
                                                                                  (m.IsLora OrElse Civitai.GroupFor(v.BaseModel).Template IsNot Nothing))
                    If newer Is Nothing OrElse newer.Id = e.SkipVersionId Then Continue For
                    ' (the same kind of model: a LoRA version for a LoRA, the same base model)
                    If Not String.Equals(newer.BaseModel, m.Versions(mine).BaseModel, StringComparison.OrdinalIgnoreCase) Then Continue For
                    found.Add(New ModelUpdate With {
                        .RelPath = kv.Key, .Entry = e, .Kind = "newer", .Title = m.Name,
                        .Current = If(e.VersionName, m.Versions(mine).Name), .Available = newer.Name,
                        .Size = newer.BestFile().SizeBytes, .NewVersion = newer, .CivModel = m})
                Next
            Catch ex As OperationCanceledException
                Throw
            Catch
            End Try
        Next
        Return found
    End Function

    '──────────────── updating ────────────────

    ''' <summary>The update is not offered again.</summary>
    Public Sub SkipUpdate(u As ModelUpdate)
        If u.Kind = "replaced" Then u.Entry.SkipSha = u.NewSha Else u.Entry.SkipVersionId = u.NewVersion.Id
        PutEntry(u.RelPath, u.Entry)
    End Sub

    ''' <summary>
    ''' Downloads the update, checks it, and only then removes the old file. A file in use (a loaded chat model) is
    ''' replaced at the next start. Returns a line for the user.
    ''' </summary>
    Public Async Function ApplyAsync(u As ModelUpdate, progress As Action(Of Integer, String), ct As CancellationToken) As Task(Of String)
        Dim full = FileOf(u.RelPath)
        If u.Kind = "replaced" Then
            Dim e = u.Entry
            Dim tmp = full & ".update"
            Dim url = $"https://huggingface.co/{e.Repo}/resolve/{Uri.EscapeDataString(e.Revision)}/{String.Join("/", e.RepoPath.Split("/"c).Select(AddressOf Uri.EscapeDataString))}"
            Await AppCore.Downloads.RunAsync(Path.GetFileName(full) & " (update)", "Update", "update:" & u.RelPath,
                Async Function(p, c)
                    Await Downloader.DownloadFileAsync(url, tmp, AppCore.Settings.HuggingFaceToken,
                        Sub(done, total, speed) p?.Invoke(CInt(done * 100 \ Math.Max(1L, If(total > 0, total, u.Size))),
                            $"{Path.GetFileName(full)}  {Downloader.FormatBytes(done)} / {Downloader.FormatBytes(If(total > 0, total, u.Size))}  ·  {Downloader.FormatBytes(CLng(speed))}/s"),
                        c, u.Size)
                End Function, ct)
            ' (checked against the site's fingerprint when it is a SHA-256)
            If u.NewSha IsNot Nothing AndAlso u.NewSha.Length = 64 Then
                progress?.Invoke(100, Localizer.T("Checking the download…"))
                Dim h = Await Downloader.Sha256Async(tmp, ct)
                If Not h.Equals(u.NewSha, StringComparison.OrdinalIgnoreCase) Then
                    Try : File.Delete(tmp) : Catch : End Try
                    Throw New Exception(Localizer.T("The downloaded update doesn't match Hugging Face's fingerprint, so it was thrown away. The old file is kept."))
                End If
            End If
            Try
                File.Move(tmp, full, True)
                e.Sha256 = u.NewSha
                e.Size = New FileInfo(full).Length
                e.Downloaded = DateTime.Now
                PutEntry(u.RelPath, e)
                Return String.Format(Localizer.T("{0} is updated."), Path.GetFileName(full))
            Catch ex As IOException
                ' (in use: put in place at the next start)
                e.PendingFile = tmp
                e.PendingSha = u.NewSha
                PutEntry(u.RelPath, e)
                Return String.Format(Localizer.T("{0} is downloaded and replaces the old file the next time LocalMind starts (the old one is in use)."), Path.GetFileName(full))
            End Try
        End If

        ' a newer Civitai version: installed like the old one, then the old one goes and profiles move to it
        Dim m = u.CivModel, v = u.NewVersion
        If m.IsLora Then
            Dim oldName = Path.GetFileNameWithoutExtension(full)
            Dim old = LoraLibrary.All().FirstOrDefault(Function(x) x.Name.Equals(oldName, StringComparison.OrdinalIgnoreCase))
            Dim nl = Await Civitai.InstallLoraAsync(m, v, progress, ct)
            If nl Is Nothing Then Throw New Exception(Localizer.T("The new version was downloaded but LocalMind couldn't add it to your LoRAs."))
            If old IsNot Nothing AndAlso Not old.Name.Equals(nl.Name, StringComparison.OrdinalIgnoreCase) Then
                nl.Weight = old.Weight
                nl.Enabled = old.Enabled
                LoraLibrary.Save()
                Dim profiles = ProfileLibrary.All()
                For Each p In profiles
                    For Each pl In p.Loras.Where(Function(x) x.Name.Equals(old.Name, StringComparison.OrdinalIgnoreCase))
                        pl.Name = nl.Name
                    Next
                Next
                ProfileLibrary.Save(profiles)
                LoraLibrary.Delete(old)
                ForgetFile(full)
            End If
            Return String.Format(Localizer.T("{0} is updated to {1}."), m.Name, v.Name)
        End If
        Dim oldFile = Path.GetFileName(full)
        Dim um = MediaStudio.LoadUserModels().FirstOrDefault(Function(x) String.Equals(x.File, oldFile, StringComparison.OrdinalIgnoreCase))
        Dim nm = Await Civitai.InstallCheckpointAsync(m, v, progress, ct, modelId:=um?.Id)
        If Not String.Equals(nm.File, oldFile, StringComparison.OrdinalIgnoreCase) Then
            ' (the same model id, so profiles keep using it; the old file's entry and file go)
            Dim list = MediaStudio.LoadUserModels()
            list.RemoveAll(Function(x) String.Equals(x.File, oldFile, StringComparison.OrdinalIgnoreCase))
            MediaStudio.SaveUserModels(list)
            Try : File.Delete(full) : Catch : End Try
            ForgetFile(full)
        End If
        Return String.Format(Localizer.T("{0} is updated to {1}."), m.Name, v.Name)
    End Function
End Module
