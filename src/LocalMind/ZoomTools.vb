Imports System.Drawing
Imports System.Globalization
Imports System.Text
Imports System.Text.RegularExpressions
Imports Newtonsoft.Json.Linq

''' <summary>
''' 🔍 Zoom by words: "zoom in on the moon", "ζούμαρε τον άνθρωπο με το μαύρο σακάκι". What the message asks, the box a
''' vision model (Qwen2.5-VL) gives for it, the part of the real photo to cut (with a margin) and how many times to
''' enlarge it, and the answer. The enlarging itself cleans (4x-Nomos8kSC); nothing is drawn in that isn't there,
''' unless "maximum detail" is asked.
''' </summary>
Public Module ZoomTools
    ''' <summary>Qwen2.5-VL reads pictures in 28-pixel blocks: a picture of at most this many pixels is not resized again.</summary>
    Public Const VisionMaxPixels As Integer = 1280 * 28 * 28
    ''' <summary>The longest side of a zoomed result (larger is scaled down).</summary>
    Public Const MaxResultSide As Integer = 4096

    ' (all matched on BatchPictures.Words: lower case, no accents, final ς = σ)
    Private ReadOnly ZoomWords As New Regex(
        "\bzoom(s|ed|ing)?\b|\bclose[- ]?ups?\b|\bmagnif(y|ies|ied)\b|\benhance\b|\bupscale\b|\benlarge\b|\bget closer\b|\bcloser look\b|" &
        "ζουμ|μεγεθυν|κοντινο|πιο κοντα|απο κοντα|καθαρισε\s+(το|τη|την|τον)\b",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ' A zoom effect in a video, not a picture
    Private ReadOnly VideoWords As New Regex("\bvideo|\banimat|βιντεο|κινουμεν|κινηση", RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ' "let me show you where", "θα σου δείξω", "να διαλέξω εγώ", "with the mouse"
    Private ReadOnly PickWords As New Regex(
        "\b(let me|i'?ll|i will|i want to|i'd like to|can i)\s+(show|pick|choose|select|mark|draw|point)\b|\bshow you where\b|\bmanually\b|\bwith the mouse\b|" &
        "(θα|να)\s+σου\s+(δειξω|δειχνω)|(να|θα)\s+(το\s+|την\s+|τον\s+)?(διαλεξω|επιλεξω|δειξω|σημαδεψω|σημειωσω)|μονοσ\s+μου|με\s+το\s+ποντικι|χειροκινητ|" &
        "\bselect(ed)?\s+(an\s+|the\s+)?(area|part|region|spot)\b|\b(area|part|region|spot)\s+(that\s+)?i\s+(select|choose|pick|mark)|\bmark(ed)?\s+(an\s+|the\s+)?(area|part|region|spot)\b|" &
        "επιλεγμεν\w*\s+(περιοχ|σημει|κομματ)|(περιοχ\w*|σημειο|κομματι)\s+που\s+(θα\s+)?(επιλεξω|διαλεξω|δειξω|σημαδεψω|σημειωσω)|επελεξα|σημαδεψα",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ' "show me where you'll zoom (first)": the box is shown to be checked before zooming
    Private ReadOnly PreviewWords As New Regex(
        "\bshow me (where|first|the area)\b|\bbefore (you )?zoom|\blet me (see|check|confirm)\b|δειξε\s+μου\s+(που|πρωτα|την περιοχη)|πριν\s+(κανεισ\s+)?(το\s+)?ζουμ",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ' "make the whole picture bigger": no part to find
    Private ReadOnly WholeWords As New Regex(
        "^\W*(please\s+)?(zoom|enhance|upscale|enlarge|magnify)(\s+(in|it|this|that|the|my|on|in on))*(\s+(picture|photo|image|pic))?\W*(please)?\W*$|" &
        "\b(whole|entire|full)\s+(picture|photo|image)\b|\b(the|this|my)\s+(picture|photo|image)\s+(bigger|larger)\b|" &
        "^\W*(μεγεθυνε|ζουμαρε|ζουμαρισε|καθαρισε)(\s+(την|τη|αυτη|αυτην|ολη|ολοκληρη|τη\s+φωτογραφια|την\s+φωτογραφια|την\s+εικονα|τη\s+εικονα|τη\s+φωτο|την\s+φωτο))*\W*$|" &
        "\bολη\s+την\s+(εικονα|φωτογραφια|φωτο)\b|\bολοκληρη\s+την\s+(εικονα|φωτογραφια|φωτο)\b",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ' "with maximum detail": a last pass with the picture edit model (draws in fine detail)
    Private ReadOnly MaxDetailWords As New Regex(
        "\b(max(imum)?|most|full|extra|best|high(est)?)\s+(detail|details|quality)\b|\bas (detailed|sharp) as possible\b|" &
        "μεγιστη\s+λεπτομερεια|μεγιστη\s+ποιοτητα|περισσοτερη\s+λεπτομερεια|πολυ\s+λεπτομερ|οσο\s+πιο\s+(λεπτομερ|καθαρ)",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ' A person (faces get their own repair)
    Private ReadOnly PersonWords As New Regex(
        "\b(person|people|man|men|woman|women|guy|girl|boy|child|children|kid|face|faces|someone|lady|gentleman|player|driver|crowd|he|she|him|her)\b|" &
        "ανθρωπ|ατομ|αντρα|ανδρα|αντρεσ|γυναικ|κοριτσ|αγορ|παιδ|προσωπ|φατσ|κυρι|οδηγ|παικτ|κοσμο",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ' Text in the picture (a plate, a sign): read carefully, AI may draw letters that aren't there
    Private ReadOnly TextWords As New Regex(
        "\b(plate|plates|sign|text|writing|letters|number|numbers|label|logo|screen|document)\b|πινακιδ|ταμπελ|επιγραφ|κειμεν|γραμματ|αριθμ|νουμερ|ετικετ|οθονη|εγγραφ",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ' A correction after a zoom: "no, the left one", "όχι, πιο πάνω"
    Private ReadOnly CorrectionWords As New Regex(
        "^\W*(no|nope|not that|wrong|other|instead)\b|\b(the )?(left|right|other|top|bottom|upper|lower|middle|bigger|smaller|first|second|third|last) (one|man|woman|person|car|face)?\b|\bmore (to the )?(left|right|up|down)\b|\bhigher\b|\blower\b|" &
        "^\W*(οχι|λαθοσ|αλλο|αλλη|αλλον)\b|αριστερ|δεξι|\bπιο\s+(πανω|κατω|μεσα|εξω|μεγαλ|μικρ)|\bπανω\b|\bκατω\b|\bτον\s+αλλο|\bτην\s+αλλη|\bτο\s+αλλο|πρωτο|δευτερ|τριτ|τελευται",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ' 🔍 "upscale the photo", "μεγάλωσε την εικόνα", "10 MP": the whole picture bigger (SeedVR2), not a zoom on a part
    Private ReadOnly UpscaleWords As New Regex(
        "\bupscal\w*|\bhigher[- ]res\w*|\bhi-?res\b|\bresolution\b|\bsuper[- ]?res\w*|\d\s*mp\b|megapix|αναλυσ|μεγαπιξελ",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)
    Private ReadOnly BiggerWords As New Regex("\b(bigger|larger)\b|μεγαλωσ|μεγαλυτερ|πιο\s+μεγαλ", RegexOptions.Compiled Or RegexOptions.CultureInvariant)
    Private ReadOnly EnlargeVerbWords As New Regex("\benlarg\w*|μεγεθυν", RegexOptions.Compiled Or RegexOptions.CultureInvariant)
    ' (a zoom on a part: "zoom", "close-up", "κοντινό")
    Private ReadOnly ZoomOnlyWords As New Regex(
        "\bzoom|\bclose[- ]?ups?\b|\bcloser\b|\bmagnif|ζουμ|κοντινο|πιο κοντα|απο κοντα",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)
    Private ReadOnly PictureWords As New Regex(
        "\b(picture|pictures|photo|photos|image|images|pic|pics|wallpaper)\b|εικον|φωτογραφ|\bφωτο\b|ταπετσαρι",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)
    Private ReadOnly MpWords As New Regex("(\d+(?:[.,]\d+)?)\s*(?:mp\b|mpx\b|megapixels?|μεγαπιξελ)", RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ''' <summary>
    ''' The whole picture made bigger ("upscale the photo", "μεγάλωσε την εικόνα 2x", "κάν' την 10 MP"): enlarged with
    ''' 4x-Nomos8kSC and SeedVR2, not a zoom. "Zoom" or "close-up" words, or a part named ("μεγέθυνε το φεγγάρι"), stay a zoom.
    ''' </summary>
    Public Function AsksEnlarge(text As String) As Boolean
        Dim t = BatchPictures.Words(text)
        If ZoomOnlyWords.IsMatch(t) OrElse VideoWords.IsMatch(t) OrElse PickWords.IsMatch(t) OrElse PreviewWords.IsMatch(t) Then Return False
        ' ("upscale", "higher resolution", "10 MP": always the whole picture)
        If UpscaleWords.IsMatch(t) Then Return True
        ' (the rest without "2x" / "10 MP": "μεγέθυνε την εικόνα 2x" is the whole picture, "μεγέθυνε το φεγγάρι 2x" a zoom)
        Dim rest = MpWords.Replace(FactorWords.Replace(t, " "), " ").Trim()
        If BiggerWords.IsMatch(t) AndAlso (PictureWords.IsMatch(t) OrElse WholeWords.IsMatch(rest) OrElse
                                           Regex.IsMatch(rest, "^\W*(make\s+)?(it|this|them)?\s*(bigger|larger)\W*$|^\W*μεγαλωσε(\s+(την|τη|τισ|το|τα))?\W*$")) Then Return True
        Return EnlargeVerbWords.IsMatch(t) AndAlso (WholeWords.IsMatch(rest) OrElse Regex.IsMatch(rest, "^\W*(enlarge|μεγεθυνε)(\s+(it|this|them|την|τη|τισ|το|τα))?\W*$"))
    End Function

    ' ✨ "enhance and enlarge", "βελτίωσε και μεγάλωσε": the picture edit model goes over it first, then it is enlarged
    Private ReadOnly EnhanceWords As New Regex(
        "\benhanc\w*|\bimprov\w*|\bsharpen\w*|\bclean\s*(it\s+|this\s+|the\s+\w+\s+)?up\b|\bfix\w*|\brestor\w*|\bretouch\w*|\bdenois\w*|\b(better|best|higher)\s+quality\b|\bmore\s+detail|" &
        "βελτιωσ|καθαρισ|διορθωσ|επιδιορθ|αποκαταστ|πιο\s+καθαρ|ευκρινει|ευκρινη|λεπτομερει|ποιοτητα",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ''' <summary>With the enlarging, an AI pass first ("enhance image and enlarge to 12 MP", "βελτίωσε την και μεγάλωσέ την").</summary>
    Public Function AsksEnhance(text As String) As Boolean
        Dim t = BatchPictures.Words(text)
        Return EnhanceWords.IsMatch(t) OrElse MaxDetailWords.IsMatch(t)
    End Function

    ''' <summary>The megapixels asked for ("10 MP"), or 0.</summary>
    Public Function MegapixelsAsked(text As String) As Double
        Dim m = MpWords.Match(BatchPictures.Words(text))
        If Not m.Success Then Return 0
        Dim v As Double
        Return If(Double.TryParse(m.Groups(1).Value.Replace(","c, "."c), NumberStyles.Float, CultureInfo.InvariantCulture, v), v, 0)
    End Function

    ''' <summary>
    ''' The size to enlarge to: the megapixels asked for (at most 64 MP), else the factor asked for, else 4× — at most 16 MP
    ''' without megapixels asked. Never smaller than the picture.
    ''' </summary>
    Public Function EnlargeTarget(w As Integer, h As Integer, text As String) As Size
        If w <= 0 OrElse h <= 0 Then Return Size.Empty
        Dim px = CDbl(w) * h
        Dim mp = MegapixelsAsked(text)
        Dim k As Double
        If mp > 0 Then
            k = Math.Sqrt(Math.Min(64, mp) * 1_000_000 / px)
        Else
            Dim f = FactorAsked(text)
            k = Math.Min(If(f > 0, f, 4), Math.Sqrt(16_000_000 / px))
        End If
        k = Math.Max(1, k)
        Return New Size(CInt(Math.Round(w * k)), CInt(Math.Round(h * k)))
    End Function

    ' "8x", "x4", "4 φορές"
    Private ReadOnly FactorWords As New Regex("\b(?:x\s?([248])|([248])\s?x|([248])\s?(?:times|φορεσ))\b", RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    ''' <summary>Does the message ask to zoom in on (a part of) a picture?</summary>
    Public Function AsksZoom(text As String) As Boolean
        Dim t = BatchPictures.Words(text)
        Return ZoomWords.IsMatch(t) AndAlso Not VideoWords.IsMatch(t)
    End Function

    ''' <summary>The user wants to mark the area themselves (the area window opens).</summary>
    Public Function AsksToPick(text As String) As Boolean
        Return PickWords.IsMatch(BatchPictures.Words(text))
    End Function

    ''' <summary>The user wants to see (and can change) the area before the zoom.</summary>
    Public Function AsksPreview(text As String) As Boolean
        Return PreviewWords.IsMatch(BatchPictures.Words(text))
    End Function

    ''' <summary>The whole picture, not a part of it ("enlarge the picture", "ζούμαρε").</summary>
    Public Function AsksWhole(text As String) As Boolean
        Return WholeWords.IsMatch(BatchPictures.Words(text))
    End Function

    Public Function AsksMaxDetail(text As String) As Boolean
        Return MaxDetailWords.IsMatch(BatchPictures.Words(text))
    End Function

    Public Function MentionsPerson(text As String) As Boolean
        Return PersonWords.IsMatch(BatchPictures.Words(text))
    End Function

    Public Function MentionsText(text As String) As Boolean
        Return TextWords.IsMatch(BatchPictures.Words(text))
    End Function

    ''' <summary>A short message that corrects the last zoom ("no, the left one").</summary>
    Public Function IsCorrection(text As String) As Boolean
        Dim t = BatchPictures.Words(text).Trim()
        Return t.Length > 0 AndAlso t.Split({" "c}, StringSplitOptions.RemoveEmptyEntries).Length <= 12 AndAlso CorrectionWords.IsMatch(t)
    End Function

    ''' <summary>The zoom asked for (2, 4 or 8), or 0 for "as needed".</summary>
    Public Function FactorAsked(text As String) As Integer
        Dim m = FactorWords.Match(BatchPictures.Words(text))
        If Not m.Success Then Return 0
        Return Integer.Parse(m.Groups(1).Value & m.Groups(2).Value & m.Groups(3).Value, CultureInfo.InvariantCulture)
    End Function

    ''' <summary>The size to give the vision model: both sides multiples of 28, at most <see cref="VisionMaxPixels"/>, shape kept.</summary>
    Public Function VisionSize(w As Integer, h As Integer) As Size
        If w <= 0 OrElse h <= 0 Then Return New Size(28, 28)
        Dim scale = Math.Min(1.0, Math.Sqrt(VisionMaxPixels / (CDbl(w) * h)))
        Dim nw = Math.Max(28, CInt(Math.Floor(w * scale / 28)) * 28)
        Dim nh = Math.Max(28, CInt(Math.Floor(h * scale / 28)) * 28)
        Return New Size(nw, nh)
    End Function

    ''' <summary>
    ''' The question for the vision model: where is what the user asked for, as boxes in JSON. The user's words go in as
    ''' they are (any language); an earlier request comes first when this one corrects it.
    ''' </summary>
    Public Function LocatePrompt(request As String, Optional earlier As String = Nothing) As String
        Dim sb As New StringBuilder()
        sb.Append("The user wants to zoom in on part of this picture. ")
        If Not String.IsNullOrWhiteSpace(earlier) Then
            sb.Append("Their first request was: """).Append(earlier.Trim()).Append(""". Now they correct it: """).Append(request.Trim()).Append(""". ")
        Else
            sb.Append("Their request (it may be in Greek or another language): """).Append(request.Trim()).Append(""". ")
        End If
        sb.Append("Find the thing they mean and output its bounding box. If several things match, output each of them. ")
        sb.Append("Output only JSON: [{""bbox_2d"": [x1, y1, x2, y2], ""label"": ""<what it is, in a few English words>""}]. ")
        sb.Append("If it is not in the picture, output [].")
        Return sb.ToString()
    End Function

    ''' <summary>The question for the faces in a zoomed picture.</summary>
    Public Const FacesPrompt As String = "Output the bounding box of every human face in this picture as JSON: [{""bbox_2d"": [x1, y1, x2, y2], ""label"": ""face""}]. If there is none, output []."

    ''' <summary>
    ''' The boxes in the vision model's answer, in the original picture's pixels. The answer's numbers are pixels of the
    ''' picture it was given (<paramref name="seen"/>); boxes are put in order, cleaned and clamped, tiny ones dropped.
    ''' </summary>
    Public Function ParseBoxes(reply As String, seen As Size, original As Size) As List(Of (Box As Rectangle, Label As String))
        Dim found As New List(Of (Box As Rectangle, Label As String))()
        If String.IsNullOrWhiteSpace(reply) OrElse seen.Width <= 0 OrElse seen.Height <= 0 Then Return found
        Dim sx = original.Width / CDbl(seen.Width), sy = original.Height / CDbl(seen.Height)
        Dim add = Sub(x1 As Double, y1 As Double, x2 As Double, y2 As Double, label As String)
                      Dim a = Math.Min(x1, x2), b = Math.Min(y1, y2), c = Math.Max(x1, x2), d = Math.Max(y1, y2)
                      ' (0–1 numbers: a fraction of the picture)
                      If c <= 1.0001 AndAlso d <= 1.0001 Then a *= seen.Width : c *= seen.Width : b *= seen.Height : d *= seen.Height
                      Dim r = Rectangle.FromLTRB(CInt(Math.Round(a * sx)), CInt(Math.Round(b * sy)), CInt(Math.Round(c * sx)), CInt(Math.Round(d * sy)))
                      r.Intersect(New Rectangle(0, 0, original.Width, original.Height))
                      If r.Width >= 4 AndAlso r.Height >= 4 AndAlso Not found.Any(Function(f) Overlap(f.Box, r) > 0.85) Then found.Add((r, If(label, "").Trim()))
                  End Sub
        ' 1. JSON, as asked (also inside ```json … ```)
        Dim i = reply.IndexOf("["c)
        Dim j = reply.LastIndexOf("]"c)
        If i >= 0 AndAlso j > i Then
            Try
                Dim tok = JToken.Parse(reply.Substring(i, j - i + 1))
                Dim items As IEnumerable(Of JToken) = If(TypeOf tok Is JArray AndAlso CType(tok, JArray).All(Function(x) x.Type = JTokenType.Integer OrElse x.Type = JTokenType.Float),
                                                        {New JObject(New JProperty("bbox_2d", tok))}, CType(tok, JArray))
                For Each it In items
                    Dim bb As JToken = Nothing
                    If TypeOf it Is JObject Then
                        bb = If(it("bbox_2d"), If(it("bbox"), it("box")))
                    ElseIf TypeOf it Is JArray Then
                        bb = it
                    End If
                    If bb Is Nothing OrElse bb.Type <> JTokenType.Array OrElse bb.Count() < 4 Then Continue For
                    add(bb(0).Value(Of Double)(), bb(1).Value(Of Double)(), bb(2).Value(Of Double)(), bb(3).Value(Of Double)(),
                        If(TypeOf it Is JObject, it.Value(Of String)("label"), Nothing))
                Next
                If found.Count > 0 Then Return found
            Catch
            End Try
        End If
        ' 2. Any "x1, y1, x2, y2" in the text (an answer that ignored the format)
        For Each m As Match In Regex.Matches(reply, "(\d+(?:\.\d+)?)\s*,\s*(\d+(?:\.\d+)?)\s*,\s*(\d+(?:\.\d+)?)\s*,\s*(\d+(?:\.\d+)?)")
            add(Double.Parse(m.Groups(1).Value, CultureInfo.InvariantCulture), Double.Parse(m.Groups(2).Value, CultureInfo.InvariantCulture),
                Double.Parse(m.Groups(3).Value, CultureInfo.InvariantCulture), Double.Parse(m.Groups(4).Value, CultureInfo.InvariantCulture), Nothing)
        Next
        Return found
    End Function

    ''' <summary>How much of the smaller of two boxes the other covers (0–1).</summary>
    Public Function Overlap(a As Rectangle, b As Rectangle) As Double
        Dim i = Rectangle.Intersect(a, b)
        If i.IsEmpty Then Return 0
        Return i.Width * CDbl(i.Height) / Math.Max(1.0, Math.Min(a.Width * CDbl(a.Height), b.Width * CDbl(b.Height)))
    End Function

    ''' <summary>
    ''' The part of the photo to cut for a box: the box with a margin (15 % each side), at least 64 pixels, kept inside the
    ''' picture.
    ''' </summary>
    Public Function CropArea(box As Rectangle, picture As Size, Optional margin As Double = 0.15) As Rectangle
        Dim mx = CInt(Math.Round(box.Width * margin)), my = CInt(Math.Round(box.Height * margin))
        Dim r = Rectangle.FromLTRB(box.Left - mx, box.Top - my, box.Right + mx, box.Bottom + my)
        ' (at least 64 × 64, grown around the middle)
        If r.Width < 64 Then r.Inflate((64 - r.Width + 1) \ 2, 0)
        If r.Height < 64 Then r.Inflate(0, (64 - r.Height + 1) \ 2)
        ' (pushed back inside when it sticks out on one side, then cut to the picture)
        If r.Left < 0 Then r.Offset(-r.Left, 0)
        If r.Top < 0 Then r.Offset(0, -r.Top)
        If r.Right > picture.Width Then r.Offset(picture.Width - r.Right, 0)
        If r.Bottom > picture.Height Then r.Offset(0, picture.Height - r.Bottom)
        r.Intersect(New Rectangle(0, 0, picture.Width, picture.Height))
        Return r
    End Function

    ''' <summary>
    ''' How many 4× passes of the enlarger: one, or two when the part is small (its longest side under 400 pixels) or 8× is
    ''' asked. 2× is one pass, scaled down after.
    ''' </summary>
    Public Function Passes(crop As Size, asked As Integer) As Integer
        If asked = 8 Then Return 2
        If asked = 2 OrElse asked = 4 Then Return 1
        Return If(Math.Max(crop.Width, crop.Height) < 400, 2, 1)
    End Function

    ''' <summary>The final size of the result: the part × the zoom, at most <see cref="MaxResultSide"/> on its longest side.</summary>
    Public Function ResultSize(crop As Size, passes As Integer, asked As Integer) As Size
        Dim f = If(asked > 0, asked, CInt(Math.Pow(4, passes)))
        Dim w = crop.Width * CDbl(f), h = crop.Height * CDbl(f)
        Dim k = Math.Min(1.0, MaxResultSide / Math.Max(w, h))
        Return New Size(Math.Max(1, CInt(Math.Round(w * k))), Math.Max(1, CInt(Math.Round(h * k))))
    End Function

    ''' <summary>A face box in a picture as the square CodeFormer works on (the face with 40 % around it).</summary>
    Public Function FaceSquare(face As Rectangle, picture As Size) As Rectangle
        Dim side = CInt(Math.Round(Math.Max(face.Width, face.Height) * 1.4))
        side = Math.Min(side, Math.Min(picture.Width, picture.Height))
        Dim cx = face.Left + face.Width \ 2, cy = face.Top + face.Height \ 2
        Dim r As New Rectangle(cx - side \ 2, cy - side \ 2, side, side)
        If r.Left < 0 Then r.Offset(-r.Left, 0)
        If r.Top < 0 Then r.Offset(0, -r.Top)
        If r.Right > picture.Width Then r.Offset(picture.Width - r.Right, 0)
        If r.Bottom > picture.Height Then r.Offset(0, picture.Height - r.Bottom)
        Return r
    End Function

    ''' <summary>One zoomed part, for the answer.</summary>
    Public Class ZoomResult
        Public Property Label As String
        Public Property Area As Rectangle
        Public Property File As String
        Public Property Size As Size
        Public Property Faces As Integer
        Public Property Detail As Boolean
    End Class

    ''' <summary>
    ''' The answer: the photo with the chosen areas marked, then each zoomed part; a note when it may show what wasn't
    ''' there (faces, text, maximum detail), and how to correct the area.
    ''' </summary>
    Public Function Answer(marked As String, results As List(Of ZoomResult), request As String, picked As Boolean, notFound As String) As String
        Dim sb As New StringBuilder()
        If notFound IsNot Nothing Then sb.Append("_").Append(notFound).Append("_").AppendLine().AppendLine()
        If results.Count = 0 Then Return sb.ToString().Trim()
        sb.Append("**🔍 ").Append(Localizer.T("Zoom")).Append("**")
        If results.Count > 1 Then sb.Append($" · {results.Count}")
        sb.Append(" · ").Append(String.Join(", ", results.Select(Function(r) $"{r.Size.Width}×{r.Size.Height}").Distinct()))
        sb.AppendLine().AppendLine()
        ' (the marked photo and the zoomed parts side by side: one picture per line)
        Dim pics As New List(Of String)()
        If marked IsNot Nothing Then pics.Add($"![{ChatAgent.EscapeAlt(Localizer.T("Area"))}](https://outputs.localmind/{Uri.EscapeDataString(IO.Path.GetFileName(marked))})")
        For Each r In results
            Dim alt = If(String.IsNullOrWhiteSpace(r.Label), Localizer.T("Zoom"), r.Label)
            pics.Add($"![{ChatAgent.EscapeAlt(alt)}](https://outputs.localmind/{Uri.EscapeDataString(IO.Path.GetFileName(r.File))})")
        Next
        sb.Append(String.Join(vbLf, pics))
        Dim how As New List(Of String)()
        how.Add("4x-Nomos8kSC")
        If results.Any(Function(r) r.Faces > 0) Then how.Add("CodeFormer")
        If results.Any(Function(r) r.Detail) Then how.Add("Qwen Image Edit")
        sb.AppendLine().AppendLine().Append("_").Append(String.Join(" · ", how))
        If picked Then sb.Append(" · ").Append(Localizer.T("area chosen by you"))
        sb.Append("_")
        If results.Any(Function(r) r.Faces > 0 OrElse r.Detail) OrElse MentionsText(request) Then
            sb.AppendLine().AppendLine().Append("_⚠ ").Append(Localizer.T("Cleaned with AI: small details (faces, letters, numbers) may not be exactly as they were.")).Append("_")
        End If
        sb.AppendLine().AppendLine().Append("_").Append(Localizer.T("Wrong place? Write e.g. 'no, the left one', or 'I’ll show you' to mark it yourself.")).Append("_")
        Return sb.ToString()
    End Function
End Module
