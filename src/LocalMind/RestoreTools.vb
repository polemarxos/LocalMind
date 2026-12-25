Imports System.IO
Imports System.Text.RegularExpressions
Imports System.Threading
Imports LocalMind.PastTintCore

''' <summary>
''' 🩹 Photo restoration in the chat, done by PastTint's code (folder Restore, namespace PastTintCore): "fix my photo",
''' "επιδιόρθωσε την παλιά φωτογραφία", "χρωμάτισέ την". Scratches and tears filled, faces repaired, tones corrected,
''' black-and-white or faded photos coloured, optionally enlarged 2× / 4×. Also the setup of ONNX Runtime that every
''' ONNX model in LocalMind uses (the DirectML build, as PastTint, downloaded the first time).
''' </summary>
Public Module RestoreTools
    ' (matched on BatchPictures.Words: lower case, no accents, final ς = σ)
    Private ReadOnly RestoreWords As New Regex(
        "\b(restore|restoration|repair|retouch|fix|bring back|revive)\b[^.!?\n]{0,40}\b(photos?|pictures?|images?|pics?|portraits?|scans?)\b|" &
        "\bcolou?ri[sz](e|ing)\b|\badd colou?rs?\b|\b(black and white|b&w|sepia)\b[^.!?\n]{0,30}\b(to|into|in) colou?r|" &
        "αποκαταστ|επιδιορθ|\bδιορθωσ\w*[^.!?\n]{0,30}(φωτογραφ|εικον|φωτο\b|πορτρετ)|(φωτογραφ|εικον|φωτο\b)\w*[^.!?\n]{0,30}\b(διορθωσ|επιδιορθ)|" &
        "\bφτιαξ\w*\s+(μου\s+)?(τη|την|τισ|αυτη|αυτην|αυτεσ)\s+(παλι\w*\s+)?(φωτογραφ|φωτο|εικον)\w*\s*($|[.!,;]|και\b|που\b)|" &
        "\bχρωματισ|\bβαλ\w*[^.!?\n]{0,15}\bχρωμα(τα)?\b|ασπρομαυρ\w*[^.!?\n]{0,30}(σε\s+χρωμα|εγχρωμ)",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ' (signs of an old or damaged photo: only with something to do about them — "what year is this old photo from?" is a question)
    Private ReadOnly DamageWords As New Regex(
        "\bold (photo|picture|image|portrait|scan)s?\b|\bscratch(es|ed)?\b|\b(tears?|torn|creases?|stains?|dust)\b|\bdamaged\b|" &
        "\bπαλι\w*\s+(φωτογραφ|εικον|φωτο\b)|γρατζουν|γρατσουν|σκισ\w*|τσακισ\w*|λεκ(εσ|εδ)|σκον\w*|χαλασμεν|φθαρμεν|κατεστραμμεν",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)
    Private ReadOnly DoWords As New Regex(
        "\b(fix|repair|remove|clean|get rid|restore|retouch|erase|improve|enhance)\w*|\bβγαλ|\bδιορθ|\bφτιαξ|\bκαθαρισ|\bαφαιρ|\bσβησ|\bεπιδιορθ|\bαποκαταστ|\bβελτιωσ",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ' (a colour named: "colour the wall red" / "χρωμάτισε τον τοίχο κόκκινο" is an edit, not colouring an old photo)
    Private ReadOnly NamedColour As New Regex(
        "\b(red|blue|green|yellow|pink|purple|orange|brown|gr[ae]y|gold|silver)\b|κοκκιν|\bμπλε\b|πρασιν|κιτριν|\bροζ\b|\bμωβ\b|πορτοκαλ|\bκαφε\b|\bγκρι\b|χρυσ|ασημ",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ' "keep it black and white", "don't colour it"
    Private ReadOnly NoColourWords As New Regex(
        "\b(no|without|don'?t|do not)\b[^.!?\n]{0,20}\bcolou?r|\bkeep (it|them)?\s*(black and white|b&w|in black)|" &
        "χωρισ\s+(χρωμα|χρωματισμο)|μην\s+(τη|την|τισ|το|τα)?\s*χρωματισ|να\s+μεινει\s+ασπρομαυρ|ασπρομαυρ\w*\s+να\s+μεινει",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ' "colour it" alone: the colours even if the photo has some (a faded one is coloured anew anyway)
    Private ReadOnly ColourOnlyWords As New Regex("\bcolou?ri[sz]e|\badd colou?rs?\b|χρωματισ|βαλ\w*[^.!?\n]{0,15}χρωματα", RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ''' <summary>Does the message ask to restore (or colour) a photo?</summary>
    Public Function AsksRestore(text As String) As Boolean
        Dim t = BatchPictures.Words(text)
        If NamedColour.IsMatch(t) Then Return False
        Return RestoreWords.IsMatch(t) OrElse (DamageWords.IsMatch(t) AndAlso DoWords.IsMatch(t))
    End Function

    ''' <summary>What to do: PastTint's automatic recipe, with the size and colour the user asked for.</summary>
    Public Function RecipeFor(text As String) As Recipe
        Dim t = BatchPictures.Words(text)
        Dim r As New Recipe()
        Dim f = ZoomTools.FactorAsked(text)
        If f = 2 OrElse f = 4 Then r.Scale = f
        If f = 8 Then r.Scale = 4
        If NoColourWords.IsMatch(t) Then r.Colorize = False
        r.Fix()
        Return r
    End Function

    ''' <summary>Only colours asked for ("χρωμάτισέ την"): a photo that already has colours is coloured anyway.</summary>
    Public Function AsksColour(text As String) As Boolean
        Dim t = BatchPictures.Words(text)
        Return ColourOnlyWords.IsMatch(t) AndAlso Not NoColourWords.IsMatch(t)
    End Function

    ''' <summary>PastTint's files (models, ONNX Runtime) live in Models\Restore.</summary>
    Public Sub Setup()
        If String.IsNullOrEmpty(_base) Then
            _base = Path.Combine(Path.GetDirectoryName(MediaStudio.Folder), "Restore")
            Directory.CreateDirectory(_base)
            Paths.BaseDir = _base
        End If
        Lang.Greek = Localizer.Language = "el"
    End Sub
    Private _base As String

    Private ReadOnly _onnxLock As New Object()
    Private _onnxReady As Boolean

    ''' <summary>
    ''' Makes ONNX Runtime ready before any ONNX model runs (background removal, depth, faces, restoration). On Windows
    ''' LocalMind uses the DirectML build, as PastTint: downloaded the first time (about 30 MB) into Models\Restore\tools.
    ''' The test runner can use the one next to it (LM_ONNX_BESIDE=1).
    ''' </summary>
    Public Sub EnsureOnnx()
        If _onnxReady Then Return
        SyncLock _onnxLock
            If _onnxReady Then Return
            ' (always the downloaded one: an onnxruntime.dll that an older LocalMind left next to the program is newer and has no
            ' DirectML, and with 1.29 and later DDColor stops on the processor)
            If OperatingSystem.IsWindows() AndAlso Environment.GetEnvironmentVariable("LM_ONNX_BESIDE") <> "1" Then
                Setup()
                PastTintCore.Downloader.EnsureAsync({"onnxruntime", "directml"}, Nothing, CancellationToken.None).GetAwaiter().GetResult()
                Engines.UseOnnx()
            End If
            _onnxReady = True
        End SyncLock
    End Sub

    ''' <summary>PastTint's networks: on the graphics card (kept loaded with 9 GB or more), else the processor.</summary>
    Public Function NewNets() As Nets
        Setup()
        EnsureOnnx()
        Dim g = Card()
        Return New Nets(If(g Is Nothing, -1, g.Index), g IsNot Nothing AndAlso g.VramGb >= 9)
    End Function

    ''' <summary>The graphics card for the restoration (DirectML), or Nothing for the processor.</summary>
    Public Function Card() As GpuInfo
        If Not OperatingSystem.IsWindows() Then Return Nothing
        Return Gpu.Choose("auto")
    End Function

    ''' <summary>
    ''' Restores one photo with PastTint's steps and saves it in the outputs folder, named after the photo
    ''' ("grandma.jpg" → "…-grandma-restored.jpg", with the photo's camera data). <paramref name="nets"/> can be kept for the
    ''' next photo (many at once); the files the recipe needs are downloaded first.
    ''' </summary>
    Public Async Function RestoreAsync(picture As String, named As String, recipe As Recipe, nets As Nets, colourAnyway As Boolean, typed As String,
                                       progress As Action(Of Integer, String), ct As CancellationToken) As Task(Of (File As String, Mono As Boolean, Coloured As Boolean))
        Setup()
        EnsureOnnx()
        ' (ONNX Runtime itself is ready already: EnsureOnnx)
        Dim need = recipe.Needs(nets.OnGpu).Where(Function(id) id <> "onnxruntime" AndAlso id <> "directml").Distinct().ToArray()
        Await PastTintCore.Downloader.EnsureAsync(need, Sub(p)
                                                            If p Is Nothing OrElse p.Total <= 0 Then Return
                                                            progress?.Invoke(CInt(p.Done * 100L \ Math.Max(1L, p.Total)),
                                                                             If(p.Checking, Localizer.T("Checking the download…"),
                                                                                Downloader.ProgressText(p.Title, p.Done, p.Total, p.BytesPerSecond)))
                                                        End Sub, ct)
        ct.ThrowIfCancellationRequested()
        Dim result = Await Task.Run(Function()
                                        Dim pic = PhotoFiles.Load(picture)
                                        Dim w As New Work(pic, recipe)
                                        ' (asked for colours: a photo that has some is coloured anew too)
                                        If colourAnyway AndAlso Not w.Mono Then w.Recipe.Colorize = True
                                        w.Run(nets, Sub(s) progress?.Invoke(CInt(Math.Round(s.Fraction * 100)), s.Text), ct)
                                        Return (w.Result(), w.Mono, w.Recipe.Colorize, w.ResultScale)
                                    End Function, ct)
        Dim stem = String.Concat(Path.GetFileNameWithoutExtension(If(named, picture)).Select(Function(c) If(Path.GetInvalidFileNameChars().Contains(c), "_"c, c))).Trim()
        If stem.Length > 50 Then stem = stem.Substring(0, 50)
        Dim ext = If(Path.GetExtension(If(named, picture)).ToLowerInvariant() = ".png", ".png", ".jpg")
        Dim out = Path.Combine(MediaStudio.OutputFolder, $"{DateTime.Now:yyyyMMdd-HHmmss}-{stem}-restored{ext}")
        Dim n = 2
        While File.Exists(out)
            out = Path.Combine(MediaStudio.OutputFolder, $"{DateTime.Now:yyyyMMdd-HHmmss}-{stem}-restored-{n}{ext}")
            n += 1
        End While
        PhotoFiles.Save(result.Item1, out, picture, result.Item4)
        ' (the Library shows what made it)
        MediaStudio.SaveInfo(out, "picture", "PastTint · " & Localizer.T("Photo restored"), If(typed, ""), Nothing)
        Return (out, result.Item2, result.Item3)
    End Function
End Module
