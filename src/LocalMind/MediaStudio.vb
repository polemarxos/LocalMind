Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Reflection
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks
Imports Newtonsoft.Json

'════════════════════════════════════════════════════════════════════
'  Image & video generation with stable-diffusion.cpp (GGUF + INT8 ConvRot)
'════════════════════════════════════════════════════════════════════

Public Class MediaFile
    <JsonProperty("repo")> Public Property Repo As String
    <JsonProperty("path")> Public Property Path As String
    <JsonProperty("size")> Public Property Size As Long
End Class

Public Class MediaPart
    Inherits MediaFile
    <JsonProperty("role")> Public Property Role As String     ' vae | llm | llm_vision | t5xxl | clip_l | audio-vae | embeddings-connectors
    ''' <summary>Only needed for editing (e.g. the vision part of the text encoder); downloaded on first edit.</summary>
    <JsonProperty("edit")> Public Property Edit As Boolean
    ''' <summary>Only needed for pose / layout / outline control (a ControlNet); downloaded on first use.</summary>
    <JsonProperty("control")> Public Property Control As Boolean
End Class

''' <summary>A LoRA file stored in Models\Loras under a fixed name (e.g. a Lightning speed LoRA).</summary>
Public Class MediaLora
    Inherits MediaFile
    <JsonProperty("name")> Public Property Name As String
    <JsonProperty("high")> Public Property High As Boolean     ' applies to the high-noise expert (Wan 2.2 A14B)
    <JsonProperty("weight")> Public Property Weight As Double = 1.0
End Class

''' <summary>Turbo / Lightning mode: a distillation LoRA with its own steps and CFG.</summary>
Public Class MediaSpeed
    <JsonProperty("label")> Public Property Label As String
    <JsonProperty("steps")> Public Property Steps As Integer
    <JsonProperty("highSteps")> Public Property HighSteps As Integer
    <JsonProperty("cfg")> Public Property Cfg As Double
    <JsonProperty("extra")> Public Property Extra As String
    <JsonProperty("loras")> Public Property Loras As New List(Of MediaLora)()
End Class

Public Class MediaVariant
    Inherits MediaFile
    <JsonProperty("label")> Public Property Label As String
    <JsonProperty("format")> Public Property Format As String ' gguf | convrot | checkpoint | safetensors
    <JsonProperty("high")> Public Property High As MediaFile  ' Wan 2.2 A14B high-noise expert
    <JsonProperty("size_total")> Public Property SizeTotal As Long

    <JsonIgnore> Public ReadOnly Property Total As Long
        Get
            Return If(SizeTotal > 0, SizeTotal, Size)
        End Get
    End Property

    ''' <summary>Largest single block loaded on the GPU at once (experts run one after another).</summary>
    <JsonIgnore> Public ReadOnly Property Peak As Long
        Get
            Return Math.Max(Size, If(High?.Size, 0L))
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return $"{Label}  ({Downloader.FormatBytes(Total)})"
    End Function
End Class

Public Class MediaRecipe
    <JsonProperty("id")> Public Property Id As String
    <JsonProperty("name")> Public Property Name As String
    <JsonProperty("kind")> Public Property Kind As String       ' image | video
    <JsonProperty("family")> Public Property Family As String
    <JsonProperty("about")> Public Property About As String
    <JsonProperty("steps")> Public Property Steps As Integer
    <JsonProperty("highSteps")> Public Property HighSteps As Integer
    <JsonProperty("cfg")> Public Property Cfg As Double
    <JsonProperty("flowShift")> Public Property FlowShift As Double
    <JsonProperty("width")> Public Property Width As Integer
    <JsonProperty("height")> Public Property Height As Integer
    <JsonProperty("frames")> Public Property Frames As Integer
    <JsonProperty("negative")> Public Property Negative As String
    <JsonProperty("sampler")> Public Property Sampler As String
    <JsonProperty("input")> Public Property Input As String     ' none | optional | required
    ''' <summary>create, restyle, edit, combine, inpaint, animate, video-edit, upscale</summary>
    <JsonProperty("tasks")> Public Property Tasks As New List(Of String)()
    <JsonProperty("refs")> Public Property Refs As Integer       ' reference pictures for edit / combine
    <JsonProperty("extra")> Public Property Extra As String     ' extra sd-cli arguments
    <JsonProperty("fps")> Public Property Fps As Integer
    <JsonProperty("speed")> Public Property Speed As MediaSpeed
    ''' <summary>No content filter; listed under "🔓 Uncensored" and kept out of the default list.</summary>
    <JsonProperty("uncensored")> Public Property Uncensored As Boolean
    ''' <summary>Hugging Face downloads (popularity, for sorting).</summary>
    <JsonProperty("dl")> Public Property Downloads As Long
    ''' <summary>Where the model comes from (Hugging Face repo).</summary>
    <JsonProperty("repo")> Public Property Repo As String
    ''' <summary>A community model found on Hugging Face (settings copied from its family).</summary>
    <JsonProperty("auto")> Public Property Auto As Boolean
    ''' <summary>Text put in front of every prompt (e.g. Pony's quality tags).</summary>
    <JsonProperty("prefix")> Public Property Prefix As String
    ''' <summary>LoRAs that are part of the model (always downloaded and applied).</summary>
    <JsonProperty("loras")> Public Property Loras As New List(Of MediaLora)()
    <JsonProperty("variants")> Public Property Variants As New List(Of MediaVariant)()
    <JsonProperty("parts")> Public Property Parts As New List(Of MediaPart)()

    <JsonIgnore> Public ReadOnly Property IsVideo As Boolean
        Get
            Return Kind = "video"
        End Get
    End Property

    <JsonIgnore> Public ReadOnly Property IsUpscaler As Boolean
        Get
            Return Kind = "upscale"
        End Get
    End Property

    Public Function Can(task As String) As Boolean
        Return Tasks IsNot Nothing AndAlso Tasks.Contains(task)
    End Function

    Public Overrides Function ToString() As String
        Return Name
    End Function
End Class

Public Module MediaStudio

    Private _recipes As List(Of MediaRecipe)

    Private _catalogJson As String

    Public Function Recipes() As List(Of MediaRecipe)
        If _recipes Is Nothing Then
            If _catalogJson Is Nothing Then
                Using s = Assembly.GetExecutingAssembly().GetManifestResourceStream("media_catalog.json")
                    Using r As New StreamReader(s)
                        _catalogJson = r.ReadToEnd()
                    End Using
                End Using
            End If
            Dim all = JsonConvert.DeserializeObject(Of List(Of MediaRecipe))(_catalogJson)
            Dim list = all.Where(Function(x) ModelFamilies.MediaAllowed(x) OrElse InstalledVariant(x) IsNot Nothing).ToList()
            list.AddRange(UserRecipes(all))
            _recipes = list
        End If
        Return _recipes
    End Function

    '──────────────── your own checkpoints (e.g. from Civitai) ────────────────
    Public Class UserModel
        Public Property Id As String
        Public Property Name As String
        ''' <summary>Built-in recipe it is based on (supplies VAE, text encoder, settings).</summary>
        Public Property Template As String
        ''' <summary>File name inside Models\Images\civitai.</summary>
        Public Property File As String
        Public Property Size As Long
        ''' <summary>checkpoint (all-in-one, e.g. SD 1.5 / SDXL) or safetensors / gguf (diffusion model only).</summary>
        Public Property Format As String
        Public Property BaseModel As String
        Public Property Steps As Integer
        Public Property Cfg As Double
        Public Property Extra As String
        Public Property Source As String
        ''' <summary>Civitai model version it came from (so a setup or backup can download it again).</summary>
        Public Property VersionId As Long
    End Class

    Private ReadOnly Property UserModelsFile As String
        Get
            Return Path.Combine(AppPaths.Roaming, "user_models.json")
        End Get
    End Property

    Public ReadOnly Property UserModelFolder As String
        Get
            Dim d = Path.Combine(Folder, "civitai")
            Directory.CreateDirectory(d)
            Return d
        End Get
    End Property

    Public Function LoadUserModels() As List(Of UserModel)
        Try
            If File.Exists(UserModelsFile) Then Return If(JsonConvert.DeserializeObject(Of List(Of UserModel))(File.ReadAllText(UserModelsFile)), New List(Of UserModel)())
        Catch
        End Try
        Return New List(Of UserModel)()
    End Function

    Public Sub SaveUserModels(list As List(Of UserModel))
        File.WriteAllText(UserModelsFile, JsonConvert.SerializeObject(list, Formatting.Indented))
        _recipes = Nothing          ' rebuild the model list with the change
    End Sub

    Public Sub AddUserModel(m As UserModel)
        Dim list = LoadUserModels()
        list.RemoveAll(Function(x) x.File.Equals(m.File, StringComparison.OrdinalIgnoreCase))
        If String.IsNullOrEmpty(m.Id) Then m.Id = "user-" & Guid.NewGuid().ToString("N").Substring(0, 8)
        list.Add(m)
        SaveUserModels(list)
    End Sub

    ''' <summary>Each of your checkpoints becomes a model in the studio, built from its family's recipe.</summary>
    Private Function UserRecipes(catalog As List(Of MediaRecipe)) As List(Of MediaRecipe)
        Dim result As New List(Of MediaRecipe)()
        For Each u In LoadUserModels()
            Dim t = catalog.FirstOrDefault(Function(x) x.Id = u.Template)
            If t Is Nothing Then Continue For
            Dim r = JsonConvert.DeserializeObject(Of MediaRecipe)(JsonConvert.SerializeObject(t))
            r.Id = u.Id
            r.Name = "⭐ " & u.Name
            r.About = Localizer.T("Your model") & $" ({u.BaseModel}" & If(String.IsNullOrEmpty(u.Source), "", ", " & u.Source) & "). " &
                      Localizer.T("Uses the VAE and text encoder of") & " " & t.Name & "."
            If u.Steps > 0 Then r.Steps = u.Steps
            If u.Cfg > 0 Then r.Cfg = u.Cfg
            If u.Extra IsNot Nothing Then r.Extra = u.Extra
            r.Variants = New List(Of MediaVariant) From {
                New MediaVariant With {.Label = If(u.Format = "checkpoint", "Checkpoint", "Model"), .Format = u.Format, .Repo = "local", .Path = u.File, .Size = u.Size}}
            ' An all-in-one checkpoint brings its own text encoder; keep only a separate VAE if the template has one.
            If u.Format = "checkpoint" Then r.Parts = r.Parts.Where(Function(p) p.Role = "vae" OrElse p.Control).ToList()
            result.Add(r)
        Next
        Return result
    End Function

    '──────────────── files on disk ────────────────
    Public ReadOnly Property Folder As String
        Get
            Dim d = Path.Combine(AppCore.Library.Folder, "Images")
            Directory.CreateDirectory(d)
            Return d
        End Get
    End Property

    Public ReadOnly Property OutputFolder As String
        Get
            Dim d = If(AppPaths.IsPortable, Path.Combine(AppPaths.AppDir, "Outputs"),
                       Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "LocalMind"))
            Directory.CreateDirectory(d)
            Return d
        End Get
    End Property

    Public Function LocalPath(f As MediaFile) As String
        If f.Repo = "local" Then Return Path.Combine(UserModelFolder, f.Path)
        Dim l = TryCast(f, MediaLora)
        If l IsNot Nothing Then Return Path.Combine(LoraLibrary.Folder, l.Name & Path.GetExtension(l.Path))
        Return Path.Combine(Folder, f.Repo.Replace("/", "__"), IO.Path.GetFileName(f.Path))
    End Function

    ''' <summary>
    ''' A file may already be on disk under an older folder name (Hugging Face renames repos, e.g.
    ''' Wan_2.1_ComfyUI_repackaged → Wan-2.1). Find it by name and size and move it, instead of downloading it again.
    ''' </summary>
    Private _fileIndex As Dictionary(Of String, List(Of String))
    Private _fileIndexTime As DateTime
    Private ReadOnly _fileIndexLock As New Object()

    ''' <summary>Files under a folder by name (rebuilt at most every few seconds).</summary>
    Private Function FilesNamed(root As String, name As String) As List(Of String)
        SyncLock _fileIndexLock
            If _fileIndex Is Nothing OrElse (DateTime.Now - _fileIndexTime).TotalSeconds > 5 Then
                _fileIndex = New Dictionary(Of String, List(Of String))(StringComparer.OrdinalIgnoreCase)
                For Each scanDir In {Folder, LoraLibrary.Folder}.Distinct()
                    If Not Directory.Exists(scanDir) Then Continue For
                    For Each f In Directory.EnumerateFiles(scanDir, "*", SearchOption.AllDirectories)
                        Dim n = Path.GetFileName(f)
                        Dim l As List(Of String) = Nothing
                        If Not _fileIndex.TryGetValue(n, l) Then
                            l = New List(Of String)
                            _fileIndex(n) = l
                        End If
                        l.Add(f)
                    Next
                Next
                _fileIndexTime = DateTime.Now
            End If
            Dim hit As List(Of String) = Nothing
            If Not _fileIndex.TryGetValue(name, hit) Then Return New List(Of String)
            Return hit.Where(Function(x) x.StartsWith(root, StringComparison.OrdinalIgnoreCase)).ToList()
        End SyncLock
    End Function

    Private Sub Relocate(f As MediaFile, target As String)
        Try
            Dim name = Path.GetFileName(target)
            Dim root = If(TypeOf f Is MediaLora, LoraLibrary.Folder, Folder)
            If Not Directory.Exists(root) Then Return
            For Each c In FilesNamed(root, name)
                If Not File.Exists(c) Then Continue For
                If c.Equals(target, StringComparison.OrdinalIgnoreCase) Then Continue For
                If f.Size > 0 AndAlso ConvRotFix.OriginalLength(c) <> f.Size Then Continue For
                Directory.CreateDirectory(Path.GetDirectoryName(target))
                File.Move(c, target)
                If File.Exists(ConvRotFix.MarkerPath(c)) Then File.Move(ConvRotFix.MarkerPath(c), ConvRotFix.MarkerPath(target), True)
                Return
            Next
        Catch
        End Try
    End Sub

    Public Function SpeedReady(r As MediaRecipe) As Boolean
        Return r.Speed IsNot Nothing AndAlso r.Speed.Loras.All(AddressOf IsPresent)
    End Function

    Public Function IsPresent(f As MediaFile) As Boolean
        Dim p = LocalPath(f)
        If Not File.Exists(p) Then Relocate(f, p)
        Return File.Exists(p) AndAlso (f.Size <= 0 OrElse ConvRotFix.OriginalLength(p) = f.Size)
    End Function

    Public Function FilesFor(r As MediaRecipe, v As MediaVariant, Optional forEdit As Boolean = False, Optional withSpeed As Boolean = False) As List(Of MediaFile)
        Dim l As New List(Of MediaFile) From {v}
        If v.High IsNot Nothing Then l.Add(v.High)
        l.AddRange(r.Parts.Where(Function(p) (forEdit OrElse Not p.Edit) AndAlso Not p.Control))
        If r.Loras IsNot Nothing Then l.AddRange(r.Loras)
        If withSpeed AndAlso r.Speed IsNot Nothing Then l.AddRange(r.Speed.Loras)
        Return l
    End Function

    Public Function IsInstalled(r As MediaRecipe, v As MediaVariant) As Boolean
        Return FilesFor(r, v).All(AddressOf IsPresent)
    End Function

    ''' <summary>Gives flattened tensors of ComfyUI-made GGUF files their real shape (see GgufFix).</summary>
    Public Sub RepairGguf(r As MediaRecipe, v As MediaVariant)
        For Each f In FilesFor(r, v, True, True).Where(Function(x) x IsNot Nothing AndAlso x.Path.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase))
            Try
                GgufFix.EnsurePatched(LocalPath(f))
            Catch ex As IOException
                ' (in use or unreadable: the engine reports what is wrong)
            End Try
        Next
    End Sub

    ''' <summary>The downloaded variant, or one whose main model file is downloaded (its smaller parts are fetched when it is used).</summary>
    Public Function UsableVariant(r As MediaRecipe) As MediaVariant
        Dim v = InstalledVariant(r)
        If v IsNot Nothing Then Return v
        Return r.Variants.Where(Function(x) IsPresent(x) AndAlso (x.High Is Nothing OrElse IsPresent(x.High))).OrderByDescending(Function(x) x.Total).FirstOrDefault()
    End Function

    Public Function InstalledVariant(r As MediaRecipe) As MediaVariant
        Return r.Variants.Where(Function(v) IsInstalled(r, v)).OrderByDescending(Function(v) v.Total).FirstOrDefault()
    End Function

    Public Function BytesToDownload(r As MediaRecipe, v As MediaVariant, Optional withSpeed As Boolean = False) As Long
        Return FilesFor(r, v, False, withSpeed).Where(Function(f) Not IsPresent(f)).Sum(Function(f) f.Size)
    End Function

    Private ReadOnly _gates As New System.Collections.Concurrent.ConcurrentDictionary(Of String, SemaphoreSlim)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>One download at a time per file (two models that share a part never write it together).</summary>
    Friend Function FileGate(path As String) As SemaphoreSlim
        Return _gates.GetOrAdd(path, Function(k) New SemaphoreSlim(1, 1))
    End Function

    ''' <summary>Downloads a model (and the parts it needs) through the one download list (Models → Downloads).</summary>
    Public Async Function DownloadAsync(r As MediaRecipe, v As MediaVariant, progress As Action(Of Integer, String), ct As CancellationToken,
                                        Optional forEdit As Boolean = False, Optional withSpeed As Boolean = False) As Task
        If FilesFor(r, v, forEdit, withSpeed).All(AddressOf IsPresent) Then
            Await DownloadCoreAsync(r, v, Nothing, ct, forEdit, withSpeed)       ' (only the small repairs)
            Return
        End If
        progress?.Invoke(0, Localizer.T("Downloading — see Models → Downloads"))
        Await AppCore.Downloads.RunAsync(r.Name & " · " & v.Label, If(r.IsVideo, "Video", "Picture"),
                                         $"media:{r.Id}:{v.Label}:{forEdit}:{withSpeed}",
                                         Function(p, c) DownloadCoreAsync(r, v, p, c, forEdit, withSpeed), ct)
    End Function

    Private Async Function DownloadCoreAsync(r As MediaRecipe, v As MediaVariant, progress As Action(Of Integer, String), ct As CancellationToken,
                                             Optional forEdit As Boolean = False, Optional withSpeed As Boolean = False) As Task
        Dim todo = FilesFor(r, v, forEdit, withSpeed).Where(Function(f) Not IsPresent(f)).ToList()
        Dim total = Math.Max(1L, todo.Sum(Function(f) f.Size))
        Dim before As Long = 0
        For Each f In todo
            Dim url = $"https://huggingface.co/{f.Repo}/resolve/main/" & String.Join("/", f.Path.Split("/"c).Select(AddressOf Uri.EscapeDataString))
            Dim b = before
            ' Several models can download at the same time; a shared part (VAE, text encoder) is fetched once.
            Dim gate = FileGate(LocalPath(f))
            Await gate.WaitAsync(ct)
            Try
                If Not IsPresent(f) Then
                    Await Downloader.DownloadFileAsync(url, LocalPath(f), AppCore.Settings.HuggingFaceToken,
                        Sub(done, size, speed) progress?.Invoke(CInt((b + done) * 100 \ total),
                            $"{IO.Path.GetFileName(f.Path)}  {Downloader.FormatBytes(b + done)} / {Downloader.FormatBytes(total)}  ·  {Downloader.FormatBytes(CLng(speed))}/s"),
                        ct, f.Size)
                End If
            Finally
                gate.Release()
            End Try
            before += f.Size
        Next
        If v.Format = "convrot" Then
            For Each f In {CType(v, MediaFile), v.High}.Where(Function(x) x IsNot Nothing)
                ConvRotFix.EnsurePatched(LocalPath(f))
            Next
        End If
        RepairGguf(r, v)
        progress?.Invoke(100, "Ready")
    End Function

    ''' <summary>Deletes the downloaded variant (shared parts used by another installed model are kept).</summary>
    ''' <summary>The files deleting this model would remove (the ones no other downloaded model needs), that exist.</summary>
    Public Function FilesOnlyFor(r As MediaRecipe, v As MediaVariant) As List(Of String)
        Dim keep As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim myMain = LocalPath(v)
        For Each x In Recipes()
            For Each y In x.Variants
                If x Is r AndAlso y Is v Then Continue For
                Dim complete = IsInstalled(x, y)
                If complete OrElse (IsPresent(y) AndAlso (y.High Is Nothing OrElse IsPresent(y.High)) AndAlso
                                    Not String.Equals(LocalPath(y), myMain, StringComparison.OrdinalIgnoreCase)) Then
                    For Each f In FilesFor(x, y, True, True)
                        keep.Add(LocalPath(f))
                    Next
                End If
            Next
        Next
        Dim mine = FilesFor(r, v, True, True)
        If r.Parts IsNot Nothing Then mine.AddRange(r.Parts.Where(Function(p) p IsNot Nothing))
        Return mine.Select(Function(f) LocalPath(f)).Distinct(StringComparer.OrdinalIgnoreCase).
                    Where(Function(p) Not keep.Contains(p) AndAlso File.Exists(p)).ToList()
    End Function

    Public Sub DeleteVariant(r As MediaRecipe, v As MediaVariant)
        ' Files every other downloaded model still needs (complete ones, and ones whose main file is there).
        Dim keep As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim myMain = LocalPath(v)
        For Each x In Recipes()
            For Each y In x.Variants
                If x Is r AndAlso y Is v Then Continue For
                ' a complete model keeps all its files; one that only has its main file keeps them unless that main
                ' file is the one being deleted (then it is the same download, listed once in Installed)
                Dim complete = IsInstalled(x, y)
                If complete OrElse (IsPresent(y) AndAlso (y.High Is Nothing OrElse IsPresent(y.High)) AndAlso
                                    Not String.Equals(LocalPath(y), myMain, StringComparison.OrdinalIgnoreCase)) Then
                    For Each f In FilesFor(x, y, True, True)
                        keep.Add(LocalPath(f))
                    Next
                End If
            Next
        Next
        ' the model file, its VAE / text encoder / speed and built-in LoRAs / ControlNets — when nothing else uses them
        Dim mine = FilesFor(r, v, True, True)
        If r.Parts IsNot Nothing Then mine.AddRange(r.Parts.Where(Function(p) p IsNot Nothing))
        Dim folders As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each f In mine.Distinct()
            Dim p = LocalPath(f)
            If keep.Contains(p) Then Continue For
            For Each extra In {p, p & ".part", ConvRotFix.MarkerPath(p)}
                Try
                    If File.Exists(extra) Then File.Delete(extra)
                Catch
                End Try
            Next
            folders.Add(Path.GetDirectoryName(p))
        Next
        ' folders left empty go too (never the shared ones themselves)
        For Each d In folders
            Try
                If Directory.Exists(d) AndAlso Not Directory.EnumerateFileSystemEntries(d).Any() AndAlso
                   Not String.Equals(d.TrimEnd("\"c, "/"c), Folder.TrimEnd("\"c, "/"c), StringComparison.OrdinalIgnoreCase) AndAlso
                   Not String.Equals(d.TrimEnd("\"c, "/"c), UserModelFolder.TrimEnd("\"c, "/"c), StringComparison.OrdinalIgnoreCase) AndAlso
                   Not String.Equals(d.TrimEnd("\"c, "/"c), LoraLibrary.Folder.TrimEnd("\"c, "/"c), StringComparison.OrdinalIgnoreCase) Then
                    Directory.Delete(d)
                End If
            Catch
            End Try
        Next
        If r.Id.StartsWith("user-") Then
            Dim list = LoadUserModels()
            list.RemoveAll(Function(x) x.Id = r.Id)
            SaveUserModels(list)
        End If
    End Sub

    '──────────────── fit to this PC ────────────────
    Private Function Overhead(r As MediaRecipe) As Long
        If r.IsUpscaler Then Return 512L * 1024 * 1024
        Return CLng(If(r.IsVideo, 5.0, 2.5) * 1024 * 1024 * 1024)
    End Function

    ''' <summary>
    ''' Rough memory needs: graphics memory for full speed, and system RAM (parts that do not fit on the GPU
    ''' wait in RAM, and every file passes through RAM while it loads).
    ''' </summary>
    Public Function Requirement(r As MediaRecipe, v As MediaVariant, hw As HardwareInfo) As (VramGB As Double, RamGB As Double)
        Dim gb = 1024.0 * 1024 * 1024
        Dim files = FilesFor(r, v)
        Dim all = files.Sum(Function(f) f.Size)
        Dim vram = (v.Peak + Overhead(r)) / gb
        Dim onGpu = hw.VramBytes > 0 AndAlso all <= hw.VramBytes * 0.85
        Dim ram = If(onGpu, files.Max(Function(f) f.Size) / gb + 2, all / gb + 2 - If(hw.VramBytes > 0, Math.Min(all, hw.VramBytes * 0.5) / gb, 0))
        Return (Math.Round(vram, 1), Math.Round(Math.Max(2, ram), 1))
    End Function

    ''' <summary>One line for the UI: "Needs ≈ 9 GB graphics memory + 12 GB RAM · this PC: 8 + 32".</summary>
    Public Function RequirementText(r As MediaRecipe, v As MediaVariant, hw As HardwareInfo) As String
        Dim q = Requirement(r, v, hw)
        Dim fit = MediaStudio.Fit(r, v, hw)
        Dim mark = If(fit = FitLevel.Fits, "✔", If(fit = FitLevel.PartialOffload, "⚠", "✖"))
        Return $"{mark} {Localizer.T("Needs about")} {q.VramGB:0.#} GB {Localizer.T("graphics memory")} + {q.RamGB:0.#} GB RAM  ·  " &
               $"{Localizer.T("this PC")}: {hw.VramGB:0.#} + {hw.RamBytes / (1024.0 * 1024 * 1024):0} GB"
    End Function

    Public Function Fit(r As MediaRecipe, v As MediaVariant, hw As HardwareInfo) As FitLevel
        Dim vram = hw.VramBytes
        Dim ram = hw.RamBytes
        Dim allBytes = FilesFor(r, v).Sum(Function(f) f.Size)
        If allBytes > ram * 0.9 + vram Then Return FitLevel.TooBig
        ' Parts are offloaded to RAM and brought to the GPU one at a time.
        If vram > 0 AndAlso v.Peak + Overhead(r) <= vram * 0.95 Then Return FitLevel.Fits
        Return If(vram > 0 AndAlso v.Peak <= vram * 1.6, FitLevel.PartialOffload, If(vram = 0 AndAlso Not r.IsVideo AndAlso v.Peak < 8L * 1024 * 1024 * 1024, FitLevel.PartialOffload, FitLevel.TooBig))
    End Function

    Private Function ConvRotFast(hw As HardwareInfo) As Boolean
        Return hw.Gpus.Any(Function(g) g.Vendor = GpuVendor.Nvidia AndAlso (g.ComputeCap = 0 OrElse g.ComputeCap >= 7.5))
    End Function

    ''' <summary>Best variant for this PC: INT8 ConvRot on modern NVIDIA when it fits, else the largest GGUF that fits.</summary>
    Public Function PickVariant(r As MediaRecipe, hw As HardwareInfo) As MediaVariant
        Dim fits = r.Variants.Where(Function(v) Fit(r, v, hw) = FitLevel.Fits AndAlso v.Label <> "BF16" AndAlso v.Label <> "F16").ToList()
        If ConvRotFast(hw) Then
            Dim cr = fits.FirstOrDefault(Function(v) v.Format = "convrot")
            If cr IsNot Nothing Then Return cr
        End If
        Dim best = fits.Where(Function(v) v.Format <> "convrot" OrElse ConvRotFast(hw)).OrderByDescending(Function(v) v.Total).FirstOrDefault()
        If best IsNot Nothing Then Return best
        ' Nothing fits fully: smallest variant ≥ Q4 that still runs with offloading, else the smallest.
        Dim runnable = r.Variants.Where(Function(v) Fit(r, v, hw) <> FitLevel.TooBig).OrderBy(Function(v) v.Total).ToList()
        Return If(runnable.FirstOrDefault(Function(v) v.Label.StartsWith("Q4") OrElse v.Label.StartsWith("Q5")),
                  If(runnable.FirstOrDefault(), r.Variants.OrderBy(Function(v) v.Total).First()))
    End Function

    ''' <summary>Default Studio list: recipes whose best variant runs entirely on this GPU.</summary>
    Public Function BestForGpu(hw As HardwareInfo, Optional uncensored As Boolean = False) As List(Of MediaRecipe)
        Return Recipes().Where(Function(r)
                                   ' community models only when popular (or already downloaded)
                                   If r.Auto AndAlso r.Downloads < 2000 AndAlso InstalledVariant(r) Is Nothing Then Return False
                                   If r.Uncensored <> uncensored AndAlso Not r.IsUpscaler AndAlso r.Kind <> "tool" Then Return False
                                   Dim v = PickVariant(r, hw)
                                   Dim f = Fit(r, v, hw)
                                   Return f = FitLevel.Fits OrElse (hw.VramBytes = 0 AndAlso f <> FitLevel.TooBig)
                               End Function).ToList()
    End Function

    '──────────────── engine (stable-diffusion.cpp) ────────────────
    ''' <summary>Updates the image engine if a newer build exists (only when it is installed and idle).</summary>
    Public Async Function UpdateEngineAsync(progress As Action(Of String), ct As CancellationToken) As Task
        Dim pkg = EnginePackage()
        If ExternalTools.FindExe(pkg) Is Nothing OrElse (_proc IsNot Nothing AndAlso Not _proc.HasExited) Then Return
        Await ExternalTools.InstallAsync(pkg, progress, ct, onlyIfNewer:=True)
    End Function

    ''' <summary>🔄 Only checks: the version of a newer picture engine, or Nothing.</summary>
    Public Function EngineNewerAsync(ct As CancellationToken) As Task(Of String)
        Return ExternalTools.NewerAsync(EnginePackage(), ct)
    End Function

    ''' <summary>Startup check: the picture engine's program is there (installed again if it went missing).</summary>
    Public Function RepairEngineAsync(progress As Action(Of String), ct As CancellationToken) As Task(Of String)
        Return ExternalTools.RepairIfBrokenAsync(EnginePackage(), progress, ct)
    End Function

    ''' <summary>The folder of the picture/video engine in use (for going back to its previous version).</summary>
    Public Function EngineDir() As String
        Return ExternalTools.ToolDir(EnginePackage())
    End Function

    ''' <summary>The picture engine (sd-cli) for this PC, installed first when it is missing.</summary>
    Private Async Function EnginePackageAsync(progress As Action(Of String), ct As CancellationToken) As Task(Of ExternalTools.ToolPackage)
        Dim pkg = EnginePackage()
        If ExternalTools.FindExe(pkg) Is Nothing Then
            Dim fallBack = False
            Try
                Await ExternalTools.InstallAsync(pkg, progress, ct)
            Catch ex As Exception When pkg.Flavor = "cuda13" AndAlso Not ct.IsCancellationRequested
                fallBack = True   ' (CUDA 13 build not published yet: the CUDA 12 build works on the same cards)
            End Try
            If fallBack Then
                pkg = EnginePackage(False)
                If ExternalTools.FindExe(pkg) Is Nothing Then Await ExternalTools.InstallAsync(pkg, progress, ct)
            End If
        End If
        Return pkg
    End Function

    ''' <summary>sd-cli for jobs run outside the usual picture making (SeedVR2's script), and whether it is a CUDA build.</summary>
    Public Async Function EngineExeAsync(progress As Action(Of String), ct As CancellationToken) As Task(Of (Exe As String, Cuda As Boolean))
        If Not String.IsNullOrEmpty(EngineOverride) Then Return (EngineOverride, False)
        Dim pkg = Await EnginePackageAsync(progress, ct)
        Return (ExternalTools.FindExe(pkg), pkg.Flavor.StartsWith("cuda"))
    End Function

    ''' <summary>Only for tests: an sd-cli to use instead of the installed one.</summary>
    Public Property EngineOverride As String

    Private Function EnginePackage(Optional allowCuda13 As Boolean = True) As ExternalTools.ToolPackage
        Dim v = AppCore.Engine.EffectiveVariant
        ' CUDA 13: stable-diffusion.cpp publishes CUDA 12 builds only, so LocalMind builds its own (engines-cuda13 release).
        If v = "cuda13" AndAlso allowCuda13 Then
            Return New ExternalTools.ToolPackage With {.Name = "sd", .Flavor = "cuda13", .Repo = Updater.Repo,
                                                       .ExeName = "sd-cli.exe", .AssetPatterns = {"^sd-.+-bin-win-cuda13-x64\.zip$"}}
        End If
        Dim flavor = If(v.StartsWith("cuda"), "cuda12", If(v = "cpu", "cpu", "vulkan"))
        Dim pats As String() = If(flavor = "cuda12",
            {"^sd-.+-bin-win-cuda12-x64\.zip$", "^cudart-sd-bin-win-cu12-x64\.zip$"},
            If(flavor = "vulkan", {"^sd-.+-bin-win-vulkan-x64\.zip$"}, {"^sd-.+-bin-win-(cpu|avx2)-x64\.zip$"}))
        Return New ExternalTools.ToolPackage With {.Name = "sd", .Flavor = flavor, .Repo = "leejet/stable-diffusion.cpp",
                                                   .ExeName = "sd-cli.exe", .AssetPatterns = pats}
    End Function

    Public Class GenerateRequest
        Public Property Recipe As MediaRecipe
        Public Property [Variant] As MediaVariant
        Public Property Prompt As String
        Public Property Negative As String
        Public Property Width As Integer
        Public Property Height As Integer
        Public Property Steps As Integer
        Public Property Cfg As Double
        Public Property Seed As Long = -1
        Public Property Frames As Integer
        Public Property InputImage As String
        ''' <summary>create, restyle, edit, combine, inpaint, animate, video-edit, upscale (empty = guess from inputs).</summary>
        Public Property Task As String
        Public Property InputImages As New List(Of String)()
        Public Property MaskImage As String
        Public Property InputVideo As String
        Public Property Strength As Double = 0.75
        ''' <summary>Use the model's Turbo / Lightning LoRA (its steps and CFG must already be in Steps / Cfg).</summary>
        Public Property Fast As Boolean
        ''' <summary>Set after the engine ran out of graphics memory: 1 = no VRAM budget, weights kept outside the GPU,
        ''' tiled decode; 2 = also the model's own picture size.</summary>
        Public Property SafeMemory As Integer
        ''' <summary>Set after Windows' memory for programs ran low: no prefetch, a bigger graphics-memory margin.</summary>
        Public Property RamSafe As Boolean
        ''' <summary>How many pictures to make at once (variations with consecutive seeds).</summary>
        Public Property Count As Integer = 1
        ''' <summary>All files made (filled in by GenerateAsync).</summary>
        Public Property Outputs As New List(Of String)()
        ''' <summary>The user's own LoRAs to apply (their trigger words are added to the prompt).</summary>
        Public Property Loras As New List(Of UserLora)()
        ''' <summary>first-last: the picture the video ends on (or picture 2 of InputImages).</summary>
        Public Property EndImage As String
        ''' <summary>talk: the voice recording (WAV) that drives the mouth and face.</summary>
        Public Property AudioFile As String
        ''' <summary>reference (MiniMax H3 Ref2VA): voices to copy, WAV files (&lt;Audio 1&gt;, &lt;Audio 2&gt;…).</summary>
        Public Property RefAudios As New List(Of String)()
        ''' <summary>Where to save the result (for steps of a longer job); empty = a new file in Outputs.</summary>
        Public Property OutputPath As String

        ''' <summary>A copy with its own lists (for the shots of a storyboard, the pieces of a talking video…).</summary>
        Public Function Clone() As GenerateRequest
            Dim c = CType(MemberwiseClone(), GenerateRequest)
            c.InputImages = New List(Of String)(InputImages)
            c.Loras = New List(Of UserLora)(Loras)
            c.Outputs = New List(Of String)()
            Return c
        End Function
    End Class

    Private _proc As Process

    ' (status bar: still loading the model; the last job failed)
    Public Property IsLoading As Boolean
    Public Property LastFailed As Boolean

    ''' <summary>What the running job makes (for the status bar): a video, else a picture.</summary>
    Public Property CurrentIsVideo As Boolean

    Public ReadOnly Property IsBusy As Boolean
        Get
            Dim p = _proc
            Return p IsNot Nothing AndAlso Not p.HasExited
        End Get
    End Property

    ''' <summary>Runs sd-cli and returns the output file (PNG or WebM).</summary>
    ' (the engine folder the last run used: marked as working, or swapped back when a new build fails)
    Private _lastEngineDir As String

    Public Async Function GenerateAsync(req As GenerateRequest, progress As Action(Of Integer, String), ct As CancellationToken) As Task(Of String)
        Try
            Dim made As String = Nothing
            Dim rolledBack = False
            Try
                made = Await GenerateCoreAsync(req, progress, ct)
            Catch ex As Exception When Not ct.IsCancellationRequested AndAlso TypeOf ex.Data("engineLog") Is String AndAlso
                                       EngineHistory.CanRollBack(_lastEngineDir)
                ' a new engine build that never worked here failed while running: the previous one that did comes back
                rolledBack = EngineHistory.RollBack(_lastEngineDir, "sd/" & Path.GetFileName(_lastEngineDir), "stable-diffusion.cpp",
                                                    ex.Message & If(TypeOf ex.Data("engineLog") Is String, vbLf & CStr(ex.Data("engineLog")), ""))
                If Not rolledBack Then Throw
            End Try
            If rolledBack Then
                req.SafeMemory = 0
                progress?.Invoke(0, Localizer.T("Trying again with the engine version that worked…"))
                Try
                    made = Await GenerateCoreAsync(req, progress, ct)
                Catch ex As Exception
                    ' the previous build fails too: the problem is elsewhere (the model, memory), the new build goes back
                    EngineHistory.UndoRollBack(_lastEngineDir, "sd/" & Path.GetFileName(_lastEngineDir))
                    Throw
                End Try
            End If
            ' this engine build works on this PC: kept as the one to go back to after the next update
            EngineHistory.MarkWorks(_lastEngineDir)
            LastFailed = False
            Return made
        Catch ex As Exception When Not ct.IsCancellationRequested AndAlso Not TypeOf ex Is OperationCanceledException AndAlso
                                   Regex.IsMatch(ex.Message & CStr(If(TypeOf ex.Data("engineLog") Is String, ex.Data("engineLog"), "")), "RAM (weight|graph) capacity exceeded")
            ' Windows refused the engine memory: in plain words, with what to do (the engine's own lines stay below)
            LastFailed = True
            Dim plain = OutOfMemoryExplanation()
            Dim e2 As New Exception(plain & vbLf & vbLf & ex.Message, ex)
            For Each k In ex.Data.Keys
                e2.Data(k) = ex.Data(k)
            Next
            Throw e2
        Catch ex As OperationCanceledException
            LastFailed = False
            Throw
        Catch
            LastFailed = True
            Throw
        Finally
            IsLoading = False
        End Try
    End Function

    Private Async Function GenerateCoreAsync(req As GenerateRequest, progress As Action(Of Integer, String), ct As CancellationToken) As Task(Of String)
        ' A checkpoint whose tensor shapes the engine rejects (int8 scales stored as [N, 1]) is fixed and tried again.
        Dim clock = Diagnostics.Stopwatch.StartNew()
        Dim made As String = Nothing
        Dim failedLoras As List(Of String) = Nothing
        Dim ramRetry = False, vramRetry = False
        For attempt = 0 To 5
            Try
                If vramRetry Then
                    vramRetry = False
                    GC.Collect()
                    Await HardwareInfo.WaitForVramReleaseAsync(ct, 10)
                End If
                If ramRetry Then
                    ramRetry = False
                    progress?.Invoke(0, Localizer.T("Not enough free RAM — freeing memory and trying again…"))
                    If AppCore.Settings.Backend = BackendKind.BuiltIn Then Await AppCore.Engine.StopAsync()
                    GC.Collect()
                    GC.WaitForPendingFinalizers()
                    Await HardwareInfo.WaitForRamReleaseAsync(ct, 20)
                End If
                made = Await GenerateOnceAsync(req, progress, ct)
                Exit For
            Catch ex As Exception When attempt < 3 AndAlso TypeOf ex.Data("engineLog") Is String AndAlso
                                       ShapeFix.TryFixFromLog(CStr(ex.Data("engineLog")))
                progress?.Invoke(0, "Fixed the model file's tensor shapes — trying again…")
            Catch ex As Exception When attempt < 5 AndAlso UnknownArg(ex) IsNot Nothing
                ' an older engine build: the option it doesn't know is left out from now on
                SyncLock _unsupportedArgs
                    _unsupportedArgs.Add(UnknownArg(ex))
                End SyncLock
            Catch ex As Exception When attempt < 3 AndAlso
                                       Regex.IsMatch(ex.Message & CStr(If(TypeOf ex.Data("engineLog") Is String, ex.Data("engineLog"), "")), "RAM (weight|graph) capacity exceeded")
                ' Windows' memory for programs ran low: free what we hold, wait, and try again using less of it (no
                ' prefetch of the next block, a bigger graphics-memory margin so the driver doesn't spill into RAM)
                req.RamSafe = True
                ramRetry = True
            Catch ex As Exception When attempt < 3 AndAlso req.Loras.Count > 0 AndAlso
                                       (ex.Message & CStr(If(TypeOf ex.Data("engineLog") Is String, ex.Data("engineLog"), ""))).Contains("no diffusion or text-encoder targets")
                ' a LoRA the check let through still can't be used: once more without the user's LoRAs
                Dim names = req.Loras.Select(Function(l) l.Name).ToList()
                req.Loras = New List(Of UserLora)()
                progress?.Invoke(0, Localizer.T("A LoRA doesn't fit this model — trying again without your LoRAs…"))
                failedLoras = names
            Catch ex As Exception When attempt < 5 AndAlso req.SafeMemory < 2 AndAlso IsGpuMemoryFailure(ex)
                ' the engine's memory plan didn't fit the graphics card ("workspace capacity check", an empty result):
                ' first without the VRAM budget and with the weights outside the GPU, then also at the model's own size
                req.SafeMemory += 1
                If req.SafeMemory >= 2 Then
                    Dim r0 = req.Recipe
                    If r0.Width > 0 AndAlso r0.Height > 0 AndAlso req.Width * CLng(req.Height) > r0.Width * CLng(r0.Height) Then
                        req.Width = r0.Width
                        req.Height = r0.Height
                    End If
                End If
                progress?.Invoke(0, Localizer.T("Not enough graphics memory — trying again with less…"))
                vramRetry = True
            Catch ex As Exception When attempt < 3 AndAlso Not _diskParamsFailed AndAlso TypeOf ex.Data("engineLog") Is String AndAlso
                                       CStr(ex.Data("engineLog")).Contains("--params-backend disk") AndAlso
                                       Regex.IsMatch(AfterFirstLine(CStr(ex.Data("engineLog"))), "(params[_ ]backend|disk)[^\n]*(unknown|unsupported|not supported|invalid|failed)|unknown argument", RegexOptions.IgnoreCase)
                ' an engine build that can't read weights from the disk: keep them in RAM instead
                _diskParamsFailed = True
                progress?.Invoke(0, "Trying again with the model in RAM…")
            End Try
        Next
        If made Is Nothing Then made = Await GenerateOnceAsync(req, progress, ct)
        If failedLoras IsNot Nothing Then LastSkippedLoras.AddRange(failedLoras.Where(Function(n) Not LastSkippedLoras.Contains(n)))
        ' ⏱ shown in Model Manager → Installed
        Try
            Dim r = req.Recipe
            Dim w = If(req.Width > 0, req.Width, r.Width), h = If(req.Height > 0, req.Height, r.Height)
            Dim fr = If(req.Frames > 0, req.Frames, r.Frames)
            JobTimes.Record("media:" & r.Id, clock.Elapsed.TotalSeconds,
                            If(w > 0, $"{w}×{h}", "") & If(r.IsVideo AndAlso fr > 0 AndAlso r.Fps > 0, $" · {fr / CDbl(r.Fps):0.#} s", "") &
                            If(req.Steps > 0, $" · {req.Steps} steps", ""))
        Catch
        End Try
        Return made
    End Function

    ''' <summary>
    ''' Why the engine was refused memory, in plain words. The engine needs at least 1 GB of Windows' memory for programs
    ''' (RAM plus the page file) free at every step; with a small page file that runs out even while RAM looks free.
    ''' </summary>
    Public Function OutOfMemoryExplanation() As String
        Dim gb = Function(b As Long) (b / 1073741824.0).ToString("0.0")
        Dim c = HardwareInfo.CommitBytes()
        Dim ram = HardwareInfo.Current().RamBytes
        Dim t = Localizer.T("Windows ran out of memory for programs while making this, so the engine had to stop.")
        If c.Total > 0 Then t &= " " & String.Format(Localizer.T("(RAM + page file: {0} GB free of {1} GB.)"), gb(c.Free), gb(c.Total))
        ' (memory for programs hardly bigger than the RAM: the page file is small or off)
        If c.Total > 0 AndAlso ram > 0 AndAlso c.Total < ram * 1.5 Then
            t &= vbLf & Localizer.T("The page file on this PC is small for models this big. Let Windows manage it: Start → type ""advanced system settings"" → Performance: Settings → Advanced → Virtual memory: Change → tick ""Automatically manage paging file size"", then restart the PC.")
        End If
        t &= vbLf & Localizer.T("Closing other programs (browsers, games) also helps, or use a smaller edition of this model.")
        Return t
    End Function

    ''' <summary>The lowest free memory, and the engine's highest use, while a job ran.</summary>
    Private NotInheritable Class MemoryWatch
        Private _minRam As Long = Long.MaxValue, _minCommit As Long = Long.MaxValue, _maxRam As Long, _maxCommit As Long, _samples As Integer

        Public Sub Sample(p As Process)
            Try
                p.Refresh()
                _maxRam = Math.Max(_maxRam, p.WorkingSet64)
                _maxCommit = Math.Max(_maxCommit, p.PrivateMemorySize64)
                Dim f = HardwareInfo.FreeRamBytes()
                If f >= 0 Then _minRam = Math.Min(_minRam, f)
                Dim c = HardwareInfo.CommitBytes()
                If c.Free >= 0 Then _minCommit = Math.Min(_minCommit, c.Free)
                _samples += 1
            Catch
            End Try
        End Sub

        Public Function Summary() As String
            If _samples = 0 Then Return ""
            Dim gb = Function(b As Long) (b / 1073741824.0).ToString("0.0", Globalization.CultureInfo.InvariantCulture) & " GB"
            Return $"lowest free RAM {gb(_minRam)} · lowest free RAM + page file {gb(_minCommit)} · " &
                   $"picture/video engine used up to {gb(_maxRam)} of RAM (commit {gb(_maxCommit)})"
        End Function
    End Class

    ''' <summary>The engine stopped because its graphics memory plan didn't fit.</summary>
    Private Function IsGpuMemoryFailure(ex As Exception) As Boolean
        Dim t = ex.Message & CStr(If(TypeOf ex.Data("engineLog") Is String, ex.Data("engineLog"), ""))
        ' (a RAM shortage is not a graphics-memory one: its retries keep the graphics-memory margin)
        If Regex.IsMatch(t, "RAM (weight|graph) capacity exceeded") Then Return False
        Return Regex.IsMatch(t, "failed during (workspace|allocated capacity|weight preparation|output cache)|" &
                                "diffusion compute failed|diffusion output shape \[\]|out of memory|ErrorOutOfDeviceMemory|" &
                                "cudaMalloc failed|failed to allocate", RegexOptions.IgnoreCase)
    End Function

    ''' <summary>The option an older engine refused ("unknown argument: --x"), if it is one LocalMind adds by itself.</summary>
    Private Function UnknownArg(ex As Exception) As String
        Dim t = ex.Message & CStr(If(TypeOf ex.Data("engineLog") Is String, ex.Data("engineLog"), ""))
        Dim m = Regex.Match(t, "unknown argument:?\s*(--[\w-]+)")
        If Not m.Success Then Return Nothing
        Dim f = m.Groups(1).Value
        Return If({"--temporal-tiling", "--max-vram", "--conditioning-cache-size", "--disable-prefetch"}.Contains(f), f, Nothing)
    End Function

    Private Function AfterFirstLine(t As String) As String
        Dim i = t.IndexOf(ControlChars.Lf)
        Return If(i < 0, "", t.Substring(i + 1))
    End Function

    ' Newer engine options; an engine build that doesn't know one says "unknown argument" and the run is repeated without it.
    Private ReadOnly _unsupportedArgs As New HashSet(Of String)(StringComparer.Ordinal)

    ' (each engine program's --help, read once: which options it knows)
    Private ReadOnly _engineHelp As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>The engine program lists this option in its --help (read once per program and version).</summary>
    Private Function EngineKnows(exe As String, flag As String) As Boolean
        If String.IsNullOrEmpty(exe) OrElse Not File.Exists(exe) Then Return False
        Dim key = exe & "|" & File.GetLastWriteTimeUtc(exe).Ticks
        Dim help As String = Nothing
        SyncLock _engineHelp
            _engineHelp.TryGetValue(key, help)
        End SyncLock
        If help Is Nothing Then
            help = ""
            Try
                Dim psi As New ProcessStartInfo(exe, "--help") With {.UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True,
                                                                     .RedirectStandardError = True, .WorkingDirectory = Path.GetDirectoryName(exe)}
                Using p = Process.Start(psi)
                    Dim outTask = p.StandardOutput.ReadToEndAsync(), errTask = p.StandardError.ReadToEndAsync()
                    If Not p.WaitForExit(15000) Then
                        Try : p.Kill(True) : Catch : End Try
                    End If
                    help = If(outTask.Wait(2000), outTask.Result, "") & If(errTask.Wait(2000), errTask.Result, "")
                End Using
            Catch
            End Try
            SyncLock _engineHelp
                _engineHelp(key) = help
            End SyncLock
        End If
        Return help.Contains(flag, StringComparison.Ordinal)
    End Function

    Private Function Opt(flag As String, Optional value As String = Nothing) As String
        SyncLock _unsupportedArgs
            If _unsupportedArgs.Contains(flag) Then Return ""
        End SyncLock
        Return flag & If(value Is Nothing, "", " " & value) & " "
    End Function

    ''' <summary>LoRAs left out of the last run because the engine can't use them (shown in the chat).</summary>
    Public LastSkippedLoras As New List(Of String)()

    ''' <summary>Set when the engine refused to read weights from the disk (low-RAM mode then keeps them in RAM).</summary>
    Private _diskParamsFailed As Boolean

    Private Async Function GenerateOnceAsync(req As GenerateRequest, progress As Action(Of Integer, String), ct As CancellationToken) As Task(Of String)
        Dim r = req.Recipe
        Dim v = req.Variant
        ' (for 🧹 Disk space: when each model was last used)
        ModelFiles.MarkUsed("media:" & r.Id)
        For Each l In req.Loras
            ModelFiles.MarkUsed("lora:" & l.Name)
        Next
        Dim hw = HardwareInfo.Current()
        If r.Kind = "tool" Then Return Await RunToolAsync(req, progress, ct)
        Dim pkg = Await EnginePackageAsync(Sub(t) progress?.Invoke(0, t), ct)
        Dim exe = ExternalTools.FindExe(pkg)
        _lastEngineDir = ExternalTools.ToolDir(pkg)
        ' INT8 files that keep their quantization settings only in the metadata: add the per-layer settings
        Await Task.Run(Sub()
                           For Each f In FilesFor(r, v, True, True).Where(Function(x) x IsNot Nothing AndAlso x.Path.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase))
                               Try
                                   QuantMetaFix.EnsureComfyQuantTensors(LocalPath(f), Sub(t) progress?.Invoke(0, t))
                               Catch ex As IOException
                               End Try
                           Next
                       End Sub, ct)
        If v.Format = "convrot" Then
            Await Task.Run(Sub()
                               ConvRotFix.EnsurePatched(LocalPath(v))
                               If v.High IsNot Nothing Then ConvRotFix.EnsurePatched(LocalPath(v.High))
                           End Sub, ct)
        End If
        Await Task.Run(Sub() RepairGguf(r, v), ct)

        ' Inputs and task
        Dim imgs = req.InputImages.Where(Function(f) Not String.IsNullOrEmpty(f) AndAlso File.Exists(f)).ToList()
        If imgs.Count = 0 AndAlso Not String.IsNullOrEmpty(req.InputImage) AndAlso File.Exists(req.InputImage) Then imgs.Add(req.InputImage)
        Dim job = If(String.IsNullOrEmpty(req.Task), GuessTask(r, imgs.Count > 0, Not String.IsNullOrEmpty(req.MaskImage), Not String.IsNullOrEmpty(req.InputVideo)), req.Task)
        ' Guided tasks: a ControlNet where the model has one, otherwise an instruction for an editing model.
        Dim promptPrefix = ""
        Dim controlType As String = Nothing
        Dim controlNet = r.Parts.FirstOrDefault(Function(p) p.Control AndAlso p.Role = "control-net")
        Select Case job
            Case "pose"
                promptPrefix = PosePrompt : job = "combine"
            Case "layout", "outline"
                If controlNet IsNot Nothing Then
                    controlType = If(job = "layout", "depth", "canny") : job = "control"
                Else
                    promptPrefix = If(job = "layout", LayoutPrompt, OutlinePrompt) : job = "edit"
                End If
            Case "restore"
                promptPrefix = RestorePrompt : job = "edit"
        End Select
        Dim usesRefs = (job = "edit" OrElse job = "combine") AndAlso r.Refs > 0
        If job = "control" AndAlso Not IsPresent(controlNet) Then
            progress?.Invoke(0, "Downloading the ControlNet…")
            Await AppCore.Downloads.RunAsync("ControlNet · " & r.Family, "Picture", "media:controlnet:" & controlNet.Path,
                                             Function(p, c) DownloadFilesAsync({CType(controlNet, MediaFile)}.ToList(), p, c), ct)
        End If
        ' A part that is missing (e.g. a model now uses a different text encoder) is downloaded first.
        If r.Kind <> "tool" AndAlso FilesFor(r, v).Any(Function(f) Not IsPresent(f)) Then
            progress?.Invoke(0, "Downloading the missing parts…")
            Await DownloadAsync(r, v, progress, ct)
        End If
        If usesRefs AndAlso FilesFor(r, v, True).Any(Function(f) Not IsPresent(f)) Then
            Await DownloadAsync(r, v, progress, ct, forEdit:=True)       ' e.g. the vision part needed for editing
        End If

        Dim isVideoOut = r.IsVideo
        Dim stamp = $"{DateTime.Now:yyyyMMdd-HHmmss}-{r.Id}"
        Dim out = If(String.IsNullOrEmpty(req.OutputPath), Path.Combine(OutputFolder, stamp & If(isVideoOut, ".webm", ".png")), req.OutputPath)
        Dim a As New StringBuilder()
        Dim framesDir As String = Nothing

        If r.IsUpscaler Then
            If imgs.Count = 0 Then Throw New Exception(Localizer.T("Choose a picture to enlarge first."))
            a.Append($"-M upscale --upscale-model {Q(LocalPath(v))} -i {Q(imgs(0))} ")
        Else
            If r.IsVideo Then a.Append("-M vid_gen ")
            If v.Format = "checkpoint" Then
                a.Append($"-m {Q(LocalPath(v))} ")
            Else
                a.Append($"--diffusion-model {Q(LocalPath(v))} ")
                If v.High IsNot Nothing Then a.Append($"--high-noise-diffusion-model {Q(LocalPath(v.High))} ")
            End If
            For Each p In r.Parts.Where(Function(x) (Not x.Edit OrElse usesRefs) AndAlso Not x.Control AndAlso Not x.Role.StartsWith("x-"))
                a.Append($"--{p.Role} {Q(LocalPath(p))} ")
            Next
            ' LoRAs: the user's own (with trigger words) and the Turbo / Lightning one.
            Dim prompt = promptPrefix & req.Prompt
            If Not String.IsNullOrEmpty(r.Prefix) AndAlso Not req.Prompt.StartsWith(r.Prefix.Trim().TrimEnd(","c), StringComparison.OrdinalIgnoreCase) Then prompt = r.Prefix & prompt
            Dim tags As New StringBuilder()
            ' (a LoRA the engine can't use stops the whole run: renamed when that helps, else left out with a note)
            LastSkippedLoras = New List(Of String)()
            ' (8-bit MiniMax H3 models + LoRAs gave black videos until stable-diffusion.cpp master-1236; fixed there)
            Dim usable = Function(file As String, name As String) As Boolean
                             Try
                                 If LoraKeyFix.Prepare(file, Sub(t) progress?.Invoke(0, t)) Then Return True
                             Catch ex As Exception
                                 Diagnostics.Debug.WriteLine("LoRA check " & name & ": " & ex.Message)
                                 Return True
                             End Try
                             LastSkippedLoras.Add(name)
                             progress?.Invoke(0, String.Format(Localizer.T("LoRA {0} left out: it has nothing this model can use"), name))
                             Return False
                         End Function
            For Each l In If(r.Loras, New List(Of MediaLora)())
                If IsPresent(l) AndAlso Not usable(LocalPath(l), l.Name) Then Continue For
                tags.Append(FormattableString.Invariant($"<lora:{If(l.High, "|high_noise|", "")}{l.Name}:{l.Weight}>"))
            Next
            Dim speedOn = req.Fast AndAlso r.Speed IsNot Nothing
            If speedOn Then
                If Not SpeedReady(r) Then
                    progress?.Invoke(0, "Downloading the speed-up LoRA…")
                    Await DownloadAsync(r, v, progress, ct, withSpeed:=True)
                End If
                For Each l In r.Speed.Loras
                    If IsPresent(l) AndAlso Not usable(LocalPath(l), l.Name) Then Continue For
                    tags.Append(FormattableString.Invariant($"<lora:{If(l.High, "|high_noise|", "")}{l.Name}:{l.Weight}>"))
                Next
            End If
            For Each u In req.Loras.Where(Function(x) x IsNot Nothing AndAlso File.Exists(x.FullPath))
                If Not usable(u.FullPath, u.Name) Then Continue For
                If Not String.IsNullOrWhiteSpace(u.Triggers) AndAlso prompt.IndexOf(u.Triggers.Trim(), StringComparison.OrdinalIgnoreCase) < 0 Then
                    prompt = u.Triggers.Trim().TrimEnd(","c) & ", " & prompt
                End If
                tags.Append(FormattableString.Invariant($"<lora:{u.Name}:{u.Weight}>"))
                If v.High IsNot Nothing Then tags.Append(FormattableString.Invariant($"<lora:|high_noise|{u.Name}:{u.Weight}>"))
            Next
            If tags.Length > 0 Then a.Append($"--lora-model-dir {Q(LoraLibrary.Folder)} ")
            a.Append($"-p {Q(prompt & tags.ToString())} ")
            If Not String.IsNullOrWhiteSpace(req.Negative) Then a.Append($"-n {Q(req.Negative)} ")
            a.Append(FormattableString.Invariant($"--cfg-scale {req.Cfg} --steps {req.Steps} --sampling-method {If(r.Sampler, "euler")} "))
            Dim highSteps = If(speedOn AndAlso r.Speed.HighSteps > 0, r.Speed.HighSteps, r.HighSteps)
            If highSteps > 0 Then a.Append($"--high-noise-steps {highSteps} ")
            If r.FlowShift > 0 Then a.Append(FormattableString.Invariant($"--flow-shift {r.FlowShift} "))
            If req.Seed < 0 Then req.Seed = Random.Shared.Next(1, Integer.MaxValue)      ' known seed, so the result can be repeated
            a.Append($"-W {req.Width} -H {req.Height} --seed {req.Seed} ")
            If Not r.IsVideo AndAlso req.Count > 1 Then a.Append($"-b {Math.Min(8, req.Count)} ")
            If r.IsVideo Then
                a.Append($"--video-frames {Math.Max(1, req.Frames)} ")
                If r.Fps > 0 Then a.Append($"--fps {r.Fps} ")
            End If
            Dim extra = If(speedOn AndAlso Not String.IsNullOrWhiteSpace(r.Speed.Extra), r.Speed.Extra, r.Extra)
            If Not String.IsNullOrWhiteSpace(extra) Then a.Append(extra.Trim() & " ")

            Select Case job
                Case "edit", "combine"
                    For Each f In imgs.Take(Math.Max(1, r.Refs))
                        a.Append($"-r {Q(f)} ")
                    Next
                Case "inpaint"
                    If imgs.Count = 0 OrElse String.IsNullOrEmpty(req.MaskImage) Then Throw New Exception(Localizer.T("Paint the area to change first."))
                    a.Append($"-i {Q(imgs(0))} --mask {Q(req.MaskImage)} ")
                    a.Append(FormattableString.Invariant($"--strength {Math.Clamp(req.Strength, 0.05, 1.0)} "))
                Case "control"
                    If imgs.Count = 0 Then Throw New Exception(Localizer.T("Choose the picture to copy from first."))
                    progress?.Invoke(0, If(controlType = "depth", "Reading the layout and depth…", "Finding the outlines…"))
                    Dim map = Path.Combine(Path.GetTempPath(), $"localmind-control-{Guid.NewGuid():N}.png")
                    If controlType = "depth" Then
                        If DepthEstimator Is Nothing Then Throw New Exception("Depth reading is not available here.")
                        Await DepthEstimator(imgs(0), map, progress, ct)
                    Else
                        If EdgeDetector Is Nothing Then Throw New Exception("Outline reading is not available here.")
                        EdgeDetector.Invoke(imgs(0), map)
                    End If
                    a.Append($"--control-net {Q(LocalPath(controlNet))} --control-image {Q(map)} --control-type {controlType} ")
                    a.Append(FormattableString.Invariant($"--control-strength {Math.Clamp(req.Strength, 0.1, 1.5)} "))
                Case "restyle"
                    If imgs.Count > 0 Then a.Append($"-i {Q(imgs(0))} " & FormattableString.Invariant($"--strength {Math.Clamp(req.Strength, 0.05, 1.0)} "))
                Case "animate"
                    If imgs.Count > 0 Then a.Append($"-i {Q(imgs(0))} ")
                Case "reference"
                    If imgs.Count = 0 AndAlso req.RefAudios.Count = 0 Then Throw New Exception(Localizer.T("Choose the reference pictures (who and what to show)."))
                    For Each f In imgs.Take(Math.Max(1, r.Refs))
                        a.Append($"-r {Q(f)} ")
                    Next
                    For Each w In req.RefAudios.Where(AddressOf File.Exists)
                        a.Append($"--ref-audio {Q(w)} ")
                    Next
                Case "first-last"
                    Dim lastPic = If(Not String.IsNullOrEmpty(req.EndImage) AndAlso File.Exists(req.EndImage), req.EndImage, imgs.Skip(1).FirstOrDefault())
                    If imgs.Count = 0 OrElse lastPic Is Nothing Then Throw New Exception(Localizer.T("Choose the first and the last picture."))
                    a.Append($"-i {Q(imgs(0))} --end-img {Q(lastPic)} ")
                Case "talk"
                    If imgs.Count = 0 Then Throw New Exception(Localizer.T("Choose the picture of the person who talks."))
                    If String.IsNullOrEmpty(req.AudioFile) OrElse Not File.Exists(req.AudioFile) Then Throw New Exception(Localizer.T("Choose or make the voice recording first."))
                    a.Append($"-i {Q(imgs(0))} --audio {Q(req.AudioFile)} ")
                Case "video-edit"
                    If String.IsNullOrEmpty(req.InputVideo) OrElse Not File.Exists(req.InputVideo) Then Throw New Exception(Localizer.T("Choose a video to edit first."))
                    progress?.Invoke(0, "Reading the video…")
                    framesDir = Await VideoTools.ExtractFramesAsync(req.InputVideo, If(r.Fps > 0, r.Fps, 16), req.Width, req.Height,
                                                                   Math.Max(1, req.Frames), Sub(t) progress?.Invoke(0, t), ct)
                    a.Append($"--control-video {Q(framesDir)} ")
                    If imgs.Count > 0 Then a.Append($"-i {Q(imgs(0))} ")
                    a.Append(FormattableString.Invariant($"--vace-strength {Math.Clamp(req.Strength, 0.1, 2.0)} "))
            End Select
            ' Memory: when the model doesn't fit on the GPU, its weights wait outside the GPU and move in as needed.
            '  - normally they wait in RAM (--offload-to-cpu). The engine keeps them there and may use almost all free RAM
            '    for them (it only leaves 1 GB), which on 16 GB cards fills the RAM and stalls video generation;
            '  - with "Reduce system RAM usage" they stay on the disk and are read when needed, then released
            '    (--params-backend disk). Windows keeps recently read parts in its file cache, which it frees by itself.
            Dim lowRam = AppCore.Settings.LowRamActive(hw.VramGB)
            Dim modelBytes = FilesFor(r, v).Sum(Function(f) f.Size)
            ' Everything stays on the graphics card when it fits with room to spare; a video also needs room for its
            ' frames (about 2 GB at 832×480 × 81 frames, more for bigger or longer videos) and the engine's working memory.
            Dim keepOnCard As Boolean
            If r.IsVideo Then
                Dim fw = If(req.Width > 0, req.Width, r.Width), fh = If(req.Height > 0, req.Height, r.Height)
                Dim fr = Math.Max(1, If(req.Frames > 0, req.Frames, r.Frames))
                Dim frameRoom = CLng(2.0 * 1073741824.0 * (Math.Max(1, fw) * Math.Max(1, fh) / (832.0 * 480)) * (fr / 81.0))
                keepOnCard = modelBytes + Overhead(r) + frameRoom <= hw.VramBytes * 0.85
            Else
                keepOnCard = modelBytes <= hw.VramBytes * 0.85
            End If
            Dim offloading = Not keepOnCard OrElse req.SafeMemory > 0
            If offloading Then
                ' ⬛ with LoRAs the weights are not read from the disk: the engine then turns videos black now and then
                '  (MiniMax H3 8-bit + LoRAs, Dec 2026 — the same job with the weights in RAM is fine)
                Dim withLoras = tags.Length > 0
                If lowRam AndAlso withLoras Then progress?.Invoke(0, Localizer.T("LoRAs in use: the model waits in RAM instead of on the disk this time"))
                a.Append(If(lowRam AndAlso Not withLoras AndAlso Not _diskParamsFailed, "--params-backend disk ", "--offload-to-cpu "))
            End If
            ' (weights outside the card: read through the file, so parts larger than the free RAM come from the disk as
            '  needed; weights on the card: read once and not kept mapped, so the file doesn't stay in RAM)
            ' (never with weights read from the disk: every block read through a memory map stays in the engine's RAM
            '  until Windows is short of it, and the engine stops before that, near the end of long videos)
            Dim fromDisk = offloading AndAlso lowRam AndAlso Not _diskParamsFailed
            If offloading AndAlso Not fromDisk AndAlso hw.RamBytes > 0 AndAlso modelBytes > hw.RamBytes * 0.6 Then a.Append("--mmap ")
            ' The VAE decode at the end is the biggest jump in graphics memory, for videos most of all: decoded in tiles
            ' (and, for videos, a few frames at a time) it needs a fraction of it.
            If hw.VramGB < 12 OrElse r.IsVideo OrElse modelBytes > hw.VramBytes * 0.7 OrElse req.SafeMemory > 0 Then a.Append("--vae-tiling ")
            If r.IsVideo Then a.Append(Opt("--temporal-tiling"))
            If pkg.Flavor.StartsWith("cuda", StringComparison.Ordinal) Then
                ' (flash attention for the diffusion model: newer engines take "--attn-type", older ones "--diffusion-fa",
                '  now deprecated — the one this engine knows, so going back to an older version keeps working)
                a.Append(If(EngineKnows(exe, "--attn-type"), "--attn-type off,diffusion=flash ", "--diffusion-fa "))
                ' Keep a little graphics memory free: when it runs out, Windows silently moves the overflow into system RAM
                ' ("sysmem fallback"), which fills the RAM and makes everything crawl.
                ' (after a RAM shortage: a bigger margin, as a full card makes the driver borrow system RAM)
                If req.SafeMemory = 0 Then a.Append(Opt("--max-vram", If(req.RamSafe, "-2", "-0.75")))
            End If
            ' one prompt per run: no cache of encoded prompts kept in memory
            a.Append(Opt("--conditioning-cache-size", "0"))
            ' Low on RAM: the next block's weights aren't loaded ahead while this one runs (a little slower, two
            ' blocks never in memory at once)
            If lowRam OrElse req.RamSafe Then a.Append(Opt("--disable-prefetch"))
        End If
        a.Append($"-o {Q(out)} -v")

        ' Make room on the GPU: the chat model is unloaded when both would not fit, and reloads on the next message.
        Dim lease As IDisposable = Nothing
        If AppCore.Settings.Backend = BackendKind.BuiltIn Then
            lease = Await AppCore.Engine.ReserveGpuAsync(v.Peak + Overhead(r), Sub(t) progress?.Invoke(0, t), ct)
        End If
        Try
            progress?.Invoke(0, "Loading model…")
            Dim log As New StringBuilder()
            ' LocalMind's own memory tidied first: the engine gets what LocalMind can give back
            Try
                Runtime.GCSettings.LargeObjectHeapCompactionMode = Runtime.GCLargeObjectHeapCompactionMode.CompactOnce
                GC.Collect(2, GCCollectionMode.Forced, True, True)
                GC.WaitForPendingFinalizers()
            Catch
            End Try
            ' 🎞 newer engines write a video with sound through FFmpeg ("WebM audio encoding requires FFmpeg"):
            ' they are told where LocalMind's copy is (older ones ignore it)
            Dim ffmpegForEngine As String = Nothing
            If r.IsVideo Then
                Try
                    ffmpegForEngine = Await VideoTools.EnsureFfmpegAsync(Sub(t) progress?.Invoke(0, t), ct)
                Catch ex As OperationCanceledException
                    Throw
                Catch
                End Try
            End If
            Dim psi As New ProcessStartInfo(exe, a.ToString()) With {
                .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True, .RedirectStandardError = True,
                .WorkingDirectory = Path.GetDirectoryName(exe), .StandardOutputEncoding = Encoding.UTF8, .StandardErrorEncoding = Encoding.UTF8}
            If Not String.IsNullOrEmpty(ffmpegForEngine) Then psi.Environment("SD_FFMPEG_PATH") = ffmpegForEngine
            ' Reduce system RAM usage: no pinned (page-locked) RAM for the weights. Pinned RAM streams a little faster,
            ' but Windows can't page it out, so on 16 GB cards it fills the RAM and stalls video generation.
            If AppCore.Settings.LowRamActive(hw.VramGB) AndAlso pkg.Flavor IsNot Nothing AndAlso pkg.Flavor.StartsWith("cuda", StringComparison.OrdinalIgnoreCase) Then
                psi.Environment("GGML_CUDA_NO_PINNED") = "1"
            End If
            Dim stepRx As New Regex("(\d+)/(\d+)\s*-\s*([\d.]+)\s*(s/it|it/s)")
            Dim hsTotal = If(req.Fast AndAlso r.Speed IsNot Nothing AndAlso r.Speed.HighSteps > 0, r.Speed.HighSteps, r.HighSteps)
            Dim totalSteps = req.Steps + If(hsTotal > 0, hsTotal, 0)
            Dim stage = 0
            Dim lastI = 0
            Dim onLine = Sub(line As String)
                             If line Is Nothing Then Return
                             SyncLock log
                                 log.AppendLine(line)
                             End SyncLock
                             Dim m = stepRx.Match(line)
                             If m.Success Then
                                 IsLoading = False
                                 Dim i = CInt(m.Groups(1).Value), n = CInt(m.Groups(2).Value)
                                 If i < lastI Then stage += 1   ' second expert (Wan A14B)
                                 lastI = i
                                 Dim doneSteps = If(stage > 0 AndAlso hsTotal > 0, hsTotal + i, i)
                                 Dim pct = CInt(Math.Min(97, doneSteps * 95 / Math.Max(1, If(hsTotal > 0, totalSteps, n))))
                                 progress?.Invoke(pct, $"Step {doneSteps}/{If(hsTotal > 0, totalSteps, n)} · {m.Groups(3).Value} {m.Groups(4).Value}")
                             ElseIf line.Contains("decod", StringComparison.OrdinalIgnoreCase) Then
                                 progress?.Invoke(97, If(r.IsVideo, "Decoding video…", "Decoding image…"))
                             ElseIf line.Contains("loading", StringComparison.OrdinalIgnoreCase) AndAlso lastI = 0 Then
                                 progress?.Invoke(0, "Loading model…")
                             End If
                         End Sub
            CurrentIsVideo = r.IsVideo
            IsLoading = True
            _proc = New Process() With {.StartInfo = psi}
            AddHandler _proc.OutputDataReceived, Sub(s, e) onLine(e.Data)
            AddHandler _proc.ErrorDataReceived, Sub(s, e) onLine(e.Data)
            _proc.Start()
            AppCore.Engine.AssignToJob(_proc)   ' sd-cli closes together with LocalMind
            _proc.BeginOutputReadLine()
            _proc.BeginErrorReadLine()
            ' 📈 memory while the engine runs (every 2 s): what the failure log shows, as the moment after a crash looks calm
            Dim watch As New MemoryWatch()
            Dim running = _proc
            Dim sampling = Task.Run(Async Function()
                                        While Not running.HasExited
                                            watch.Sample(running)
                                            Await Task.Delay(2000)
                                        End While
                                    End Function)
            Try
                Await _proc.WaitForExitAsync(ct)
            Catch ex As OperationCanceledException
                Try : _proc.Kill(True) : Catch : End Try
                Throw
            End Try
            Dim code = _proc.ExitCode
            _proc = Nothing
            ' Several pictures at once are saved as name_0.png, name_1.png…
            Dim stem = Path.Combine(Path.GetDirectoryName(out), Path.GetFileNameWithoutExtension(out))
            If Not File.Exists(out) AndAlso File.Exists(stem & "_0.png") Then
                req.Outputs = Enumerable.Range(0, 8).Select(Function(i) $"{stem}_{i}.png").Where(AddressOf File.Exists).ToList()
                out = req.Outputs(0)
            Else
                req.Outputs = New List(Of String) From {out}
            End If
            ' (every picture/video job, also the ones that "worked": diagnostics show its LoRA lines, warnings and end —
            '  a black video is no failure, but its engine output tells why)
            Try
                File.WriteAllText(Path.Combine(AppPaths.Roaming, "engine-last-job.log"),
                                  DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") & " · exit " & code & Environment.NewLine &
                                  exe & " " & a.ToString() & Environment.NewLine & Environment.NewLine & log.ToString())
            Catch
            End Try
            If code <> 0 OrElse Not File.Exists(out) Then
                Try
                    File.WriteAllText(Path.Combine(AppPaths.Roaming, "engine-last.log"), exe & " " & a.ToString() & Environment.NewLine & Environment.NewLine & log.ToString())
                Catch
                End Try
                Dim lines = log.ToString().Split({vbLf}, StringSplitOptions.RemoveEmptyEntries).Select(Function(x) x.TrimEnd(ChrW(13))).ToList()
                ' the engine's own error lines first (the last line alone is often just "generate failed")
                Dim errs = lines.Where(Function(x) x.Contains("[E]") OrElse x.Contains("[ERROR]") OrElse x.Contains("error:", StringComparison.OrdinalIgnoreCase)).Distinct().ToList()
                Dim tail = String.Join(Environment.NewLine, If(errs.Count > 0, errs.Skip(Math.Max(0, errs.Count - 6)), lines.Skip(Math.Max(0, lines.Count - 15))))
                Dim hint = If(tail.ToLowerInvariant().Contains("out of memory") OrElse tail.Contains("alloc") OrElse tail.Contains("ErrorOutOfDeviceMemory"),
                              "Not enough memory: try a smaller size, fewer frames, or a smaller quality level." & Environment.NewLine & Environment.NewLine, "")
                Dim failure As New Exception(hint & tail)
                failure.Data("engineLog") = a.ToString() & Environment.NewLine & log.ToString()
                failure.Data("memoryDuring") = watch.Summary()
                Throw failure
            End If
        Finally
            lease?.Dispose()
            If framesDir IsNot Nothing Then Try : Directory.Delete(framesDir, True) : Catch : End Try
        End Try
        If job = "inpaint" AndAlso InpaintComposer IsNot Nothing Then
            For Each o In req.Outputs
                Try
                    InpaintComposer.Invoke(imgs(0), o, req.MaskImage)    ' smooth edges, untouched pixels stay exact
                Catch
                End Try
            Next
        End If
        ' Remember how each result was made, so it can be made again or tweaked ("Reuse settings").
        If String.IsNullOrEmpty(req.OutputPath) Then
            For i = 0 To req.Outputs.Count - 1
                SaveSettingsFor(req.Outputs(i), req, job, req.Seed + i)
            Next
        End If
        progress?.Invoke(100, "Done")
        Return out
    End Function

    '──────────────── settings of each result ────────────────
    Public Class SavedSettings
        ''' <summary>picture | video | music | voice</summary>
        Public Property Kind As String
        ''' <summary>The model's name as shown to the user.</summary>
        Public Property Model As String
        Public Property Lyrics As String
        Public Property Recipe As String
        Public Property [Variant] As String
        Public Property Task As String
        Public Property Prompt As String
        Public Property Negative As String
        Public Property Width As Integer
        Public Property Height As Integer
        Public Property Steps As Integer
        Public Property Cfg As Double
        Public Property Seed As Long
        Public Property Frames As Integer
        Public Property Strength As Double
        Public Property Fast As Boolean
        Public Property Loras As New List(Of String)()
        Public Property Inputs As New List(Of String)()
        ''' <summary>The reference voices of a video (copies kept next to it, so it can be made again).</summary>
        Public Property Voices As New List(Of String)()
        Public Property Created As DateTime
    End Class

    ''' <summary>Saves how a song or voice clip was made (its prompt), for the Library.</summary>
    Public Sub SaveInfo(output As String, kind As String, model As String, prompt As String, lyrics As String)
        Try
            Dim s As New SavedSettings With {.Kind = kind, .Model = model, .Prompt = prompt, .Lyrics = lyrics, .Created = DateTime.Now}
            File.WriteAllText(SettingsFile(output), JsonConvert.SerializeObject(s, Formatting.Indented))
        Catch
        End Try
    End Sub

    ''' <summary>Keeps the prompt file with a result that was converted (WebM → MP4).</summary>
    Public Sub MoveSettings(fromFile As String, toFile As String)
        Try
            If File.Exists(SettingsFile(fromFile)) Then File.Move(SettingsFile(fromFile), SettingsFile(toFile), True)
        Catch
        End Try
    End Sub

    Public Function SettingsFile(output As String) As String
        Return output & ".json"
    End Function

    Public Sub SaveSettingsFor(output As String, req As GenerateRequest, job As String, seed As Long)
        Try
            Dim s As New SavedSettings With {
                .Recipe = req.Recipe.Id, .Variant = req.Variant.Label, .Task = job, .Prompt = req.Prompt, .Negative = req.Negative,
                .Width = req.Width, .Height = req.Height, .Steps = req.Steps, .Cfg = req.Cfg, .Seed = seed, .Frames = req.Frames,
                .Strength = req.Strength, .Fast = req.Fast, .Loras = req.Loras.Select(Function(l) $"{l.Name}:{l.Weight}").ToList(),
                .Inputs = req.InputImages.Concat(If(String.IsNullOrEmpty(req.InputImage) OrElse req.InputImages.Contains(req.InputImage), Array.Empty(Of String)(), {req.InputImage})).ToList(),
                .Created = DateTime.Now,
                .Kind = If(req.Recipe.IsVideo, "video", "picture"), .Model = req.Recipe.Name & " · " & req.Variant.Label}
            ' (first + last picture: the last one after the first)
            If Not String.IsNullOrEmpty(req.EndImage) AndAlso Not s.Inputs.Contains(req.EndImage) Then s.Inputs.Add(req.EndImage)
            ' (the voices are temporary files: a copy stays next to the video)
            Dim n = 0
            For Each w In req.RefAudios.Where(AddressOf File.Exists)
                n += 1
                Dim keep = Path.Combine(Path.GetDirectoryName(output), Path.GetFileNameWithoutExtension(output) & $"-voice{n}.wav")
                Try
                    If Not String.Equals(Path.GetFullPath(w), Path.GetFullPath(keep), StringComparison.OrdinalIgnoreCase) Then File.Copy(w, keep, True)
                    s.Voices.Add(keep)
                Catch
                End Try
            Next
            File.WriteAllText(SettingsFile(output), JsonConvert.SerializeObject(s, Formatting.Indented))
        Catch
        End Try
    End Sub

    ''' <summary>Remembers how a result of a longer job was made (storyboards, talking videos…): for search and reuse.</summary>
    Public Sub SaveNote(output As String, req As GenerateRequest, job As String)
        If output Is Nothing OrElse req Is Nothing OrElse req.Recipe Is Nothing OrElse req.Variant Is Nothing Then Return
        SaveSettingsFor(output, req, job, req.Seed)
    End Sub

    Public Function LoadSettingsFor(output As String) As SavedSettings
        Try
            Dim f = SettingsFile(output)
            If File.Exists(f) Then Return JsonConvert.DeserializeObject(Of SavedSettings)(File.ReadAllText(f))
        Catch
        End Try
        Return Nothing
    End Function

    Private Const PosePrompt As String = "Show the subject of picture 1 in exactly the same pose, body position and camera angle as in picture 2. " &
        "Keep the identity, face, clothes and style of picture 1; use picture 2 only for the pose. "
    Private Const LayoutPrompt As String = "Keep the exact layout, composition, perspective and depth of this picture, but change its content and style to: "
    Private Const OutlinePrompt As String = "Turn this sketch or line drawing into a finished picture that follows its outlines exactly: "
    Private Const RestorePrompt As String = "Restore this photo: remove noise, scratches and blur, sharpen and fix the faces naturally while keeping " &
        "each person's identity and expression, and improve the colors. "

    ''' <summary>Set by the app (Windows): (model file, picture, output) → transparent PNG.</summary>
    Public Property BackgroundRemover As Func(Of String, String, String, Task)
    ''' <summary>Set by the app (Windows): (picture, output depth map, progress, ct).</summary>
    Public Property DepthEstimator As Func(Of String, String, Action(Of Integer, String), CancellationToken, Task)
    ''' <summary>Set by the app (Windows): (picture, output edge map).</summary>
    Public Property EdgeDetector As Action(Of String, String)

    ''' <summary>Set by the app (Windows): lets go of the background model (its memory comes back).</summary>
    Public Property ToolsRelease As Action

    ''' <summary>RAM the full background model (1024) needs while it works (measured: about 8.5 GB).</summary>
    Public Const FullCutoutRam As Long = 10L * 1024 * 1024 * 1024

    ''' <summary>
    ''' ✂ Which background model to use: the full one (1024, cleaner hair and edges, finds small things) on PCs with
    ''' 15 GB of RAM or more, else the lite one (512).
    ''' </summary>
    Public Function CutoutVariant(r As MediaRecipe, ramBytes As Long) As MediaVariant
        If r Is Nothing OrElse r.Variants.Count = 0 Then Return Nothing
        Dim full = r.Variants.FirstOrDefault(Function(v) If(v.Label, "").Contains("1024"))
        Dim lite = r.Variants.FirstOrDefault(Function(v) Not If(v.Label, "").Contains("1024"))
        If full IsNot Nothing AndAlso (ramBytes <= 0 OrElse ramBytes >= 15L * 1024 * 1024 * 1024) Then Return full
        Return If(lite, r.Variants.First())
    End Function

    ''' <summary>The background removal tool in the model list.</summary>
    Public Function CutoutRecipe() As MediaRecipe
        Return Recipes().FirstOrDefault(Function(x) x.Kind = "tool" AndAlso x.Can("remove-bg"))
    End Function

    ''' <summary>
    ''' ✂ Removes the background of one picture: a see-through PNG in the outputs folder, named after the picture.
    ''' Downloads the model the first time. The full model needs ~10 GB of free RAM: when it isn't free, the chat model
    ''' is let go first; still not enough (or it fails), the lite model does it. The model stays loaded for the next
    ''' picture (many at once); <see cref="ToolsRelease"/> lets it go.
    ''' </summary>
    Public Async Function RemoveBackgroundAsync(picture As String, progress As Action(Of Integer, String), ct As CancellationToken,
                                                Optional saveName As String = Nothing, Optional prompt As String = Nothing) As Task(Of String)
        Dim r = CutoutRecipe()
        If r Is Nothing Then Throw New Exception(Localizer.T("This tool is not in the model list."))
        If BackgroundRemover Is Nothing Then Throw New Exception("Background removal is not available here.")
        Dim v = CutoutVariant(r, HardwareInfo.Current().RamBytes)
        Dim lite = r.Variants.FirstOrDefault(Function(x) Not If(x.Label, "").Contains("1024"))
        If v IsNot lite AndAlso lite IsNot Nothing Then
            Dim free = HardwareInfo.FreeRamBytes()
            If free >= 0 AndAlso free < FullCutoutRam AndAlso AppCore.Settings.Backend = BackendKind.BuiltIn AndAlso AppCore.Engine IsNot Nothing Then
                progress?.Invoke(0, "Unloading the chat model to free memory…")
                Await AppCore.Engine.StopAsync()
                GC.Collect()
                free = HardwareInfo.FreeRamBytes()
            End If
            ' (not enough free memory even so: the lite model, which needs ~2 GB)
            If free >= 0 AndAlso free < FullCutoutRam Then v = lite
        End If
        If Not IsInstalled(r, v) Then Await DownloadAsync(r, v, progress, ct)
        ct.ThrowIfCancellationRequested()
        ModelFiles.MarkUsed("media:" & r.Id)
        Dim baseName = If(String.IsNullOrWhiteSpace(saveName), Path.GetFileNameWithoutExtension(picture), saveName)
        baseName = String.Concat(baseName.Select(Function(c) If(Path.GetInvalidFileNameChars().Contains(c), "_"c, c))).Trim()
        If baseName.Length > 60 Then baseName = baseName.Substring(0, 60)
        Dim out = Path.Combine(OutputFolder, $"{DateTime.Now:yyyyMMdd-HHmmss}-{baseName}-cutout.png")
        Dim n = 2
        While File.Exists(out)
            out = Path.Combine(OutputFolder, $"{DateTime.Now:yyyyMMdd-HHmmss}-{baseName}-cutout-{n}.png")
            n += 1
        End While
        progress?.Invoke(30, "Removing the background…")
        ' (a phone photo stored sideways with a note to turn it: turned first, so the cutout stands upright)
        Dim original = picture
        picture = ImageTools.UprightCopy(original, Path.Combine(Path.GetTempPath(), "LocalMind-pictures"))
        Dim turned = Not String.Equals(picture, ImageTools.AsPng(original), StringComparison.OrdinalIgnoreCase)
        Dim fullFailed = False
        Dim failure As Exception = Nothing
        Try
            Await BackgroundRemover(LocalPath(v), picture, out)
        Catch ex As Exception When v IsNot lite AndAlso lite IsNot Nothing AndAlso Not ct.IsCancellationRequested
            ' (the full model couldn't run, e.g. out of memory: the lite one does it)
            fullFailed = True
        Catch ex As Exception
            failure = ex
        End Try
        If fullFailed Then
            Try
                ToolsRelease?.Invoke()
                GC.Collect()
                v = lite
                If Not IsInstalled(r, v) Then Await DownloadAsync(r, v, progress, ct)
                progress?.Invoke(30, "Removing the background…")
                Await BackgroundRemover(LocalPath(v), picture, out)
            Catch ex As Exception
                failure = ex
            End Try
        End If
        If turned Then
            Try
                File.Delete(picture)
            Catch
            End Try
        End If
        If failure IsNot Nothing Then Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw()
        SaveSettingsFor(out, New GenerateRequest With {.Recipe = r, .Variant = v, .Task = "remove-bg", .Prompt = If(String.IsNullOrWhiteSpace(prompt), Path.GetFileName(original), prompt),
                                                        .InputImages = New List(Of String) From {original}, .InputImage = original}, "remove-bg", 0)
        progress?.Invoke(100, "Done")
        Return out
    End Function

    ''' <summary>Non-diffusion tools (background removal).</summary>
    Private Async Function RunToolAsync(req As GenerateRequest, progress As Action(Of Integer, String), ct As CancellationToken) As Task(Of String)
        ' (face repair is a part of the chat's zoom, not a tool of its own)
        If req.Recipe IsNot Nothing AndAlso Not req.Recipe.Can("remove-bg") Then Throw New Exception(Localizer.T("This tool works inside the chat's 🔍 zoom: attach a photo and write e.g. 'zoom in on the man's face'."))
        Dim pic = req.InputImages.FirstOrDefault(Function(f) Not String.IsNullOrEmpty(f) AndAlso File.Exists(f))
        If pic Is Nothing Then Throw New Exception(Localizer.T("Choose the picture first (click the picture box)."))
        Try
            Dim out = Await RemoveBackgroundAsync(pic, progress, ct, prompt:=req.Prompt)
            req.Outputs = New List(Of String) From {out}
            Return out
        Finally
            ' (one picture: the model's memory comes back right away)
            ToolsRelease?.Invoke()
        End Try
    End Function

    Private Async Function DownloadFilesAsync(files As List(Of MediaFile), progress As Action(Of Integer, String), ct As CancellationToken) As Task
        Dim total = Math.Max(1L, files.Sum(Function(f) f.Size))
        Dim before As Long = 0
        For Each f In files.Where(Function(x) Not IsPresent(x))
            Dim url = $"https://huggingface.co/{f.Repo}/resolve/main/" & String.Join("/", f.Path.Split("/"c).Select(AddressOf Uri.EscapeDataString))
            Dim b = before
            Await Downloader.DownloadFileAsync(url, LocalPath(f), AppCore.Settings.HuggingFaceToken,
                Sub(done, size, speed) progress?.Invoke(CInt((b + done) * 100 \ total),
                    $"{IO.Path.GetFileName(f.Path)}  {Downloader.FormatBytes(b + done)} / {Downloader.FormatBytes(total)}  ·  {Downloader.FormatBytes(CLng(speed))}/s"),
                ct, f.Size)
            before += f.Size
        Next
    End Function

    ''' <summary>Set by the app (Windows): blends an inpainted result back into the original through a softened mask.</summary>
    Public Property InpaintComposer As Action(Of String, String, String)

    ''' <summary>What to do when the caller did not say: decided by the inputs and what the model can do.</summary>
    Public Function GuessTask(r As MediaRecipe, hasImage As Boolean, hasMask As Boolean, hasVideo As Boolean) As String
        If r.IsUpscaler Then Return "upscale"
        If hasVideo AndAlso r.Can("video-edit") Then Return "video-edit"
        If hasImage AndAlso hasMask AndAlso r.Can("inpaint") Then Return "inpaint"
        If hasImage Then
            If r.IsVideo Then Return If(Not r.Can("animate") AndAlso r.Can("reference"), "reference", "animate")
            If r.Can("edit") Then Return "edit"
            If r.Can("restyle") Then Return "restyle"
        End If
        Return "create"
    End Function

    Private Function Q(s As String) As String
        Return """" & If(s, "").Replace("""", "\""") & """"
    End Function

    Public Sub Cancel()
        Try
            If _proc IsNot Nothing AndAlso Not _proc.HasExited Then _proc.Kill(True)
        Catch
        End Try
    End Sub
End Module
