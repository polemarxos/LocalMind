Imports System
Imports System.Globalization
Imports System.Text.RegularExpressions
Imports Newtonsoft.Json.Linq

''' <summary>
''' The length and size the user asked for in the chat ("a video of 3 seconds at 0.2 MP", "a 2 megapixel picture").
''' Empty values mean the model's own defaults.
''' </summary>
Public Class MediaSize
    Public Property Seconds As Double
    Public Property Megapixels As Double
    ''' <summary>The size asked for, before the 4 MP limit of making (up to 64 MP): reached by enlarging afterwards.</summary>
    Public Property RequestedMegapixels As Double
    ''' <summary>"720p", "1080p", "4k": the short side in pixels (0 = not asked).</summary>
    Public Property Lines As Integer

    Private Shared ReadOnly SecondsRx As New Regex("(\d+(?:[.,]\d+)?)\s*(?:-\s*)?(?:seconds?|secons?|secs?|sec\b|s\b|δευτερόλεπτ\w*|δευτ\w*)", RegexOptions.IgnoreCase Or RegexOptions.Compiled)
    Private Shared ReadOnly LinesRx As New Regex("\b(240|360|480|540|576|720|1080|1440|2160)\s*p\b|\b([248])k\b", RegexOptions.IgnoreCase Or RegexOptions.Compiled)
    Private Shared ReadOnly MpRx As New Regex("(\d+(?:[.,]\d+)?)\s*(?:mp\b|megapixels?|mpx\b|μεγαπίξελ)", RegexOptions.IgnoreCase Or RegexOptions.Compiled)

    ''' <summary>From the tool call (seconds / megapixels), else from the user's own words.</summary>
    Public Shared Function From(args As JObject, userText As String) As MediaSize
        Dim m As New MediaSize()
        Try
            m.Seconds = If(args?.Value(Of Double?)("seconds"), 0)
            m.Megapixels = If(args?.Value(Of Double?)("megapixels"), 0)
        Catch
        End Try
        Dim t = If(userText, "")
        ' a size the AI made up by itself (the user's words say nothing about it) is ignored: bigger pictures need
        ' much more graphics memory, and the model's own size is the one it was made for
        If m.Megapixels > 0 AndAlso Not SizeAsked(t) Then m.Megapixels = 0
        If m.Seconds <= 0 Then m.Seconds = Number(SecondsRx.Match(t))
        If m.Megapixels <= 0 Then m.Megapixels = Number(MpRx.Match(t))
        If m.Megapixels <= 0 Then
            Dim lm = LinesRx.Match(t)
            If lm.Success Then m.Lines = If(lm.Groups(1).Success, CInt(lm.Groups(1).Value), If(lm.Groups(2).Value = "2", 1440, If(lm.Groups(2).Value = "4", 2160, 4320)))
        End If
        m.KeepOriginal = KeepAsked(t)
        m.Seconds = Math.Min(Math.Max(0, m.Seconds), 20)
        ' (pictures are made at up to 4 MP — more than the models were trained for comes out broken and slow; a bigger
        '  size asked for is reached by enlarging the result afterwards, with the AI upscaler when it is installed)
        m.RequestedMegapixels = Math.Min(Math.Max(0, m.Megapixels), 64)
        m.Megapixels = Math.Min(Math.Max(0, m.Megapixels), 4)
        Return m
    End Function

    Private Shared ReadOnly SizeWordsRx As New Regex("megapix|\bmp\b|\bhd\b|\b[248]k\b|\d{3,4}\s*[x×]\s*\d{3,4}|\d{3,4}\s*p\b|resolution|hi-?res|high[- ]res|" &
                                                     "\b(large|larger|big|bigger|small|smaller|tiny)\s+(image|picture|photo|pic|size)|wallpaper|" &
                                                     "ανάλυση|αναλυση|(μεγάλ|μεγαλ|μικρ)\w*\s+(εικόνα|εικονα|φωτογραφ|μέγεθος|μεγεθος)|ταπετσαρ",
                                                     RegexOptions.IgnoreCase Or RegexOptions.Compiled)

    ''' <summary>The user's words ask for a picture size of some kind.</summary>
    Public Shared Function SizeAsked(userText As String) As Boolean
        Return Not String.IsNullOrEmpty(userText) AndAlso SizeWordsRx.IsMatch(userText)
    End Function

    Private Shared Function Number(mm As Match) As Double
        If Not mm.Success Then Return 0
        Dim d As Double
        Return If(Double.TryParse(mm.Groups(1).Value.Replace(","c, "."c), NumberStyles.Float, CultureInfo.InvariantCulture, d), d, 0)
    End Function

    ''' <summary>Width and height: the model's own size, or the asked megapixels with the same shape (multiples of 32).</summary>
    Public Function Dims(defaultW As Integer, defaultH As Integer) As (W As Integer, H As Integer)
        If Lines > 0 AndAlso Megapixels <= 0 AndAlso defaultW > 0 AndAlso defaultH > 0 Then
            ' the short side is the "p" number, the shape stays the model's
            Dim aspectL = defaultW / CDbl(defaultH)
            Return If(aspectL >= 1, (Snap(Lines * aspectL), Snap(Lines)), (Snap(Lines), Snap(Lines / aspectL)))
        End If
        If Megapixels <= 0 OrElse defaultW <= 0 OrElse defaultH <= 0 Then Return (defaultW, defaultH)
        Dim aspect = defaultW / CDbl(defaultH)
        Dim h = Math.Sqrt(Megapixels * 1_000_000 / aspect)
        Dim w = h * aspect
        Return (Snap(w), Snap(h))
    End Function

    ''' <summary>"keep the same resolution", "original size", "ίδια ανάλυση": an edited picture comes out at the input's exact size.</summary>
    Public Property KeepOriginal As Boolean

    Private Shared ReadOnly KeepRx As New Regex("\b(keep|same|original|unchanged|don'?t change( the)?)\s+(the\s+)?(same\s+|original\s+)?(resolution|size|dimensions?|aspect( ratio)?)\b|" &
                                                "\b(same|original)\s+(resolution|size|dimensions?)\b|\bat (its|the) original (size|resolution)\b|" &
                                                "(ίδια|ίδιο|αρχική|αρχικό|ιδια|ιδιο|αρχικη|αρχικο)\s+(ανάλυση|αναλυση|μέγεθος|μεγεθος|διαστάσεις|διαστασεις)|κράτα\w*\s+(την\s+|το\s+)?(ανάλυση|αναλυση|μέγεθος|μεγεθος)",
                                                RegexOptions.IgnoreCase Or RegexOptions.Compiled)

    Public Shared Function KeepAsked(userText As String) As Boolean
        Return Not String.IsNullOrEmpty(userText) AndAlso KeepRx.IsMatch(userText)
    End Function

    ''' <summary>
    ''' The size to edit a picture of inW×inH at. Keep original: the input's own size (at most maxMp megapixels to make,
    ''' the result is then scaled to the exact size). Otherwise the model's size (or the one asked for) in the input's shape,
    ''' so an edited picture isn't squeezed into a square.
    ''' </summary>
    Public Function EditDims(inW As Integer, inH As Integer, modelW As Integer, modelH As Integer, Optional maxMp As Double = 2.4) As (W As Integer, H As Integer)
        If inW <= 0 OrElse inH <= 0 Then Return Dims(modelW, modelH)
        Dim aspect = inW / CDbl(inH)
        If KeepOriginal Then
            Dim scale = Math.Min(1.0, Math.Sqrt(maxMp * 1_000_000 / (CDbl(inW) * inH)))
            Return (Snap16(inW * scale), Snap16(inH * scale))
        End If
        ' (the model's area, or the asked one, in the input's shape)
        Dim area = If(Megapixels > 0, Megapixels * 1_000_000, CDbl(Math.Max(256, modelW)) * Math.Max(256, modelH))
        If Lines > 0 AndAlso Megapixels <= 0 Then
            Return If(aspect >= 1, (Snap(Lines * aspect), Snap(Lines)), (Snap(Lines), Snap(Lines / aspect)))
        End If
        Dim h = Math.Sqrt(area / aspect)
        Return (Snap(h * aspect), Snap(h))
    End Function

    Private Shared Function Snap16(x As Double) As Integer
        Return Math.Max(256, CInt(Math.Round(x / 16)) * 16)
    End Function

    Private Shared Function Snap(x As Double) As Integer
        Return Math.Max(256, CInt(Math.Round(x / 32)) * 32)
    End Function

    ''' <summary>Frames for the asked length (4n+1, as video models need), or the model's default.</summary>
    Public Function FramesFor(r As MediaRecipe) As Integer
        Dim def = Math.Max(1, r.Frames)
        If Seconds <= 0 Then Return def
        Dim fps = If(r.Fps > 0, r.Fps, 16)
        Return VideoMaker.FramesFor(Seconds, fps, Math.Max(def, 20 * fps + 1))
    End Function

    Public Function SecondsText(frames As Integer, r As MediaRecipe) As String
        Dim fps = If(r.Fps > 0, r.Fps, 16)
        Return (frames / CDbl(fps)).ToString("0.#", CultureInfo.InvariantCulture) & " s"
    End Function
End Class
