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

    Public Function SystemPrompt(offered As IEnumerable(Of String)) As String
        Dim tools = String.Join(vbLf, Known.Where(Function(k) offered.Contains(k.Tool)).Select(Function(k) $"- {k.Tool}: {k.Words}"))
        Return "You plan the steps of the user's request for an app that can run these tools:" & vbLf & tools & vbLf & vbLf &
               "Reply with JSON only, no other text: {""steps"": [{""tool"": ""<tool>"", ""about"": ""<a few words>""}]}" & vbLf &
               "List only the steps the message asks for, in the order they must run: a video made from a picture comes after that picture. " &
               "A song sung in a copied voice is one make_song step. A question about how to do something, or a normal chat message, asks for no step: {""steps"": []}."
    End Function

    Public Function UserPrompt(text As String) As String
        Return "The message:" & vbLf & text
    End Function

    ''' <summary>The tools of a planning reply, in order; Nothing when the reply can't be read.</summary>
    Public Function ParseReply(reply As String, offered As IEnumerable(Of String)) As List(Of String)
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
                ' (a step twice runs once, as the steps are counted by tool)
                If offered.Contains(tool) AndAlso Not result.Contains(tool) Then result.Add(tool)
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
        Dim ai = ParseReply(reply, offered)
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
End Module
