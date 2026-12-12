Imports System
Imports System.Collections.Generic
Imports System.Linq
Imports System.Text.RegularExpressions
Imports Newtonsoft.Json.Linq

''' <summary>
''' 🧭 The steps of a request, planned by the chat model: it reads order, sizes and "from that picture" in any language
''' better than word matching. The word matching stays as a safety net: when the plan can't be read it is used
''' instead, a step it found that the plan left out is added, and a planned step the message gives no hint of is
''' marked as unsure (unticked in the step window, left out where there is no step window).
''' </summary>
Public Module StepPlanner

    ' (the tools a plan may use, in words for the model)
    Private ReadOnly Known As (Tool As String, Words As String)() = {
        ("generate_image", "make or edit a picture"),
        ("generate_video", "make a video (from a picture made before it, or from words)"),
        ("extend_video", "make the last video longer"),
        ("make_song", "make a song or music"),
        ("clone_voice", "say words in a copied voice")}

    ' a hint in the user's own words for each kind of step (any language the app speaks)
    Private ReadOnly Hints As New Dictionary(Of String, Regex) From {
        {"generate_image", New Regex("image|picture|photo|draw|paint|illustrat|portrait|logo|wallpaper|poster|εικόν|φωτογραφ|ζωγραφ|σκίτσ|πορτρ|λογότυπ|αφίσ", RegexOptions.IgnoreCase)},
        {"generate_video", New Regex("video|clip|animat|movie|film|βίντεο|βιντεο|κλιπ|ταινί|ζωντάν", RegexOptions.IgnoreCase)},
        {"extend_video", New Regex("longer|extend|continue|lengthen|prolong|μεγαλύτερ|συνέχ|επέκτ", RegexOptions.IgnoreCase)},
        {"make_song", New Regex("song|music|track|tune|ballad|anthem|rap|melod|lyric|τραγούδ|μουσικ|στίχ|μελωδ", RegexOptions.IgnoreCase)},
        {"clone_voice", New Regex("voice|say|speak|read (it|this) (out|aloud)|φωνή|φωνη|πες|μίλα|διάβασε", RegexOptions.IgnoreCase)}}

    ''' <summary>The message might ask for something to be made (only then is the model asked for a plan).</summary>
    Public Function MaybeAsks(text As String, wordPlan As List(Of String)) As Boolean
        If String.IsNullOrWhiteSpace(text) Then Return False
        If wordPlan IsNot Nothing AndAlso wordPlan.Count > 0 Then Return True
        ' (a thing to make, without a verb the word matching knows: "a dragon picture and a song for it please")
        Return Hints.Where(Function(h) h.Key <> "clone_voice" AndAlso h.Key <> "extend_video").Any(Function(h) h.Value.IsMatch(text))
    End Function

    Public Function SystemPrompt(offered As IEnumerable(Of String), Optional profiles As String = "") As String
        Dim tools = String.Join(vbLf, Known.Where(Function(k) offered.Contains(k.Tool)).Select(Function(k) $"- {k.Tool}: {k.Words}"))
        Return "You plan the steps of the user's request for an app that can run these tools:" & vbLf & tools & vbLf & vbLf &
               If(String.IsNullOrWhiteSpace(profiles), "", "Saved profiles (a model with its settings) the user may name: " & profiles & vbLf & vbLf) &
               "Reply with JSON only, no other text: {""steps"": [{""tool"": ""<tool>"", ""profile"": ""<profile named for this step, or empty>"", ""about"": ""<a few words>""}]}" & vbLf &
               "List only the steps the message asks for, in the order they must run: a video made from a picture comes after that picture. " &
               "When the message asks for the same kind of thing more than once (one picture with each of two profiles, then a video for each picture), " &
               "list each one as its own step. " &
               "A song sung in a copied voice is one make_song step. A question about how to do something, or a normal chat message, asks for no step: {""steps"": []}."
    End Function

    Public Function UserPrompt(text As String) As String
        Return "The message:" & vbLf & text
    End Function

    ''' <summary>The tools of a planning reply, in order; Nothing when the reply can't be read.</summary>
    Public Function ParseReply(reply As String, offered As IEnumerable(Of String), Optional allowRepeats As Boolean = False) As List(Of String)
        If String.IsNullOrWhiteSpace(reply) Then Return Nothing
        ' (the JSON, even with words or a ```json fence around it)
        Dim a = reply.IndexOf("{"c), b = reply.LastIndexOf("}"c)
        If a < 0 OrElse b <= a Then Return Nothing
        Try
            Dim o = JObject.Parse(reply.Substring(a, b - a + 1))
            Dim steps = TryCast(o("steps"), JArray)
            If steps Is Nothing Then Return Nothing
            Dim result As New List(Of String)()
            For Each s In steps
                Dim tool = If(TryCast(s, JObject)?.Value(Of String)("tool"), s.ToString()).Trim()
                ' (a step twice runs once, unless the message asks for more than one of a kind: "for each", two profiles…)
                If offered.Contains(tool) AndAlso (Not result.Contains(tool) OrElse (allowRepeats AndAlso result.Where(Function(x) x = tool).Count() < 4)) Then result.Add(tool)
            Next
            Return result
        Catch
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' The plan to run: the model's when it can be read, checked against the user's words. Unsure = planned steps the
    ''' message gives no hint of.
    ''' </summary>
    Public Function Reconcile(reply As String, text As String, offered As IEnumerable(Of String), wordPlan As List(Of String)) As (Plan As List(Of String), Unsure As HashSet(Of String), FromModel As Boolean)
        Dim unsure As New HashSet(Of String)()
        Dim ai = ParseReply(reply, offered, AllowsRepeats(text))
        ' (no usable plan, or the model saw nothing to make where the words clearly ask for something)
        If ai Is Nothing OrElse (ai.Count = 0 AndAlso wordPlan.Count > 0) Then Return (New List(Of String)(wordPlan), unsure, False)
        Dim plan = ai.ToList()
        For Each stp In plan
            Dim hint As Regex = Nothing
            If Hints.TryGetValue(stp, hint) AndAlso Not hint.IsMatch(If(text, "")) Then unsure.Add(stp)
        Next
        ' a step the words clearly ask for, left out of the plan: added, before the steps that came after it in the words
        For Each w In wordPlan
            If plan.Contains(w) Then Continue For
            Dim later = wordPlan.Skip(wordPlan.IndexOf(w) + 1).FirstOrDefault(Function(x) plan.Contains(x))
            If later Is Nothing Then plan.Add(w) Else plan.Insert(plan.IndexOf(later), w)
        Next
        Return (plan, unsure, True)
    End Function

    ' "for each picture", "both", "two pictures", "another one", "για κάθε", "δύο"…: more than one of a kind
    Private ReadOnly Repeats As New Regex("\b(each|every|both|two|three|four|2|3|4|another|one more|second|third|twice|one with)\b|κάθε|δύο|τρία|τρεις|τέσσερ|άλλη μία|άλλο ένα|δεύτερ|τρίτ|καθεμία|και τα δύο",
                                          RegexOptions.IgnoreCase Or RegexOptions.Compiled)
    ' "for each picture … a video", "for both images", "για κάθε εικόνα"
    Private ReadOnly ForEachOne As New Regex("\bfor (each|every|both|all)\b|\beach (one|of them|picture|image|photo)\b|για (κάθε|καθεμία|όλες|τις δύο)", RegexOptions.IgnoreCase Or RegexOptions.Compiled)

    Public Function AllowsRepeats(text As String) As Boolean
        Return Repeats.IsMatch(If(text, ""))
    End Function

    ''' <summary>
    ''' More than one of a kind, from the words: a picture for each profile named ("with Krea 2 … and the same prompt
    ''' with Qwen 2.1" → two pictures), and "for each picture, a video" → as many videos as pictures. The extra steps go
    ''' right after the last one of their kind.
    ''' </summary>
    Public Function Expand(plan As List(Of String), text As String, pictureProfilesNamed As Integer) As List(Of String)
        Dim result = If(plan, New List(Of String)()).ToList()
        Dim addAfterLast = Sub(tool As String, upTo As Integer)
                               Do While result.Contains(tool) AndAlso result.Where(Function(x) x = tool).Count() < upTo
                                   result.Insert(result.LastIndexOf(tool) + 1, tool)
                               Loop
                           End Sub
        If pictureProfilesNamed >= 2 Then addAfterLast("generate_image", Math.Min(4, pictureProfilesNamed))
        Dim pics = result.Where(Function(x) x = "generate_image").Count()
        If pics >= 2 AndAlso ForEachOne.IsMatch(If(text, "")) Then addAfterLast("generate_video", pics)
        Return result
    End Function
End Module
