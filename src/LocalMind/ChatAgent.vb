Imports System.IO
Imports System.Threading
Imports System.Text.RegularExpressions
Imports Newtonsoft.Json.Linq

''' <summary>
''' Lets the chat model use LocalMind's abilities by itself (draw a picture, compose a song, search the web),
''' for the PC window and the phone page alike. Also the shared "make a picture / song for the chat" helpers.
''' </summary>
Public Module ChatAgent
    ''' <summary>Models whose chat template rejected tools (no retries with tools for them).</summary>
    Public ReadOnly NoToolModels As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    Private Function Tool(name As String, description As String, props As JObject, required As String()) As JObject
        Return New JObject From {
            {"type", "function"},
            {"function", New JObject From {
                {"name", name}, {"description", description},
                {"parameters", New JObject From {{"type", "object"}, {"properties", props}, {"required", New JArray(required)}}}}}}
    End Function

    ' Plain requests for a video or a picture (English and Greek). "How do I make a video…" questions are not requests.
    Private ReadOnly AskVideo As New Regex("\b(generate|make|create|render|produce|animate|film)\b(?:[^.?!\n]|\.(?=\d)){0,60}\b(video|clip|animation|movie)s?\b|" &
                                           "(φτιά[χξ]|δημιούργ|κάνε|κάν'|βγάλε|παρήγαγε|ζωντάνεψε)(?:[^.?!;\n]|\.(?=\d)){0,60}(βίντεο|κλιπ|κινούμεν)",
                                           RegexOptions.IgnoreCase Or RegexOptions.Compiled)
    Private ReadOnly AskPicture As New Regex("\b(generate|make|create|draw|paint|render|design)\b(?:[^.?!\n]|\.(?=\d)){0,60}\b(image|picture|photo|drawing|painting|illustration|logo|wallpaper|portrait)s?\b|" &
                                             "^\s*(please\s+)?(draw|paint)\b|" &
                                             "(φτιά[χξ]|δημιούργ|ζωγράφισ|κάνε|σχεδίασ)(?:[^.?!;\n]|\.(?=\d)){0,60}(εικόνα|φωτογραφ|ζωγραφι|σκίτσο|λογότυπο|πορτρέτο)",
                                             RegexOptions.IgnoreCase Or RegexOptions.Compiled)
    Private ReadOnly AskClone As New Regex("\b(clone|copy|mimic|imitate|use)\b(?:[^.?!\n]|\.(?=\d)){0,40}\bvoice\b|\b(this|that|his|her|the same|my)\s+voice\b|\bvoice\s+(clone|cloning)\b|" &
                                           "(κλών|κλωνοπ|αντέγραψ|μιμήσ|μιμου)(?:[^.?!;\n]|\.(?=\d)){0,40}φων|(αυτή|ίδια|τη|την|του|της|μου)\s+(τη\s+)?φωνή",
                                           RegexOptions.IgnoreCase Or RegexOptions.Compiled)
    ' 🗣 speech with no sample: "say in a new voice: …", "read this aloud", "a voice clip of …", "πες με φωνή: …", "διάβασε φωναχτά"
    Private ReadOnly AskSpeak As New Regex("^\s*(please\s+)?(say|speak|read|narrate)(\s+(this|that|it|these words|the following)(\s+(out|aloud|out loud))?)?\s*([:""\u201C\u00AB]|\r?\n)|" &
                                           "^\s*(πες|διάβασε|μίλα|εκφώνησε)(\s+(αυτό|αυτά|το εξής|τα εξής|τα παρακάτω))?\s*([:""\u201C\u00AB]|\r?\n)|" &
                                           "\b(say|speak|read|narrate)\b(?:[^.?!\n]|\.(?=\d)){0,40}\b(aloud|out loud|(in|with) an? ([\p{L}-]+\s+){0,3}voice)\b|" &
                                           "\bvoice\s*(clip|message|over|recording|file)\b|\btext[ -]to[ -]speech\b|\btts\b|" &
                                           "(πες|διάβασε|μίλα|εκφώνησε)(?:[^.?!;\n]|\.(?=\d)){0,40}(φωναχτά|δυνατά|με (μια |μία |καινούρια |καινούργια |νέα |άλλη )?φωνή)|(ηχητικό|φωνητικό)\s+(μήνυμα|κλιπ|αρχείο)",
                                           RegexOptions.IgnoreCase Or RegexOptions.Compiled)
    ' "generate music about…", "make a song", "φτιάξε ένα τραγούδι"
    Private ReadOnly AskSong As New Regex("\b(generate|make|create|compose|write|produce|sing|record)\b(?:[^.?!\n]|\.(?=\d)){0,60}\b(song|music|track|tune|ballad|anthem|rap|melody)s?\b|" &
                                          "(φτιά[χξ]|δημιούργ|κάνε|γράψε|σύνθεσε|συνθεσε|τραγούδησε|βγάλε)(?:[^.?!;\n]|\.(?=\d)){0,60}(τραγούδι|μουσικ|κομμάτι|μελωδ|ραπ|ύμνο)",
                                          RegexOptions.IgnoreCase Or RegexOptions.Compiled)
    Private ReadOnly AskInstrumental As New Regex("\binstrumental\b|\bno (vocals|lyrics|singing)\b|\bwithout (vocals|lyrics|singing)\b|ορχηστρικ|χωρίς (φωνή|στίχους)",
                                                  RegexOptions.IgnoreCase Or RegexOptions.Compiled)
    ' "extend the video by 6 seconds", "continue it", "συνέχισε το βίντεο"
    Private ReadOnly AskExtend As New Regex("\b(extend|continue|lengthen|prolong)\b(?:[^.?!\n]|\.(?=\d)){0,50}\b(video|clip|it|animation)\b|\bmake (it|the video|the clip) longer\b|" &
                                            "(επέκτεινε|συνέχισε|μάκρυνε)(?:[^.?!;\n]|\.(?=\d)){0,50}(βίντεο|κλιπ|το)", RegexOptions.IgnoreCase Or RegexOptions.Compiled)
    ' "change the sky in that picture", "edit the image: …"
    Private ReadOnly AskEditPicture As New Regex("\b(edit|change|modify|recolou?r|retouch|fix|remove|replace|add)\b(?:[^.?!\n]|\.(?=\d)){0,50}\b(that|this|the|last|previous|my)\s+(image|picture|photo|drawing)\b|" &
                                                 "\b(edit|retouch)\b\s+(it|the (image|picture|photo))\b|" &
                                                 "(άλλαξε|επεξεργάσου|διόρθωσε|αφαίρεσε|πρόσθεσε)(?:[^.?!;\n]|\.(?=\d)){0,50}(εικόνα|φωτογραφία)", RegexOptions.IgnoreCase Or RegexOptions.Compiled)
    Private ReadOnly HowTo As New Regex("\bhow (do|to|can|should|would)\b|\bπώς\b|\bπως\b|\btutorial\b", RegexOptions.IgnoreCase Or RegexOptions.Compiled)

    ''' <summary>The request's steps (for the overall progress bar): how many, and which one is running (0-based).</summary>
    Public Property StepCount As Integer = 1
    Public Property StepIndex As Integer

    ''' <summary>📌 The seed kept from a picture (its "Keep seed" button): the next pictures use it. -1 = a new one each time.</summary>
    Public Property PinnedSeed As Long = -1
    ''' <summary>📌 The seed kept from a video (its "Keep seed" button): the next videos use it. -1 = a new one each time.</summary>
    Public Property PinnedVideoSeed As Long = -1

    ''' <summary>Every tool the message asks for, in the order asked ("a picture … then a video of it" → image, video).</summary>
    Public Function RequestedTools(text As String, tools As JArray) As List(Of String)
        Dim result As New List(Of String)()
        If tools Is Nothing OrElse String.IsNullOrWhiteSpace(text) OrElse HowTo.IsMatch(text) Then Return result
        Dim offered = tools.Select(Function(t) t("function")?.Value(Of String)("name")).ToList()
        Dim found As New List(Of (Name As String, At As Integer))()
        For Each c In {("clone_voice", AskClone), ("clone_voice", AskSpeak), ("extend_video", AskExtend), ("generate_video", AskVideo), ("generate_image", AskEditPicture),
                       ("generate_image", AskPicture), ("make_song", AskSong)}
            ' (a "voice clip" is sound, not a video clip)
            Dim at = AskAt(c.Item2, If(c.Item1 = "generate_video", Regex.Replace(text, "\b(voice|audio|sound)[ -]?clips?\b|(ηχητικό|φωνητικό)\s+κλιπ", "voice", RegexOptions.IgnoreCase), text))
            If at >= 0 AndAlso offered.Contains(c.Item1) Then found.Add((c.Item1, at))
        Next
        ' (a song "by cloning this voice" is one step, not two)
        If found.Any(Function(f) f.Name = "make_song") Then found.RemoveAll(Function(f) f.Name = "clone_voice")
        For Each f In found.OrderBy(Function(x) x.At)
            If Not result.Contains(f.Name) Then result.Add(f.Name)
        Next
        Return result
    End Function

    ''' <summary>The tools without the steps the user chose to skip.</summary>
    Private Function Without(tools As JArray, skipped As HashSet(Of String)) As JArray
        If tools Is Nothing OrElse skipped Is Nothing OrElse skipped.Count = 0 Then Return tools
        Dim kept As New JArray(tools.Where(Function(t) Not skipped.Contains(If(t("function")?.Value(Of String)("name"), ""))))
        Return If(kept.Count = 0, Nothing, kept)
    End Function

    ''' <summary>The words the user typed, without attached documents or read-out text (for planning the steps).</summary>
    Private Function StepText(text As String) As String
        Dim t = Regex.Replace(If(text, ""), "\[Attached document: [^\]]*\][\s\S]*?\[End of document\]", "[a document]")
        t = Regex.Replace(t, "\[Text read from the attached picture [^\]]*\][\s\S]*?\[End of text\]", "[a picture]")
        t = Regex.Replace(t, "\[Attached voice recording: [^\]]*\]", "[a voice recording]")
        Return If(t.Length > 2000, t.Substring(0, 2000), t).Trim()
    End Function

    ''' <summary>A step in words for the model ("a picture", "a video", "a song"…).</summary>
    Private Function StepWords(tool As String) As String
        Select Case tool
            Case "generate_image" : Return "a picture"
            Case "generate_video" : Return "a video"
            Case "extend_video" : Return "a longer video"
            Case "make_song" : Return "a song"
            Case "clone_voice" : Return "a voice clip"
            Case Else : Return tool
        End Select
    End Function

    ''' <summary>
    ''' The whole plan for the model, numbered, with the step to do now ("1. a picture (generate_image), 2. a video
    ''' (generate_video), 3. a song (make_song). Do step 1 now…"), so it never has to guess which step is first.
    ''' </summary>
    Private Function PlanNote(plan As List(Of String), now As String, Optional pics As List(Of MediaProfile) = Nothing, Optional vids As List(Of MediaProfile) = Nothing) As String
        Dim nowAt = Math.Max(0, plan.IndexOf(now))
        ' (with the profile named for each step: "1. a picture (generate_image) with profile 'Krea 2', 2. a picture … 'Qwen 2.1'")
        Dim profileOf = Function(i As Integer) As String
                            Dim tool = plan(i)
                            Dim named = If(tool = "generate_image", pics, If(tool = "generate_video", vids, Nothing))
                            Dim k = plan.Take(i).Where(Function(x) x = tool).Count()
                            Return If(named IsNot Nothing AndAlso k < named.Count, $" with profile '{named(k).Name}'", "")
                        End Function
        Dim numbered = String.Join(", ", plan.Select(Function(t, i) $"{i + 1}. {StepWords(t)} ({t}){profileOf(i)}"))
        Return $"The message asks for {plan.Count} things, in this order: {numbered}. Do step {nowAt + 1} now with {now}, and only that step. " &
               "Each of the other steps comes right after, with its own tool. Never say you can't do them."
    End Function

    ''' <summary>A step as the user sees it ("🖼 Picture", "🎬 Video", "🎵 Song"…).</summary>
    Public Function StepLabel(tool As String) As String
        Select Case tool
            Case "generate_image" : Return "🖼 " & Localizer.T("Picture")
            Case "generate_video" : Return "🎬 " & Localizer.T("Video")
            Case "extend_video" : Return "🎬 " & Localizer.T("Longer video")
            Case "make_song" : Return "🎵 " & Localizer.T("Song")
            Case "clone_voice" : Return "🗣 " & Localizer.T("Voice clip")
            Case "web_search" : Return "🌐 " & Localizer.T("Web search")
            Case "set_persona" : Return "🎭 " & Localizer.T("Persona")
            Case Else : Return tool
        End Select
    End Function

    ' "a video from that image", "using the last picture": the picture already exists, it is what the video starts from
    Private ReadOnly SourcePicture As New Regex("(\b(from|using|use|with|of|on|animate|based\s+on)\s+(the\s+)?(that|this|these|those|the|last|previous|above|same|my|earlier)\s+(\w+\s+)?|" &
                                                "\b(that|this|last|previous|above|same|earlier)\s+)" &
                                                "(image|picture|photo|drawing|painting|illustration|logo|wallpaper|portrait)s?\s*$|" &
                                                "(από|με|χρησιμοποιώντας)\s+(αυτή(ν)?\s+)?(την\s+|τη\s+)?(ίδια\s+|προηγούμενη\s+|τελευταία\s+)?(εικόνα|φωτογραφ\w*|ζωγραφι\w*)\s*$|" &
                                                "(αυτή(ν)?|προηγούμενη|τελευταία)\s+(την\s+)?(εικόνα|φωτογραφ\w*)\s*$",
                                                RegexOptions.IgnoreCase Or RegexOptions.Compiled)

    Private ReadOnly PictureWord As New Regex("\b(image|picture|photo|drawing|painting|illustration|logo|wallpaper|portrait)s?\b|εικόνα|φωτογραφ\w*|ζωγραφι\w*|σκίτσο|λογότυπο|πορτρέτο",
                                              RegexOptions.IgnoreCase Or RegexOptions.Compiled)

    ''' <summary>Where the request is (the end of the word for what is asked for), or -1. A picture named only as the source of something else
    ''' ("a video from that image") is not a request for a new picture.</summary>
    Private Function AskAt(rx As Regex, text As String) As Integer
        ' (the place of the thing asked for, "image" / "video", sets the order: in "make an image of a cat, then a video
        '  of it" both requests start at "make", the picture comes first)
        For Each m As Match In rx.Matches(text)
            If rx IsNot AskPicture OrElse Not SourcePicture.IsMatch(m.Value) Then
                If rx Is AskPicture Then
                    Dim first = PictureWord.Match(m.Value)
                    If first.Success Then Return m.Index + first.Index + first.Length
                End If
                Return m.Index + m.Length
            End If
            ' (the match may run on past a first, new picture: "an image of a cat, then a video from that image")
            For Each n As Match In PictureWord.Matches(m.Value)
                If n.Index > 0 AndAlso Not SourcePicture.IsMatch(m.Value.Substring(0, n.Index + n.Length)) Then Return m.Index + n.Index + n.Length
            Next
        Next
        Return -1
    End Function

    ''' <summary>The tool the user plainly asked for in their latest message ("generate me a video"), if offered.</summary>
    Public Function RequestedTool(text As String, tools As JArray) As String
        ' The request that comes first in the message ("a picture … then a video of it … and a song" starts with the
        ' picture): the same order as the steps, so the first step never jumps the queue. (A song "by cloning this
        ' voice" is one step, the song, as RequestedTools counts it.)
        Return RequestedTools(text, tools).FirstOrDefault()
    End Function

    ''' <summary>Tools offered to the model, depending on the abilities that are switched on and installed.</summary>
    Public Function Tools(model As String, offerWebSearch As Boolean) As JArray
        Dim s = AppCore.Settings
        If Not s.AgentTools Then Return Nothing
        If NoToolModels.Contains(If(model, "")) Then Return Nothing
        Dim list As New JArray()
        If s.EnableImages Then
            list.Add(Tool("generate_image", "Create a picture with the local image model, or change one: a photo the user attached, or (edit_last_picture) the last picture made in this chat. " &
                          "Use it when the user asks for a picture, drawing, photo, logo or illustration, or asks to edit / change a picture.",
                New JObject From {{"prompt", New JObject From {{"type", "string"}, {"description", "Detailed English description of the picture: subject, setting, style, lighting. Keep any text that must appear exactly. Keep every @Name exactly as the user wrote it (saved characters and places)."}}},
                                  {"megapixels", New JObject From {{"type", "number"}, {"description", "Picture size in megapixels when the user asked for one (e.g. 0.5, 1, 2)"}}},
                                  {"edit_last_picture", New JObject From {{"type", "boolean"}, {"description", "true to change the last picture made in this chat (the prompt then says only what to change)"}}},
                                  {"profile", ProfileArg(False)},
                                  {"persona", PersonaArg()}},
                {"prompt"}))
            list.Add(Tool("generate_video", "Create a short video clip (a few seconds, with sound on models that make it) with the local video model. If the user attached a photo, it is animated; " &
                          "use_last_picture animates a picture made earlier in the chat. Use it when the user asks for a video, clip or animation, or asks a saved @character to say or do something " &
                          "(a talking video: put the exact spoken words in quotes in the prompt; their saved voice is used).",
                New JObject From {{"prompt", New JObject From {{"type", "string"}, {"description", "Detailed English description of the video: subject, action and motion, camera movement, setting, style, lighting. Keep every @Name exactly as the user wrote it (saved characters and places)."}}},
                                  {"use_last_picture", New JObject From {{"type", "boolean"}, {"description", "true to start the video from the picture made earlier in this chat (the user says 'use that image', 'animate it'…)"}}},
                                  {"seconds", New JObject From {{"type", "number"}, {"description", "Length in seconds when the user asked for one"}}},
                                  {"megapixels", New JObject From {{"type", "number"}, {"description", "Frame size in megapixels when the user asked for one (e.g. 0.2, 0.4)"}}},
                                  {"voice", New JObject From {{"type", "string"}, {"description", "A saved voice (@name) the people in the video speak with, or 'attached' for the recording the user attached. Write the spoken words in the prompt."}}},
                                  {"profile", ProfileArg(True)},
                                  {"persona", PersonaArg()}},
                {"prompt"}))
        End If
        If s.EnableAudio AndAlso AudioStudio.Models().Any(Function(m) m.IsMusic AndAlso AudioStudio.IsInstalled(m)) Then
            list.Add(Tool("make_song", "Compose a song with vocals (or an instrumental) with the local music model. Use it only when the user asks for a song or music.",
                New JObject From {
                    {"style", New JObject From {{"type", "string"}, {"description", "Genre, mood, instruments, voice, tempo, in English"}}},
                    {"lyrics", New JObject From {{"type", "string"}, {"description", "Lyrics with [verse] and [chorus] tags, in the language the user asked for (keep names exactly as the user wants them); empty for instrumental"}}},
                    {"voice", New JObject From {{"type", "string"}, {"description", "The voice that performs the lyrics, only when the user asked for one: 'attached' for the recording the user attached, or a saved voice name"}}},
                    {"persona", PersonaArg()}},
                {"style"}))
        End If
        If s.EnableAudio AndAlso CanSpeak() Then
            Dim saved = String.Join(", ", VoiceLibrary.All().Select(Function(v) v.Name))
            list.Add(Tool("clone_voice", "Speak text aloud into a voice clip: in the voice of the recording the user attached (MP3, WAV…), in a saved voice, " &
                          "or — with no recording and no voice named — in a new AI voice (no sample needed). " &
                          "Use it when the user asks to clone / copy / use a voice, to say something in someone's voice, or to say / read something aloud in a voice.",
                New JObject From {
                    {"text", New JObject From {{"type", "string"}, {"description", "The exact words to speak, in the user's language, as the user wrote them"}}},
                    {"voice_name", New JObject From {{"type", "string"}, {"description", "A saved voice to use when no recording is attached" & If(saved <> "", " (saved voices: " & saved & ")", "")}}},
                    {"save_as", New JObject From {{"type", "string"}, {"description", "Name to save the voice under (the attached one, or the new one made), only if the user gave one"}}},
                    {"speaker", New JObject From {{"type", "string"}, {"description", "Who speaks, only when the user asks for it and gives no recording or saved voice: woman, man, young woman, old man, girl, boy… in English"}}}},
                {"text"}))
        End If
        If s.EnableImages Then
            list.Add(Tool("extend_video", "Continue the last video made in this chat: a new clip that starts where it ends (the user can then merge both into one video). " &
                          "Use it when the user asks to extend / continue / make longer the video.",
                New JObject From {
                    {"prompt", New JObject From {{"type", "string"}, {"description", "Detailed English description of what happens next in the continuation"}}},
                    {"seconds", New JObject From {{"type", "number"}, {"description", "How many seconds to add"}}}},
                {"prompt"}))
        End If
        list.Add(Tool("set_persona", "Change your persona (role) for the rest of this chat, when the user says 'your persona is …', 'be a …', 'act as …' for the conversation (not for a single picture/video step: use that tool's persona field for that).",
            New JObject From {{"name", New JObject From {{"type", "string"}, {"description", "The persona the user named, e.g. 'Simple Teacher' or 'image prompt writer'"}}}}, {"name"}))
        If offerWebSearch Then
            list.Add(Tool("web_search", "Search the web for current or unknown information (news, prices, recent events, facts you are unsure about).",
                New JObject From {{"query", New JObject From {{"type", "string"}, {"description", "Search words"}}}}, {"query"}))
        End If
        Return If(list.Count > 0, list, Nothing)
    End Function

    ''' <summary>
    ''' The persona that writes a step's prompt when neither the user nor the model chose one: a saved persona made for
    ''' that kind of prompt (e.g. "Cinematic Scene Prompt Writer" for videos), else an expert role for it.
    ''' </summary>
    Private Function AutoPersona(toolName As String) As String
        Dim words As String(), role As String
        Select Case toolName
            Case "generate_video", "extend_video" : words = {"video", "cinematic", "scene", "film"} : role = "cinematic video prompt writer"
            Case "make_song" : words = {"music", "song", "lyric"} : role = "music prompt writer"
            Case Else : words = {"image", "picture", "photo", "visual"} : role = "image prompt writer"
        End Select
        Dim saved = AppCore.Personas.Load().FirstOrDefault(Function(p) words.Any(Function(w) If(p.Name, "").IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0) AndAlso
                                                                     If(p.Name, "").IndexOf("prompt", StringComparison.OrdinalIgnoreCase) >= 0)
        Return If(saved?.Name, role)
    End Function

    Private Function PersonaArg() As JObject
        Dim names = String.Join(", ", AppCore.Personas.Load().Select(Function(p) p.Name).Take(20))
        Return New JObject From {{"type", "string"}, {"description",
            "The persona (role) that writes this step's prompt: the one the user named; if the user named none, choose the best fitting one yourself " &
            "(a saved persona made for this kind of prompt, or a role such as 'image prompt writer', 'cinematic video prompt writer', 'music prompt writer'). Never leave it empty." &
            If(names <> "", " Saved personas: " & names, "")}}
    End Function

    ''' <summary>Raised when the chat asks to switch persona ("your persona is …"); the window picks or creates it.</summary>
    Public Event PersonaRequested As Action(Of Persona)

    ' "then", "after that", "μετά"… : the message asks for several steps in a row
    Private ReadOnly MultiStep As New Regex("\b(then|after (that|you|this|it)|afterwards|next|and also|once (done|finished|you))\b|\bpersona\b|" &
                                            "(μετά|έπειτα|ύστερα|στη συνέχεια|αφού|περσόνα)", RegexOptions.IgnoreCase Or RegexOptions.Compiled)
    Private ReadOnly PersonaIn As New Regex("(?:persona|role)\s+(?:is|=|:|to|will be)\s+(?:an?\s+|the\s+)?([^.,;:!?\n]{2,40}?)(?=\s+(?:and|then|to|for|who|that|which)\b|[.,;:!?\n]|$)|" &
                                            "(?:act|be|become)\s+(?:as\s+)?(?:an?|the)\s+([^.,;:!?\n]{2,40}?)(?=\s+(?:and|then|to|for)\b|[.,;:!?\n]|$)|" &
                                            "περσόνα\s+(?:σου\s+)?(?:είναι|θα είναι)\s+(?:ο\s+|η\s+|ένας\s+|μια\s+)?([^.,;:!?\n]{2,40}?)(?=\s+(?:και|μετά)\b|[.,;:!?\n]|$)",
                                            RegexOptions.IgnoreCase Or RegexOptions.Compiled)
    Private ReadOnly ThatPicture As New Regex("\b(that|this|the|same|previous|last)\s+(image|picture|photo|drawing)\b|\busing it\b|\banimate it\b|" &
                                              "(αυτή|ίδια|την)\s+(την\s+)?(εικόνα|φωτογραφία)", RegexOptions.IgnoreCase Or RegexOptions.Compiled)
    Private ReadOnly OutputLink As New Regex("https://outputs\.localmind/([^)\s""']+?\.(?:png|jpg|jpeg|webp))", RegexOptions.IgnoreCase Or RegexOptions.Compiled)

    ''' <summary>Every persona named in the message, in order ("your persona is image prompt writer … then your persona is video prompt writer").</summary>
    Public Function PersonasNamed(text As String) As List(Of String)
        Dim list As New List(Of String)()
        If String.IsNullOrEmpty(text) Then Return list
        For Each m As Match In PersonaIn.Matches(text)
            Dim g = If(m.Groups(1).Success, m.Groups(1).Value, If(m.Groups(2).Success, m.Groups(2).Value, m.Groups(3).Value)).Trim()
            If g.Length > 1 Then list.Add(g)
        Next
        Return list
    End Function

    ''' <summary>A saved persona with this name (emoji and case ignored, partial names too) or a new one made for the role.</summary>
    Public Function FindOrMakePersona(name As String, ByRef isNew As Boolean) As Persona
        isNew = False
        Dim want = PlainName(name)
        If want = "" Then Return Nothing
        Dim all = AppCore.Personas.Load()
        Dim p = all.FirstOrDefault(Function(x) String.Equals(PlainName(x.Name), want, StringComparison.OrdinalIgnoreCase))
        If p Is Nothing Then p = all.FirstOrDefault(Function(x) PlainName(x.Name).IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                                                                 (PlainName(x.Name).Length > 3 AndAlso want.IndexOf(PlainName(x.Name), StringComparison.OrdinalIgnoreCase) >= 0))
        If p IsNot Nothing Then Return p
        isNew = True
        Dim title = Char.ToUpper(want(0)) & want.Substring(1)
        Return New Persona With {.Name = "🎭 " & title, .Temperature = 0.7,
            .SystemPrompt = $"You are an expert {want}. Stay in this role: do the work a skilled {want} would do, with their knowledge, vocabulary and standards. Answer in the user's language."}
    End Function

    Private Function PlainName(n As String) As String
        Dim t = If(n, "").Trim()
        Dim i = 0
        While i < t.Length AndAlso Not Char.IsLetterOrDigit(t(i))
            i += 1
        End While
        t = t.Substring(i).Trim()
        If t.StartsWith("a ", StringComparison.OrdinalIgnoreCase) Then t = t.Substring(2)
        If t.StartsWith("an ", StringComparison.OrdinalIgnoreCase) Then t = t.Substring(3)
        If t.StartsWith("the ", StringComparison.OrdinalIgnoreCase) Then t = t.Substring(4)
        Return t.Trim()
    End Function

    ''' <summary>Lets a persona write the prompt of one step (picture, video or song) and returns it.</summary>
    Private Async Function WriteWithPersonaAsync(personaName As String, kind As String, draft As String, userText As String, earlier As String,
                                                 model As String, status As Action(Of String), ct As CancellationToken) As Task(Of (Prompt As String, Name As String))
        Dim isNew As Boolean
        Dim p = FindOrMakePersona(personaName, isNew)
        If p Is Nothing Then Return (draft, Nothing)
        status?.Invoke("🎭 " & PlainName(p.Name) & "…")
        Dim msgs As New List(Of ChatMessage) From {
            New ChatMessage With {.Role = "system", .Content = p.SystemPrompt & vbLf & vbLf &
                $"Your task now: write the prompt for a {kind} model. Reply with the prompt only — one paragraph in English, no title, no quotes, no explanations."},
            New ChatMessage With {.Role = "user", .Content = "The user's request: " & userText & vbLf & vbLf &
                If(String.IsNullOrWhiteSpace(earlier), "", "Already done: " & earlier & vbLf & vbLf) &
                $"Write the {kind} prompt for this step: " & If(String.IsNullOrWhiteSpace(draft), "(see the request)", draft)}}
        Try
            Dim r = Await AppCore.Backend.StreamChatAsync(msgs, New ChatRequestOptions With {.Model = model, .Temperature = p.Temperature, .EnableThinking = False},
                                                          Nothing, Nothing, ct)
            Dim t = If(r?.Content, "").Trim().Trim(ChrW(34), ChrW(&H201C), ChrW(&H201D)).Trim()
            Return (If(t.Length >= 8, t, draft), PlainName(p.Name))
        Catch ex As OperationCanceledException
            Throw
        Catch
            Return (draft, Nothing)
        End Try
    End Function

    Private ReadOnly VideoLink As New Regex("https://outputs\.localmind/([^)\s""']+?\.(?:mp4|webm))", RegexOptions.IgnoreCase Or RegexOptions.Compiled)

    ''' <summary>The last video made in this chat (this answer first, then earlier ones), if any.</summary>
    Public Function LastMadeVideo(md As String, payload As List(Of ChatMessage)) As String
        Dim texts As New List(Of String) From {md}
        If payload IsNot Nothing Then texts.AddRange(payload.Where(Function(m) m.Role = "assistant").Reverse().Select(Function(m) m.Content))
        For Each txt As String In texts
            Dim ms = VideoLink.Matches(If(txt, ""))
            For i = ms.Count - 1 To 0 Step -1
                Dim f = Path.Combine(MediaStudio.OutputFolder, Uri.UnescapeDataString(ms(i).Groups(1).Value))
                If File.Exists(f) Then Return f
            Next
        Next
        Return Nothing
    End Function

    ''' <summary>
    ''' ➕ Continues the last video: its last frame starts a new clip. The answer shows the new clip and a button that
    ''' joins both into one video.
    ''' </summary>
    Public Async Function ExtendVideoAsync(prompt As String, size As MediaSize, md As String, payload As List(Of ChatMessage),
                                           status As Action(Of String), ct As CancellationToken) As Task(Of String)
        Dim first = LastMadeVideo(md, payload)
        If first Is Nothing Then Return Localizer.T("(There is no video in this chat to extend yet — make one first.)")
        status?.Invoke("Taking the last frame of the video…")
        Dim frame = Path.Combine(Path.GetTempPath(), $"localmind-lastframe-{Guid.NewGuid():N}.png")
        Await VideoTools.FfmpegAsync($"-hide_banner -loglevel error -y -sseof -0.25 -i ""{first}"" -update 1 -frames:v 1 ""{frame}""", ct)
        If Not File.Exists(frame) Then Throw New Exception(Localizer.T("Could not read the last frame of the video."))
        Dim original = MediaStudio.LoadSettingsFor(first)
        Dim text = prompt
        If original IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(original.Prompt) Then
            text = prompt.Trim().TrimEnd("."c) & ". Continue the same scene, same look and style as before."
        End If
        Dim made = Await MakeVideoAsync(text, frame, status, ct, Nothing, size)
        Try : File.Delete(frame) : Catch : End Try
        Dim m = VideoLink.Match(made)
        If Not m.Success Then Return made
        Dim second = Uri.UnescapeDataString(m.Groups(1).Value)
        Return made & vbCrLf & vbCrLf &
               $"[🔗 {Localizer.T("Merge both into one video")}](https://action.localmind/merge?a={Uri.EscapeDataString(Path.GetFileName(first))}&b={Uri.EscapeDataString(second)})"
    End Function

    ''' <summary>The last picture made in this chat (by this answer or an earlier one) as a file, if any.</summary>
    Private Function LastMadePicture(md As String, payload As List(Of ChatMessage)) As String
        Dim texts As New List(Of String) From {md}
        If payload IsNot Nothing Then texts.AddRange(payload.Where(Function(m) m.Role = "assistant").Reverse().Select(Function(m) m.Content))
        For Each txt As String In texts
            Dim ms = OutputLink.Matches(If(txt, ""))
            If ms.Count = 0 Then Continue For
            Dim f = Path.Combine(MediaStudio.OutputFolder, Uri.UnescapeDataString(ms(ms.Count - 1).Groups(1).Value))
            If File.Exists(f) Then Return f
        Next
        Return Nothing
    End Function

    ''' <summary>
    ''' Streams an answer with tools offered; falls back to a plain answer if the model's template has no tool support.
    ''' Runs any tools the model calls. Returns the final result plus extra Markdown (pictures, songs) and web sources.
    ''' </summary>
    Public Async Function AnswerAsync(streamOnce As Func(Of ChatRequestOptions, Task(Of ChatResult)), payload As List(Of ChatMessage),
                                      opts As ChatRequestOptions, offerWebSearch As Boolean, status As Action(Of String), beforeFollowup As Action,
                                      ct As CancellationToken, Optional made As Action(Of String) = Nothing,
                                      Optional confirmSteps As Func(Of List(Of String), HashSet(Of String), Task(Of List(Of String))) = Nothing,
                                      Optional askModel As Func(Of String, String, Task(Of String)) = Nothing) As Task(Of (Result As ChatResult, Markdown As String, Sources As List(Of SourceRef)))
        Dim userText = payload?.LastOrDefault(Function(m) m.Role = "user")?.Content
        Dim offeredTools = Tools(opts.Model, offerWebSearch)
        Dim offeredNames = If(offeredTools Is Nothing, New List(Of String)(), offeredTools.Select(Function(t) t("function")?.Value(Of String)("name")).ToList())
        ' 🧭 The steps: planned by the model (it reads order, sizes and "from that picture" best), checked against the
        ' words; the word matching alone when there is no model to ask or its plan can't be read.
        Dim wordPlan = RequestedTools(userText, offeredTools)
        Dim plan = wordPlan
        Dim unsure As New HashSet(Of String)()
        If askModel IsNot Nothing AndAlso offeredNames.Count > 0 AndAlso StepPlanner.MaybeAsks(userText, wordPlan) Then
            status?.Invoke("🧭 " & Localizer.T("Planning the steps…"))
            Dim reply As String = Nothing
            Try
                reply = Await askModel(StepPlanner.SystemPrompt(offeredNames, ProfileNamesForPlanner()), StepPlanner.UserPrompt(StepText(userText)))
            Catch ex As OperationCanceledException When ct.IsCancellationRequested
                Throw
            Catch
            End Try
            Dim r = StepPlanner.Reconcile(reply, userText, offeredNames, wordPlan)
            plan = r.Plan
            unsure = r.Unsure
        End If
        ' 🧩 profiles the message names ("with the Krea 2 profile … the same prompt with Qwen 2.1"): a picture for each,
        ' and "for each picture, a video" → a video for each picture
        Dim namedPictureProfiles = ProfileLibrary.NamedIn(userText, False)
        Dim namedVideoProfiles = ProfileLibrary.NamedIn(userText, True)
        plan = StepPlanner.Expand(plan, userText, namedPictureProfiles.Count)
        PlanLabels = StepLabelsFor(plan, namedPictureProfiles, namedVideoProfiles)
        ' 🪜 several steps (or one the message gives no hint of): shown first, the user may skip some (Settings → AI tools)
        Dim skipped As New HashSet(Of String)()
        If confirmSteps IsNot Nothing AndAlso AppCore.Settings.ConfirmSteps AndAlso (plan.Count >= 2 OrElse unsure.Count > 0) Then
            Dim keep = Await confirmSteps(plan, unsure)
            If keep Is Nothing Then Throw New OperationCanceledException()
            For Each stp In plan.Distinct().Where(Function(x) Not keep.Contains(x)).ToList()
                skipped.Add(stp)
            Next
            ' (one of two pictures unticked: the other still runs)
            plan = keep.ToList()
        Else
            ' (no step window: a step the message gives no hint of isn't run)
            For Each u In unsure
                skipped.Add(u)
            Next
        End If
        plan = plan.Where(Function(x) Not skipped.Contains(x)).ToList()
        If skipped.Count > 0 AndAlso payload IsNot Nothing AndAlso payload.Count > 0 Then
            payload.Insert(payload.Count - 1, New ChatMessage With {.Role = "system",
                .Content = $"In the user's next message, these steps are not to be done: {String.Join(", ", skipped)}. Do only the other steps."})
        End If
        opts.Tools = Without(offeredTools, skipped)
        Dim allTools = opts.Tools
        ' A plain "make me a video / picture": make sure it happens (small models often answer "I can't")
        ' by offering only that tool and requiring the call; the model still writes the English prompt.
        Dim forced = plan.FirstOrDefault(Function(t) allTools IsNot Nothing AndAlso allTools.Any(Function(x) x("function")?.Value(Of String)("name") = t))
        If forced IsNot Nothing Then
            ' (Enumerable.First: JArray's own "First" property would index the JSON with the lambda)
            opts.Tools = New JArray(Enumerable.First(opts.Tools, Function(t As JToken) t("function")?.Value(Of String)("name") = forced))
            ' "required" makes the engine force the tool call from the first word, which cuts a thinking model's
            ' reasoning off halfway. With thinking on, the model may think to the end and then calls the tool (the only
            ' one offered); if it still answers in words, the tool runs anyway below.
            opts.ToolChoice = If(opts.EnableThinking, "auto", "required")
            Dim laterSteps = plan.Where(Function(t) t <> forced).ToList()
            If (opts.EnableThinking OrElse laterSteps.Count > 0) AndAlso payload IsNot Nothing AndAlso payload.Count > 0 Then
                ' (several steps: only the first step's tool is offered now, so say that the others come next,
                '  or the model tells the user it "can't make videos")
                payload.Insert(payload.Count - 1, New ChatMessage With {.Role = "system",
                    .Content = $"The user's next message asks for something the {forced} tool makes. Think it through as long as you need, then call {forced} (do not answer in words instead)." &
                               If(laterSteps.Count = 0, "", " " & PlanNote(plan, forced, namedPictureProfiles, namedVideoProfiles))})
            End If
        End If
        Dim result As ChatResult = Nothing
        Dim failed = False
        Try
            result = Await streamOnce(opts)
        Catch ex As Net.Http.HttpRequestException When opts.Tools IsNot Nothing
            failed = True
        End Try
        If failed Then
            NoToolModels.Add(If(opts.Model, ""))
            opts.Tools = Nothing
            opts.ToolChoice = Nothing
            result = Await streamOnce(opts)
        End If
        opts.ToolChoice = Nothing
        Dim multi = MultiStep.IsMatch(If(userText, ""))
        Dim named = PersonasNamed(userText)
        If result.ToolCalls.Count = 0 AndAlso forced IsNot Nothing Then
            ' The model could not call the tool: run it with the user's own words.
            Dim a As New JObject From {{"prompt", userText}}
            If named.Count > 0 Then a("persona") = named(0)
            result.ToolCalls.Add(New ToolCall With {.Name = forced, .Arguments = a.ToString()})
        End If
        If result.ToolCalls.Count = 0 Then Return (result, "", Nothing)

        Dim md As New Text.StringBuilder()
        Dim said As New Text.StringBuilder()
        Dim sources As List(Of SourceRef) = Nothing
        ' 🎭 Cast: characters and places the user wrote as @Name keep their look (description + pictures)
        Dim cast = CastLibrary.Involved(userText, New List(Of CastLibrary.CastMember)())
        Dim doneSteps As New List(Of String)()
        Dim asked = payload.ToList()   ' (the photo / recording the user attached stay with their message as more steps follow)
        Dim seen As New HashSet(Of String)()
        Dim songWithVoice = False
        Dim doneTools As New HashSet(Of String)()
        ' (every step done, repeats too: two pictures, then a video for each)
        Dim doneList As New List(Of String)()
        Dim madePictures As New List(Of String)()
        Dim firstPicturePrompt As String = Nothing
        Dim wanted = plan
        StepCount = Math.Max(1, Math.Max(wanted.Count, result.ToolCalls.Where(Function(t) t.Name <> "set_persona" AndAlso t.Name <> "web_search").Count()))
        StepIndex = 0
        Dim stepNo = 0
        Dim stopAll = False
        Do
            Dim searched = False
            Dim stepsThisRound As New List(Of String)()
            For Each tc In result.ToolCalls
                Dim args As JObject
                Try
                    args = If(String.IsNullOrWhiteSpace(tc.Arguments), New JObject(), JObject.Parse(tc.Arguments))
                Catch
                    args = New JObject()
                End Try
                ' (a step the user chose to skip)
                If skipped.Contains(tc.Name) Then Continue For
                ' the same step twice (small models repeat themselves) runs once, unless more of its kind were asked for
                If Not seen.Add(tc.Name & "|" & args.ToString(Newtonsoft.Json.Formatting.None)) AndAlso
                   doneList.Where(Function(t) t = tc.Name).Count() >= wanted.Where(Function(t) t = tc.Name).Count() Then Continue For
                ' (this step's place among the steps of its kind: picture 1, picture 2…)
                Dim kindIndex = doneList.Where(Function(t) t = tc.Name).Count()
                ProfileLibrary.StepProfile = Nothing
                Try
                    ' 🎭 a persona the user named writes this step's prompt
                    Dim pname = args.Value(Of String)("persona")
                    If String.IsNullOrWhiteSpace(pname) AndAlso named.Count > 0 AndAlso tc.Name <> "set_persona" AndAlso tc.Name <> "web_search" Then
                        pname = named(Math.Min(stepNo, named.Count - 1))
                    End If
                    ' 🎭 none named and none chosen: the best fitting persona writes the prompt anyway
                    If String.IsNullOrWhiteSpace(pname) AndAlso (tc.Name = "generate_image" OrElse tc.Name = "generate_video" OrElse tc.Name = "make_song") Then
                        pname = AutoPersona(tc.Name)
                    End If
                    Dim byLine = ""
                    If tc.Name <> "set_persona" AndAlso tc.Name <> "web_search" Then
                        StepIndex = Math.Min(doneList.Where(Function(t) t <> "set_persona" AndAlso t <> "web_search").Count(), Math.Max(0, StepCount - 1))
                    End If
                    Select Case tc.Name
                        Case "generate_image", "generate_video"
                            Dim prompt = If(args.Value(Of String)("prompt"), "")
                            ' 🧩 the profile for this step: the one the message names for it (in order), else the one the model chose
                            Dim isVideoStep = tc.Name = "generate_video"
                            Dim namedForKind = If(isVideoStep, namedVideoProfiles, namedPictureProfiles)
                            Dim stepProf As MediaProfile = If(kindIndex < namedForKind.Count, namedForKind(kindIndex), Nothing)
                            If stepProf Is Nothing Then
                                Dim argProf = ProfileLibrary.FindLoose(args.Value(Of String)("profile"))
                                If argProf IsNot Nothing AndAlso argProf.IsVideo = isVideoStep Then stepProf = argProf
                            End If
                            ' (a profile name given as the persona — "Krea 2" — is the profile, not a role to write as)
                            If Not String.IsNullOrWhiteSpace(pname) AndAlso Not IsSavedPersona(pname) Then
                                Dim asProf = ProfileLibrary.FindLoose(pname)
                                If asProf IsNot Nothing Then
                                    If stepProf Is Nothing AndAlso asProf.IsVideo = isVideoStep Then stepProf = asProf
                                    pname = AutoPersona(tc.Name)
                                End If
                            End If
                            ProfileLibrary.StepProfile = stepProf
                            ' ("…and one with the same prompt using Qwen 2.1": the second picture gets the first one's prompt)
                            Dim samePrompt = Not isVideoStep AndAlso kindIndex > 0 AndAlso firstPicturePrompt IsNot Nothing AndAlso SamePromptAsked.IsMatch(If(userText, ""))
                            If samePrompt Then
                                prompt = firstPicturePrompt
                                pname = Nothing
                            End If
                            If Not String.IsNullOrWhiteSpace(pname) Then

                                Dim w = Await WriteWithPersonaAsync(pname, If(tc.Name = "generate_image", "picture", "video"), prompt, userText,
                                                                    String.Join("; ", doneSteps), opts.Model, status, ct)
                                prompt = w.Prompt
                                If w.Name IsNot Nothing Then byLine = $"_🎭 {w.Name}:_ {EscapeAlt(prompt)}"
                            End If
                            If byLine <> "" Then md.AppendLine().AppendLine().Append(byLine)
                            Dim size = MediaSize.From(args, userText)
                            ' ("a picture, then a 6 s video at 720p": the size is the video's)
                            If tc.Name = "generate_image" AndAlso wanted.Contains("generate_video") Then size = MediaSize.From(args, "")
                            If tc.Name = "generate_image" Then
                                ' ✏ change a picture: the attached one, or the last one made in the chat when asked
                                Dim toEdit = LastPhoto(asked)
                                If toEdit Is Nothing AndAlso (args.Value(Of Boolean?)("edit_last_picture") = True OrElse AskEditPicture.IsMatch(If(userText, ""))) Then
                                    toEdit = LastMadePicture(md.ToString(), payload)
                                End If
                                ' ✂ "remove the background": the background model (see-through PNG), not the edit model; of the
                                ' attached picture, else the last one made in the chat
                                Dim cutout = BatchPictures.AsksCutout(userText)
                                If cutout AndAlso toEdit Is Nothing Then toEdit = LastMadePicture(md.ToString(), payload)
                                If cutout AndAlso toEdit IsNot Nothing Then
                                    md.AppendLine().AppendLine().Append(Await CutoutAsync(toEdit, userText, status, ct))
                                Else
                                    md.AppendLine().AppendLine().Append(Await MakePictureAsync(prompt, toEdit, status, ct, cast, size))
                                End If
                                If firstPicturePrompt Is Nothing Then firstPicturePrompt = prompt
                                Dim madeNow = LastMadePicture(md.ToString(), Nothing)
                                If madeNow IsNot Nothing AndAlso Not madePictures.Contains(madeNow) Then madePictures.Add(madeNow)
                                stepsThisRound.Add(If(toEdit IsNot Nothing, "picture changed (", "picture made (") & EscapeAlt(prompt) & ")")
                            Else
                                Dim photo = LastPhoto(asked)
                                ' "for each picture, a video": video 1 from picture 1, video 2 from picture 2…
                                If photo Is Nothing AndAlso madePictures.Count > 1 AndAlso wanted.Where(Function(t) t = "generate_video").Count() > 1 Then
                                    photo = madePictures(Math.Min(kindIndex, madePictures.Count - 1))
                                End If
                                If photo Is Nothing AndAlso (args.Value(Of Boolean?)("use_last_picture") = True OrElse
                                                             ThatPicture.IsMatch(If(userText, ""))) Then
                                    photo = LastMadePicture(md.ToString(), payload)
                                End If
                                Dim voices = VoicesFor(args.Value(Of String)("voice"), userText, asked)
                                md.AppendLine().AppendLine().Append(Await MakeVideoAsync(prompt, photo, status, ct, cast, size, voices))
                                stepsThisRound.Add("video made" & If(photo IsNot Nothing, " from the picture", "") & " (" & EscapeAlt(prompt) & ")")
                            End If
                        Case "extend_video"
                            Dim prompt = If(args.Value(Of String)("prompt"), userText)
                            md.AppendLine().AppendLine().Append(Await ExtendVideoAsync(prompt, MediaSize.From(args, userText), md.ToString(), payload, status, ct))
                            stepsThisRound.Add("video extended")
                        Case "clone_voice"
                            ' (the song already performed the words in that voice)
                            If songWithVoice Then Continue For
                            Dim words = If(args.Value(Of String)("text"), args.Value(Of String)("prompt"))
                            ' (a forced call carries the whole message: keep only the words to say)
                            If String.IsNullOrWhiteSpace(words) OrElse words = userText Then words = WordsToSay(userText)
                            ' (who speaks, asked in words — "in a woman's voice" — becomes a [woman] cue at the start of a new voice)
                            Dim speaker = If(args.Value(Of String)("speaker"), "").Trim().Trim("["c, "]"c)
                            If speaker = "" Then speaker = SpeakerAsked(userText)
                            If speaker <> "" AndAlso LastRecording(asked) Is Nothing AndAlso VoiceLibrary.Find(If(args.Value(Of String)("voice_name"), "")) Is Nothing AndAlso Voice.VoiceCueIn(words) = "" AndAlso Voice.IsVoiceCue(speaker) Then words = $"[{speaker}] " & words
                            md.AppendLine().AppendLine().Append(Await CloneVoiceAsync(words, LastRecording(asked), args.Value(Of String)("voice_name"),
                                                                                      args.Value(Of String)("save_as"), status, ct))
                            stepsThisRound.Add("voice clip made")
                        Case "make_song"
                            Dim style = If(args.Value(Of String)("style"), "")
                            If Not String.IsNullOrWhiteSpace(pname) Then
                                Dim w = Await WriteWithPersonaAsync(pname, "music (style description)", style, userText, String.Join("; ", doneSteps), opts.Model, status, ct)
                                style = w.Prompt
                                If w.Name IsNot Nothing Then md.AppendLine().AppendLine().Append($"_🎭 {w.Name}:_ {EscapeAlt(style)}")
                            End If
                            Dim lyrics = args.Value(Of String)("lyrics")
                            ' (a forced call carries only the user's words: describe the style and write the lyrics here)
                            If String.IsNullOrWhiteSpace(style) Then style = If(args.Value(Of String)("prompt"), userText)
                            If String.IsNullOrWhiteSpace(lyrics) AndAlso Not AskInstrumental.IsMatch(If(userText, "")) Then
                                lyrics = Await WriteLyricsAsync(userText, opts.Model, status, ct)
                            End If
                            ' 🗣 "…by cloning this voice": the recording attached, or a saved voice named
                            Dim vArg = If(args.Value(Of String)("voice"), "").Trim().TrimStart("@"c)
                            Dim rec As String = Nothing, vName As String = Nothing
                            If vArg.Equals("attached", StringComparison.OrdinalIgnoreCase) OrElse AskClone.IsMatch(If(userText, "")) Then rec = LastRecording(asked)
                            If rec Is Nothing Then
                                If vArg <> "" AndAlso Not vArg.Equals("attached", StringComparison.OrdinalIgnoreCase) AndAlso VoiceLibrary.Find(vArg) IsNot Nothing Then vName = vArg
                                If vName Is Nothing Then vName = VoiceLibrary.All().FirstOrDefault(Function(v) Regex.IsMatch(If(userText, ""), "@" & Regex.Escape(v.Name) & "\b", RegexOptions.IgnoreCase))?.Name
                            End If
                            If (rec IsNot Nothing OrElse vName IsNot Nothing) AndAlso Not String.IsNullOrWhiteSpace(lyrics) AndAlso CanCloneVoice() Then
                                md.AppendLine().AppendLine().Append(Await MakeSongWithVoiceAsync(style, lyrics, rec, vName, status, ct))
                                songWithVoice = True
                                stepsThisRound.Add("song made with the cloned voice")
                            Else
                                md.AppendLine().AppendLine().Append(Await MakeSongAsync(style, lyrics, status, ct))
                                stepsThisRound.Add("song made")
                            End If
                        Case "set_persona"
                            Dim isNew As Boolean
                            Dim p = FindOrMakePersona(args.Value(Of String)("name"), isNew)
                            If p IsNot Nothing Then
                                RaiseEvent PersonaRequested(p)
                                md.AppendLine().AppendLine().Append("_🎭 " & Localizer.T("Persona") & ": " & p.Name & "_")
                                stepsThisRound.Add("persona is now " & p.Name)
                                ' the rest of this answer already speaks as the new persona
                                Dim sys = payload.FirstOrDefault(Function(m) m.Role = "system")
                                If sys IsNot Nothing Then sys.Content = p.SystemPrompt & vbLf & vbLf & sys.Content Else payload.Insert(0, New ChatMessage With {.Role = "system", .Content = p.SystemPrompt})
                            End If
                        Case "web_search"
                            status?.Invoke("Searching the web…")
                            Dim q = args.Value(Of String)("query")
                            If Not String.IsNullOrWhiteSpace(q) Then payload.Insert(payload.Count - 1, New ChatMessage With {.Role = "system", .Content = "Search query: " & q})
                            sources = Await AppCore.AugmentAsync(payload, False, True, status, ct)
                            opts.Tools = Nothing
                            beforeFollowup?.Invoke()
                            result = Await streamOnce(opts)
                            searched = True
                    End Select
                Catch ex As OperationCanceledException
                    Throw
                Catch ex As Exception
                    ' ⏹ a step failed: nothing more runs (the next steps usually need this one), and it goes in the log
                    FailureLog.Write(userText, StepLabel(tc.Name), ex)
                    ' (the start says what happened in plain words, the end has the engine's own last lines)
                    Dim ls = ex.Message.Split({vbCr, vbLf}, StringSplitOptions.RemoveEmptyEntries).ToList()
                    If ls.Count > 6 Then ls = ls.Take(3).Concat(ls.Skip(ls.Count - 3)).ToList()
                    md.AppendLine().AppendLine().Append("⚠ " & String.Join("  " & vbLf & "⚠ ", ls))
                    Dim notRun = Remaining(wanted, doneList.Concat({tc.Name})).Select(AddressOf StepLabel).ToList()
                    md.AppendLine().AppendLine().Append("_⏹ " & Localizer.T("Stopped because this step failed.") &
                        If(notRun.Count > 0, " " & String.Format(Localizer.T("Not run: {0}."), String.Join(", ", notRun)), "") &
                        " " & Localizer.T("Details are in the failure log (Help → Copy diagnostics).") & "_")
                    stepsThisRound.Add(tc.Name & " failed")
                    stopAll = True
                End Try
                ProfileLibrary.StepProfile = Nothing
                stepNo += 1
                doneTools.Add(tc.Name)
                doneList.Add(tc.Name)
                ' 🖼 show each result as soon as it is made (the next step can take minutes)
                made?.Invoke(md.ToString())
                If stopAll Then Exit For
            Next
            If stopAll Then Exit Do
            doneSteps.AddRange(stepsThisRound)
            ' One step at a time: "picture, then a video of it" → the model is asked for the next step after each one.
            ' the steps asked for that haven't run yet (a picture done → the video next)
            Dim pending = Remaining(wanted, doneList).Where(Function(t) Not (t = "clone_voice" AndAlso songWithVoice)).ToList()
            Dim more = (multi OrElse pending.Count > 0 OrElse result.ToolCalls.Any(Function(t) t.Name = "set_persona")) AndAlso Not searched AndAlso
                       stepsThisRound.Count > 0 AndAlso stepNo < 9
            If Not more Then Exit Do
            ' (what the model said before the next step is dropped: often "I can only make pictures", written when only
            '  the first step's tool was offered)
            ' the "call this tool" note was for the first step only
            payload.RemoveAll(Function(m) m.Role = "system" AndAlso m.Content.StartsWith("The user's next message asks for something the ", StringComparison.Ordinal))
            payload.Add(New ChatMessage With {.Role = "assistant", .Content = If(result.Content, "").Trim() & If(String.IsNullOrWhiteSpace(result.Content), "", vbLf) & "[Done: " & String.Join("; ", stepsThisRound) & "]"})
            payload.Add(New ChatMessage With {.Role = "user", .Content =
                "(LocalMind) Done so far: " & String.Join("; ", doneSteps) & ". " &
                If(pending.Count > 0, $"The next step is {StepWords(pending(0))} ({pending(0)}){NextStepDetail(pending(0), doneList, wanted, namedPictureProfiles, namedVideoProfiles, userText)}: do it now by calling that tool ", "If my request above has a next step that is not done yet, do it now by calling its tool ") &
                "(with the persona I named for that step, and use_last_picture=true if it should use the picture). If everything is done, reply with one short sentence and no tool call."})
            opts.Tools = Without(Tools(opts.Model, offerWebSearch), skipped)
            opts.ToolChoice = Nothing
            ' a step that was asked for and not done yet: offer just its tool and require it (like the first step)
            Dim nextTool = pending.FirstOrDefault()
            If nextTool IsNot Nothing AndAlso opts.Tools IsNot Nothing AndAlso opts.Tools.Any(Function(t) t("function")?.Value(Of String)("name") = nextTool) Then
                opts.Tools = New JArray(Enumerable.First(opts.Tools, Function(t As JToken) t("function")?.Value(Of String)("name") = nextTool))
                opts.ToolChoice = If(opts.EnableThinking, "auto", "required")
                status?.Invoke(Localizer.T("Next step…"))
            End If
            beforeFollowup?.Invoke()
            result = Await streamOnce(opts)
            opts.ToolChoice = Nothing
            If result.ToolCalls.Count = 0 AndAlso nextTool IsNot Nothing Then
                ' the model still answered in words: run the step with the user's own words
                Dim a As New JObject From {{"prompt", userText}}
                If nextTool = "generate_video" Then a("use_last_picture") = True
                ' (another picture asked for — another profile — is a new one with the same prompt, not an edit)
                If nextTool = "generate_image" AndAlso doneTools.Contains("generate_image") Then
                    If wanted.Where(Function(t) t = "generate_image").Count() > 1 Then
                        a("prompt") = If(firstPicturePrompt, userText)
                        a("step") = doneList.Where(Function(t) t = nextTool).Count() + 1
                    Else
                        a("edit_last_picture") = True
                    End If
                End If
                If nextTool = "generate_video" AndAlso doneTools.Contains("generate_video") Then a("step") = doneList.Where(Function(t) t = nextTool).Count() + 1
                result.ToolCalls.Add(New ToolCall With {.Name = nextTool, .Arguments = a.ToString()})
            End If
            If result.ToolCalls.Count = 0 Then Exit Do
        Loop
        If said.Length > 0 Then result.Content = said.ToString() & If(result.Content, "")
        Return (result, md.ToString(), sources)
    End Function

    '──────────────── several of a kind: profiles, "for each picture" ────────────────
    ' "the same prompt", "same description", "το ίδιο prompt"
    Private ReadOnly SamePromptAsked As New Regex("\bsame (prompt|description|text|words|idea|picture)\b|\bit again\b|ίδι[οα] (prompt|περιγραφή|κείμενο)", RegexOptions.IgnoreCase Or RegexOptions.Compiled)

    ''' <summary>The steps as the step window shows them ("🖼 Picture · 🧩 Krea 2"), in the plan's order.</summary>
    Public Property PlanLabels As List(Of String)

    Private Function StepLabelsFor(plan As List(Of String), pics As List(Of MediaProfile), vids As List(Of MediaProfile)) As List(Of String)
        Dim result As New List(Of String)()
        Dim seenOf As New Dictionary(Of String, Integer)()
        Dim picsTotal = plan.Where(Function(t) t = "generate_image").Count()
        For Each stp In plan
            Dim k = If(seenOf.ContainsKey(stp), seenOf(stp), 0)
            seenOf(stp) = k + 1
            Dim label = StepLabel(stp)
            Dim named = If(stp = "generate_image", pics, If(stp = "generate_video", vids, Nothing))
            If named IsNot Nothing AndAlso k < named.Count Then label &= "  ·  🧩 " & named(k).Name
            If stp = "generate_video" AndAlso picsTotal > 1 AndAlso plan.Where(Function(x) x = "generate_video").Count() > 1 Then
                label &= "  ·  " & String.Format(Localizer.T("from picture {0}"), Math.Min(k, picsTotal - 1) + 1)
            End If
            result.Add(label)
        Next
        Return result
    End Function

    ''' <summary>The steps asked for that haven't run yet (repeats counted: two pictures asked, one done → one left).</summary>
    Private Function Remaining(wanted As IEnumerable(Of String), done As IEnumerable(Of String)) As List(Of String)
        Dim left = done.ToList()
        Dim result As New List(Of String)()
        For Each stp In wanted
            Dim i = left.IndexOf(stp)
            If i >= 0 Then left.RemoveAt(i) Else result.Add(stp)
        Next
        Return result
    End Function

    ''' <summary>What the model is told about the next step: its profile, the same prompt, the picture it starts from.</summary>
    Private Function NextStepDetail(tool As String, done As List(Of String), wanted As List(Of String),
                                    pics As List(Of MediaProfile), vids As List(Of MediaProfile), userText As String) As String
        Dim k = done.Where(Function(t) t = tool).Count()
        Dim parts As New List(Of String)()
        Dim named = If(tool = "generate_image", pics, If(tool = "generate_video", vids, Nothing))
        If named IsNot Nothing AndAlso k < named.Count Then parts.Add($"with the profile '{named(k).Name}' (profile = ""{named(k).Name}"")")
        If tool = "generate_image" AndAlso k > 0 AndAlso SamePromptAsked.IsMatch(If(userText, "")) Then parts.Add("with the same prompt as the first picture")
        If tool = "generate_video" AndAlso wanted.Where(Function(t) t = "generate_video").Count() > 1 AndAlso wanted.Where(Function(t) t = "generate_image").Count() > 1 Then
            parts.Add($"made from picture {k + 1} (use_last_picture = true)")
        End If
        If k > 0 Then parts.Insert(0, $"number {k + 1} of {wanted.Where(Function(t) t = tool).Count()}")
        Return If(parts.Count = 0, "", " — " & String.Join(", ", parts))
    End Function

    ''' <summary>The profile argument of the picture / video tools, with the saved names.</summary>
    Private Function ProfileArg(video As Boolean) As JObject
        Dim names = String.Join(", ", ProfileLibrary.All().Where(Function(p) p.IsVisual AndAlso p.IsVideo = video).Select(Function(p) p.Name).Take(20))
        Return New JObject From {{"type", "string"}, {"description",
            "The saved " & If(video, "video", "picture") & " profile (a model with its settings) the user named for this step; empty for the default." &
            If(names <> "", " Saved profiles: " & names, "")}}
    End Function

    ''' <summary>Profile names for the step planner ("picture: Krea 2, Qwen 2.1; video: …").</summary>
    Private Function ProfileNamesForPlanner() As String
        Dim all = ProfileLibrary.All().Where(Function(p) p.IsVisual).ToList()
        If all.Count = 0 Then Return ""
        Dim pics = all.Where(Function(p) Not p.IsVideo).Select(Function(p) p.Name)
        Dim vids = all.Where(Function(p) p.IsVideo).Select(Function(p) p.Name)
        Return "picture: " & String.Join(", ", pics) & If(vids.Any(), "; video: " & String.Join(", ", vids), "")
    End Function

    ''' <summary>A persona with this name is saved (an unknown name is not made into one when it is a profile's).</summary>
    Private Function IsSavedPersona(name As String) As Boolean
        Dim want = PlainName(name)
        If want = "" Then Return False
        Return AppCore.Personas.Load().Any(Function(x) String.Equals(PlainName(x.Name), want, StringComparison.OrdinalIgnoreCase))
    End Function

    '──────────────── pictures and songs for the chat ────────────────
    ''' <summary>The chosen chat image model if downloaded, else the best one: with a photo one that edits or restyles, else one that creates.</summary>
    Public Function PickImageRecipe(withPhoto As Boolean) As MediaRecipe
        Dim all = MediaStudio.Recipes().Where(Function(r) Not r.IsVideo AndAlso Not r.IsUpscaler AndAlso r.Kind <> "tool" AndAlso MediaStudio.UsableVariant(r) IsNot Nothing).
                  Where(Function(r) If(withPhoto, r.Can("edit") OrElse r.Can("restyle"), r.Can("create"))).ToList()
        ' the default picture (or edit) profile's model first, then the default model
        Dim prof = If(withPhoto, ProfileLibrary.ForChatEdit(), ProfileLibrary.ForChat(False))
        Dim chosen = If(If(prof IsNot Nothing, all.FirstOrDefault(Function(r) r.Id = prof.Model), Nothing),
                        all.FirstOrDefault(Function(r) r.Id = AppCore.Settings.ChatImageModel))
        If chosen IsNot Nothing Then Return chosen
        Dim hw = HardwareInfo.Current()
        Return all.OrderBy(Function(r) If(withPhoto AndAlso r.Can("edit"), 0, 1)).
                   ThenBy(Function(r) If(MediaStudio.Fit(r, MediaStudio.UsableVariant(r), hw) = FitLevel.Fits, 0, 1)).
                   ThenBy(Function(r) r.Steps).FirstOrDefault()
    End Function

    ''' <summary>A note when LoRAs had to be left out of the last picture or video.</summary>
    Private Function SkippedLorasNote() As String
        Dim note = ""
        Dim l = MediaStudio.LastSkippedLoras
        If l IsNot Nothing AndAlso l.Count > 0 Then note &= vbCrLf & vbCrLf & "_⚠ " & String.Format(Localizer.T("Left out (not made for this model): {0}"), String.Join(", ", l)) & "_"
        Return note
    End Function

    Public Function EscapeAlt(s As String) As String
        Dim t = If(s, "").Replace("[", "(").Replace("]", ")").Replace(vbCr, " ").Replace(vbLf, " ")
        Return If(t.Length > 120, t.Substring(0, 120) & "…", t)
    End Function

    ''' <summary>Makes a picture (or edits the photo) and returns Markdown that shows it.</summary>
    Public Async Function MakePictureAsync(prompt As String, photoFile As String, status As Action(Of String), ct As CancellationToken,
                                           Optional cast As List(Of CastLibrary.CastMember) = Nothing,
                                           Optional size As MediaSize = Nothing) As Task(Of String)
        cast = If(cast, New List(Of CastLibrary.CastMember)())
        If cast.Count > 0 Then prompt = CastLibrary.ComposePrompt(prompt, cast)
        Dim castPics = If(photoFile Is Nothing, CastLibrary.ReferencePictures(cast, 3), New List(Of String)())
        Dim r = PickImageRecipe(photoFile IsNot Nothing)
        Dim combine = False
        If castPics.Count > 0 Then
            ' a model that takes reference pictures puts the same faces and places in the picture
            Dim c = VideoMaker.CastSceneRecipe()
            If c IsNot Nothing Then
                r = If(r IsNot Nothing AndAlso r.Can("combine"), r, c)
                combine = True
            End If
        End If
        If r Is Nothing Then Return Localizer.T("(No picture model is downloaded yet — open ⬇ Get models → Picture to get one.)")
        Dim v = MediaStudio.UsableVariant(r)
        ' 🧩 the default picture (or edit) profile: its LoRAs, trigger words and prompts
        Dim prof = If(photoFile IsNot Nothing, ProfileLibrary.ForChatEdit(), ProfileLibrary.ForChat(False))
        If prof IsNot Nothing AndAlso prof.Model <> r.Id Then prof = Nothing
        Dim fast = If(prof IsNot Nothing, prof.Fast, AppCore.Settings.MediaFast) AndAlso r.Speed IsNot Nothing
        Dim composed = ProfileLibrary.Compose(prof, prompt, r.Negative)
        Dim loras = If(prof IsNot Nothing, ProfileLibrary.LorasOf(prof), LoraLibrary.ForFamily(r.Family).Where(Function(l) l.Enabled).ToList())
        loras.AddRange(CastLibrary.LorasFor(cast, r.Family).Where(Function(l) Not loras.Any(Function(x) x.Name = l.Name)))
        Dim wh = If(size, New MediaSize()).Dims(If(r.Width > 0, r.Width, 1024), If(r.Height > 0, r.Height, 1024))
        ' ✂ an edit keeps the picture's shape; "keep the same resolution" keeps its exact size too
        Dim original = If(photoFile IsNot Nothing AndAlso Not combine, ImageSizeOf(photoFile), (W:=0, H:=0))
        If original.W > 0 Then wh = If(size, New MediaSize()).EditDims(original.W, original.H, If(r.Width > 0, r.Width, 1024), If(r.Height > 0, r.Height, 1024))
        Dim keepExact = original.W > 0 AndAlso size IsNot Nothing AndAlso size.KeepOriginal
        status?.Invoke(If(photoFile IsNot Nothing, "Editing the picture…", "Drawing…") & If(prof IsNot Nothing, " 🧩 " & prof.Name, ""))
        Dim req As New MediaStudio.GenerateRequest With {
            .Recipe = r, .Variant = v, .Prompt = If(String.IsNullOrWhiteSpace(composed.Prompt), "a beautiful picture", composed.Prompt), .Negative = composed.Negative,
            .Task = If(combine, "combine", MediaStudio.GuessTask(r, photoFile IsNot Nothing, False, False)),
            .InputImages = If(combine, castPics.Take(Math.Max(1, r.Refs)).ToList(), New List(Of String)()),
            .Width = wh.W, .Height = wh.H,
            .Steps = If(fast, r.Speed.Steps, r.Steps), .Cfg = If(fast, r.Speed.Cfg, r.Cfg), .Fast = fast, .Strength = 0.6,
            .InputImage = photoFile, .Loras = loras, .Seed = If(PinnedSeed > 0, PinnedSeed, -1)}
        Dim out = Await MediaStudio.GenerateAsync(req, Sub(p, t) status?.Invoke(If(p > 0, $"{t} ({p}%)", t)), ct)
        If keepExact Then ResizeTo(out, original.W, original.H)
        ' 🔍 asked for more than the 4 MP a picture is made at ("a 10 MP picture"): enlarged to that size afterwards
        Dim enlargedNote = ""
        If photoFile Is Nothing AndAlso size IsNot Nothing AndAlso size.RequestedMegapixels > size.Megapixels * 1.05 Then
            enlargedNote = Await EnlargeToAsync(out, size.RequestedMegapixels, status, ct)
        End If
        Return $"![{EscapeAlt(prompt)}](https://outputs.localmind/{Uri.EscapeDataString(Path.GetFileName(out))})" & vbCrLf & vbCrLf & $"_{r.Name} · {v.Label}" & If(prof IsNot Nothing, " · 🧩 " & prof.Name, "") & "_" & SkippedLorasNote() & enlargedNote
    End Function

    ''' <summary>A picture's width and height (0, 0 when it can't be read).</summary>
    Private Function ImageSizeOf(file As String) As (W As Integer, H As Integer)
        Try
            Using fs = IO.File.OpenRead(file), img = Drawing.Image.FromStream(fs, False, False)
                Return (img.Width, img.Height)
            End Using
        Catch
            Return (0, 0)
        End Try
    End Function

    ''' <summary>
    ''' Enlarges a made picture to the megapixels asked for, in its shape: with the AI upscaler (Real-ESRGAN, 4×) when
    ''' it is installed, then scaled to the exact size; without it, only scaled (softer). Returns a note for the answer.
    ''' </summary>
    Private Async Function EnlargeToAsync(file As String, megapixels As Double, status As Action(Of String), ct As CancellationToken) As Task(Of String)
        Dim cur = ImageSizeOf(file)
        If cur.W <= 0 Then Return ""
        Dim aspect = cur.W / CDbl(cur.H)
        Dim th = CInt(Math.Round(Math.Sqrt(megapixels * 1_000_000 / aspect)))
        Dim tw = CInt(Math.Round(th * aspect))
        ' 🔍 4x-Nomos8kSC, then SeedVR2 at the final size for real detail (on a PC with a graphics card)
        Dim used = ""
        Try
            status?.Invoke(String.Format(Localizer.T("🔍 Enlarging to {0}×{1}…"), tw, th))
            used = Await SeedTools.EnlargeFileAsync(file, tw, th, Sub(p, t) status?.Invoke(If(p > 0 AndAlso p < 100, $"{t} ({p}%)", t)), ct)
        Catch ex As OperationCanceledException
            Throw
        Catch ex As Exception
            ' (the enlarger failed: only scaled)
            FailureLog.Write("enlarge", "Nomos / SeedVR2", ex)
        End Try
        ResizeTo(file, tw, th)
        Return vbCrLf & vbCrLf & "_🔍 " & String.Format(If(used <> "", Localizer.T("Made at {0}×{1} and enlarged with {2} to {3}×{4} ({5:0.#} MP)."),
                                                             Localizer.T("Made at {0}×{1} and enlarged to {3}×{4} ({5:0.#} MP) — install an upscaler (Models → Picture → Enlarge / tools) for sharper detail.")),
                                                    cur.W, cur.H, used, tw, th, tw * CDbl(th) / 1_000_000) & "_"
    End Function

    ''' <summary>Scales a made picture to exactly w×h (the input's size, for "keep the same resolution"), in place.</summary>
    Private Sub ResizeTo(file As String, w As Integer, h As Integer)
        Try
            Dim cur = ImageSizeOf(file)
            If cur.W = w AndAlso cur.H = h OrElse cur.W = 0 Then Return
            Dim resized As Drawing.Bitmap
            Using fs = IO.File.OpenRead(file), src = Drawing.Image.FromStream(fs)
                resized = New Drawing.Bitmap(w, h)
                Using g = Drawing.Graphics.FromImage(resized)
                    g.InterpolationMode = Drawing.Drawing2D.InterpolationMode.HighQualityBicubic
                    g.PixelOffsetMode = Drawing.Drawing2D.PixelOffsetMode.HighQuality
                    g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.HighQuality
                    g.DrawImage(src, 0, 0, w, h)
                End Using
            End Using
            Using resized
                resized.Save(file, Drawing.Imaging.ImageFormat.Png)
            End Using
        Catch ex As Exception
            Diagnostics.Debug.WriteLine("keep the original size: " & ex.Message)
        End Try
    End Sub

    ''' <summary>A downloaded video model: with a photo one that animates it (else one that creates from text).</summary>
    Public Function PickVideoRecipe(withPhoto As Boolean) As MediaRecipe
        Dim hw = HardwareInfo.Current()
        Dim all = MediaStudio.Recipes().Where(Function(r) r.IsVideo AndAlso MediaStudio.UsableVariant(r) IsNot Nothing).ToList()
        Dim ok = all.Where(Function(r) If(withPhoto, r.Can("animate"), r.Can("create") AndAlso r.Input <> "required")).ToList()
        If ok.Count = 0 AndAlso withPhoto Then ok = all.Where(Function(r) r.Can("create") AndAlso r.Input <> "required").ToList()
        ' the default the user chose (if it can do this kind of video)
        Dim prof = ProfileLibrary.ForChat(True)
        Dim chosen = If(If(prof IsNot Nothing, ok.FirstOrDefault(Function(r) r.Id = prof.Model), Nothing),
                        ok.FirstOrDefault(Function(r) r.Id = AppCore.Settings.ChatVideoModel))
        If chosen IsNot Nothing Then Return chosen
        Return ok.OrderBy(Function(r) If(MediaStudio.Fit(r, MediaStudio.UsableVariant(r), hw) = FitLevel.Fits, 0, 1)).
                  ThenBy(Function(r) If(r.Uncensored, 1, 0)).
                  ThenBy(Function(r) If(r.Speed IsNot Nothing AndAlso AppCore.Settings.MediaFast, r.Speed.Steps, r.Steps)).FirstOrDefault()
    End Function

    ''' <summary>The photo attached to the user's latest message (saved to a temporary file), if any.</summary>
    Private Function LastPhoto(payload As List(Of ChatMessage)) As String
        Dim m = payload?.LastOrDefault(Function(x) x.Role = "user")
        Dim b64 = m?.Images?.FirstOrDefault()
        If String.IsNullOrEmpty(b64) Then Return Nothing
        Try
            Dim f = Path.Combine(Path.GetTempPath(), "localmind-photo-" & Guid.NewGuid().ToString("N") & ".png")
            File.WriteAllBytes(f, Convert.FromBase64String(b64))
            Return f
        Catch
            Return Nothing
        End Try
    End Function

    ''' <summary>✂ The background of a picture removed by the background model: Markdown with the see-through PNG.</summary>
    Public Async Function CutoutAsync(picture As String, userText As String, status As Action(Of String), ct As CancellationToken) As Task(Of String)
        Try
            Dim out = Await MediaStudio.RemoveBackgroundAsync(picture, Sub(p, t) status?.Invoke("✂ " & If(p > 0 AndAlso p < 100, $"{t} ({p}%)", t)), ct, prompt:=userText)
            Return $"![{EscapeAlt(Localizer.T("Background removed"))}](https://outputs.localmind/{Uri.EscapeDataString(Path.GetFileName(out))})" & vbCrLf & vbCrLf & "_✂ BiRefNet_"
        Finally
            MediaStudio.ToolsRelease?.Invoke()
        End Try
    End Function

    ''' <summary>Makes a short video (animates the photo if one is given) and returns Markdown with a player.</summary>
    Public Async Function MakeVideoAsync(prompt As String, photoFile As String, status As Action(Of String), ct As CancellationToken,
                                         Optional cast As List(Of CastLibrary.CastMember) = Nothing,
                                         Optional size As MediaSize = Nothing,
                                         Optional voices As List(Of (Who As String, File As String)) = Nothing) As Task(Of String)
        cast = If(cast, New List(Of CastLibrary.CastMember)())
        size = If(size, New MediaSize())
        _voiceNote = ""
        ' 🗣 Voices: the characters' own voices and any voice asked for → a model that takes reference pictures and
        ' voices (MiniMax H3 Ref2VA) makes the people look and sound like them.
        Dim audios = AssignVoices(cast, voices)
        If audios.Count > 0 OrElse cast.Count > 0 Then
            Dim refModel = PickReferenceVideoRecipe()
            If refModel IsNot Nothing Then Return Await MakeReferenceVideoAsync(refModel, prompt, photoFile, cast, audios, size, status, ct)
            ' (the voices need a model that takes them; the video is still made, silent of those voices)
            If audios.Count > 0 Then _voiceNote = vbCrLf & vbCrLf & Localizer.T("_🗣 The voices were not used: they need a video model that takes reference voices (MiniMax H3 Ref2VA or a Singularity merge). Get one in ⬇ Get models → Video._")
        End If
        If cast.Count > 0 AndAlso photoFile Is Nothing Then
            ' with the cast: first the opening scene with their pictures, then it is animated
            Dim animator = PickVideoRecipe(True)
            If animator IsNot Nothing AndAlso animator.Can("animate") Then
                Dim scene = VideoMaker.CastSceneRequest(prompt, cast, If(animator.Width > 0, animator.Width, 832), If(animator.Height > 0, animator.Height, 480))
                If scene IsNot Nothing Then
                    status?.Invoke("🎭 Making the opening scene with the cast…")
                    photoFile = Await MediaStudio.GenerateAsync(scene, Sub(p, t) status?.Invoke(If(p > 0, $"{t} ({p}%)", t)), ct)
                End If
            End If
        End If
        If cast.Count > 0 Then prompt = CastLibrary.ComposePrompt(prompt, cast)
        Dim r = PickVideoRecipe(photoFile IsNot Nothing)
        If r Is Nothing Then
            Dim animOnly = MediaStudio.Recipes().Any(Function(x) x.IsVideo AndAlso MediaStudio.InstalledVariant(x) IsNot Nothing)
            Return Localizer.T(If(animOnly, "(Your video model needs a photo — attach one and ask again.)",
                                            "(No video model is downloaded yet — open ⬇ Get models → Video to get one.)"))
        End If
        Dim v = MediaStudio.UsableVariant(r)
        Dim prof = ProfileLibrary.ForChat(True)
        If prof IsNot Nothing AndAlso prof.Model <> r.Id Then prof = Nothing
        Dim fast = If(prof IsNot Nothing, prof.Fast, AppCore.Settings.MediaFast) AndAlso r.Speed IsNot Nothing
        Dim composed = ProfileLibrary.Compose(prof, prompt, r.Negative)
        Dim loras = If(prof IsNot Nothing, ProfileLibrary.LorasOf(prof), LoraLibrary.ForFamily(r.Family).Where(Function(l) l.Enabled).ToList())
        Dim animate = photoFile IsNot Nothing AndAlso r.Can("animate")
        Dim wh = size.Dims(If(r.Width > 0, r.Width, 832), If(r.Height > 0, r.Height, 480))
        Dim frames = size.FramesFor(r)
        status?.Invoke(If(animate, "Animating the photo…", "Making the video…") & $" ({wh.W}×{wh.H}, {size.SecondsText(frames, r)})" &
                       If(prof IsNot Nothing, " 🧩 " & prof.Name, ""))
        Dim req As New MediaStudio.GenerateRequest With {
            .Recipe = r, .Variant = v, .Prompt = If(String.IsNullOrWhiteSpace(composed.Prompt), "a beautiful scene, gentle camera movement", composed.Prompt), .Negative = composed.Negative,
            .Task = If(animate, "animate", "create"), .InputImage = If(animate, photoFile, Nothing),
            .Width = wh.W, .Height = wh.H, .Frames = frames,
            .Steps = If(fast, r.Speed.Steps, r.Steps), .Cfg = If(fast, r.Speed.Cfg, r.Cfg), .Fast = fast,
            .Loras = loras, .Seed = If(PinnedVideoSeed > 0, PinnedVideoSeed, -1)}
        Dim out = Await MediaStudio.GenerateAsync(req, Sub(p, t) status?.Invoke(If(p > 0, $"{t} ({p}%)", t)), ct)
        out = Await ToMp4Async(out, status, ct)
        Return $"[🎬 {EscapeAlt(prompt)}](https://outputs.localmind/{Uri.EscapeDataString(Path.GetFileName(out))})" & vbCrLf & vbCrLf & $"_{r.Name} · {v.Label}" & If(prof IsNot Nothing, " · 🧩 " & prof.Name, "") & "_" & SkippedLorasNote() & _voiceNote
    End Function

    ''' <summary>A downloaded video model that takes reference pictures and voices (the video profile's model first).</summary>
    Public Function PickReferenceVideoRecipe() As MediaRecipe
        Dim ok = MediaStudio.Recipes().Where(Function(r) r.IsVideo AndAlso r.Can("reference") AndAlso MediaStudio.UsableVariant(r) IsNot Nothing).ToList()
        If ok.Count = 0 Then Return Nothing
        Dim prof = ProfileLibrary.ForChat(True)
        Dim chosen = If(prof IsNot Nothing, ok.FirstOrDefault(Function(r) r.Id = prof.Model), Nothing)
        If chosen IsNot Nothing Then Return chosen
        Dim hw = HardwareInfo.Current()
        Return ok.OrderBy(Function(r) If(MediaStudio.Fit(r, MediaStudio.UsableVariant(r), hw) = FitLevel.Fits, 0, 1)).
                  ThenBy(Function(r) If(r.Uncensored, 1, 0)).FirstOrDefault()
    End Function

    ''' <summary>
    ''' Video from reference pictures (characters, places, an attached or earlier picture) and reference voices:
    ''' MiniMax H3 Ref2VA sees them as &lt;Picture n&gt; and &lt;Audio n&gt;.
    ''' </summary>
    Private Async Function MakeReferenceVideoAsync(r As MediaRecipe, prompt As String, photoFile As String, cast As List(Of CastLibrary.CastMember),
                                                   audios As List(Of (Who As String, File As String)), size As MediaSize,
                                                   status As Action(Of String), ct As CancellationToken) As Task(Of String)
        Dim v = MediaStudio.UsableVariant(r)
        ' the pictures, and who is in each one (the model sees them as <Picture 1>, <Picture 2>…)
        Dim maxPics = Math.Max(1, If(r.Refs > 0, r.Refs, 3))
        Dim pics As New List(Of String)()
        Dim subjects As New List(Of RefSubject)()
        If photoFile IsNot Nothing Then pics.Add(photoFile)
        For Each m In cast.OrderBy(Function(x) If(x.IsLocation, 1, 0))
            Dim f = CastLibrary.UsablePaths(m).FirstOrDefault()
            Dim s As New RefSubject With {.Name = m.Name, .Description = m.Description, .IsPlace = m.IsLocation}
            If f IsNot Nothing AndAlso pics.Count < maxPics AndAlso Not pics.Contains(f) Then
                pics.Add(f)
                s.Picture = pics.Count
            End If
            subjects.Add(s)
        Next
        Dim wavs As New List(Of String)()
        Dim voiceOf As New List(Of (Who As String, Audio As Integer))()
        ' 🗣 The model takes one voice per video: the voice of whoever speaks first (a character's voice before a voice
        ' for nobody in particular); the others are named in the answer
        Dim firstLine = Function(who As String) As Integer
                            If String.IsNullOrWhiteSpace(who) Then Return Integer.MaxValue
                            Dim m = Regex.Match(If(prompt, ""), "@?" & Regex.Escape(who) & "\b[^""\u201C\u00AB\r\n]{0,40}[""\u201C\u00AB]", RegexOptions.IgnoreCase)
                            If m.Success Then Return m.Index
                            Dim i = If(prompt, "").IndexOf(who, StringComparison.OrdinalIgnoreCase)
                            Return If(i >= 0, 100000 + i, 200000)
                        End Function
        Dim ordered = audios.OrderBy(Function(x) firstLine(x.Who)).ToList()
        Dim unusedVoices = ordered.Skip(1).Select(Function(x) If(String.IsNullOrWhiteSpace(x.Who), Path.GetFileNameWithoutExtension(x.File), x.Who)).ToList()
        For Each a In ordered.Take(1)
            status?.Invoke("Preparing the voice…")
            Dim wav = Path.Combine(Path.GetTempPath(), $"localmind-voice-{Guid.NewGuid():N}.wav")
            Await VideoTools.ToRefWavAsync(a.File, wav, ct)
            wavs.Add(wav)
            voiceOf.Add((a.Who, wavs.Count))
        Next
        Dim text = ReferencePrompt(prompt, subjects, voiceOf, photoFile IsNot Nothing)
        Dim prof = ProfileLibrary.ForChat(True)
        If prof IsNot Nothing AndAlso prof.Model <> r.Id Then prof = Nothing
        Dim composed = ProfileLibrary.Compose(prof, text, r.Negative)
        Dim fast = If(prof IsNot Nothing, prof.Fast, AppCore.Settings.MediaFast) AndAlso r.Speed IsNot Nothing
        Dim wh = size.Dims(If(r.Width > 0, r.Width, 832), If(r.Height > 0, r.Height, 480))
        Dim frames = size.FramesFor(r)
        status?.Invoke($"Making the video with {pics.Count} picture(s) and {wavs.Count} voice(s)… ({wh.W}×{wh.H}, {size.SecondsText(frames, r)})")
        Dim req As New MediaStudio.GenerateRequest With {
            .Recipe = r, .Variant = v, .Prompt = composed.Prompt, .Negative = composed.Negative, .Task = "reference",
            .InputImages = pics, .RefAudios = wavs, .Width = wh.W, .Height = wh.H, .Frames = frames,
            .Steps = If(fast, r.Speed.Steps, r.Steps), .Cfg = If(fast, r.Speed.Cfg, r.Cfg), .Fast = fast,
            .Loras = If(prof IsNot Nothing, ProfileLibrary.LorasOf(prof), New List(Of UserLora)()),
            .Seed = If(PinnedVideoSeed > 0, PinnedVideoSeed, -1)}
        Dim out As String
        Try
            out = Await MediaStudio.GenerateAsync(req, Sub(p, t) status?.Invoke(If(p > 0, $"{t} ({p}%)", t)), ct)
        Finally
            For Each w In wavs
                Try : File.Delete(w) : Catch : End Try
            Next
        End Try
        out = Await ToMp4Async(out, status, ct)
        Dim voiceNote = If(unusedVoices.Count = 0 OrElse voiceOf.Count = 0, "",
                           vbCrLf & vbCrLf & "_🗣 " & String.Format(Localizer.T("The video model takes one voice per video: {0}'s voice was used; {1} spoke with a voice the model chose."),
                                                                   If(String.IsNullOrWhiteSpace(voiceOf(0).Who), Localizer.T("the speaker"), voiceOf(0).Who), String.Join(", ", unusedVoices)) & "_")
        Return $"[🎬 {EscapeAlt(prompt)}](https://outputs.localmind/{Uri.EscapeDataString(Path.GetFileName(out))})" & vbCrLf & vbCrLf & $"_{r.Name} · {v.Label}_" & SkippedLorasNote() & voiceNote
    End Function

    ''' <summary>Someone or somewhere in a reference video: their picture is &lt;Picture n&gt; (0 = no picture).</summary>
    Public Class RefSubject
        Public Property Name As String
        Public Property Description As String
        Public Property IsPlace As Boolean
        Public Property Picture As Integer
    End Class

    ''' <summary>
    ''' The prompt in MiniMax H3's reference format, so each voice stays with its speaker:
    ''' "&lt;Subject 1&gt; is Homelander, whose appearance comes from &lt;Picture 1&gt;; speaker (S1).",
    ''' "&lt;Audio 1&gt; is the voice-timbre reference for &lt;Subject 1&gt; (S1)." and each line of dialogue as
    ''' "&lt;Subject 1&gt; (S1) says: &lt;d&gt;[English] Your time has come.&lt;/d&gt;". Names become their &lt;Subject n&gt; tags.
    ''' </summary>
    Public Function ReferencePrompt(prompt As String, subjects As List(Of RefSubject), voices As List(Of (Who As String, Audio As Integer)),
                                    hasStartPicture As Boolean) As String
        Dim p = If(prompt, "")
        Dim named = subjects.Where(Function(s) Not String.IsNullOrWhiteSpace(s.Name)).OrderByDescending(Function(s) s.Name.Length).ToList()
        ' @Name → Name
        For Each s In named
            p = Regex.Replace(p, "@" & Regex.Escape(s.Name) & "\b", s.Name, RegexOptions.IgnoreCase)
        Next
        ' subjects: the ones with a picture
        Dim tagOf As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Dim n = 0
        For Each s In subjects.Where(Function(x) x.Picture > 0)
            n += 1
            tagOf(s.Name) = $"<Subject {n}>"
        Next
        ' speakers: the voices first, then anyone else who speaks a line
        Dim speakerOf As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        For Each v In voices.Where(Function(x) Not String.IsNullOrWhiteSpace(x.Who))
            If Not speakerOf.ContainsKey(v.Who) Then speakerOf(v.Who) = $"(S{speakerOf.Count + 1})"
        Next
        Const Verbs = "says|said|responds|responded|replies|replied|answers|answered|shouts|shouted|yells|yelled|screams|whispers|asks|asked|says back|calls out|growls|laughs|λέει|είπε|απαντά|απαντάει|απάντησε|φωνάζει|φώναξε|ψιθυρίζει|ρωτά|ρωτάει|ρώτησε"
        Const Open = "[""\u201C\u00AB\u201E]"
        Const Close = "[""\u201D\u00BB\u201C]"
        For Each s In named.Where(Function(x) Not x.IsPlace)
            Dim rx As New Regex("\b" & Regex.Escape(s.Name) & "\b(?<mid>(?:\s+\w+){0,3}?\s+(?:" & Verbs & ")\b[^""\u201C\u00AB\u201E\r\n]{0,25}?|(?:\s+\w+){1,2}(?=\s*:)|\s*)[:,]?\s*" & Open & "(?<words>[^""\u201D\u00BB\u201C\r\n]{1,300})" & Close, RegexOptions.IgnoreCase)
            p = rx.Replace(p, Function(m)
                                  If Not speakerOf.ContainsKey(s.Name) Then speakerOf(s.Name) = $"(S{speakerOf.Count + 1})"
                                  Dim who = If(tagOf.ContainsKey(s.Name), tagOf(s.Name), s.Name) & " " & speakerOf(s.Name)
                                  Dim mid = m.Groups("mid").Value.Trim()
                                  Dim verb = If(mid = "", "says", mid)
                                  Return $"{who} {verb}: <d>[{LanguageOf(m.Groups("words").Value)}] {DialogueText(m.Groups("words").Value)}</d>"
                              End Function)
        Next
        ' the other mentions of a name (outside the spoken lines) become its tag
        Dim parts = Regex.Split(p, "(<d>.*?</d>)")
        For i = 0 To parts.Length - 1
            If parts(i).StartsWith("<d>") Then Continue For
            For Each s In named.Where(Function(x) tagOf.ContainsKey(x.Name))
                parts(i) = Regex.Replace(parts(i), "(?<![<\w])" & Regex.Escape(s.Name) & "\b(?!\s*\(S\d)", tagOf(s.Name), RegexOptions.IgnoreCase)
            Next
        Next
        p = String.Concat(parts)

        Dim sb As New Text.StringBuilder()
        If hasStartPicture Then sb.Append("<Picture 1> is the opening frame of the scene. ")
        For Each s In subjects.Where(Function(x) x.Picture > 0)
            Dim d = If(String.IsNullOrWhiteSpace(s.Description), "", ", " & s.Description.Trim().TrimEnd("."c))
            If s.IsPlace Then
                sb.Append($"{tagOf(s.Name)} is the place {s.Name}{d}, which comes from <Picture {s.Picture}>. ")
            Else
                sb.Append($"{tagOf(s.Name)} is {s.Name}{d}, whose face, body and clothes come from <Picture {s.Picture}>")
                sb.Append(If(speakerOf.ContainsKey(s.Name), $"; this character is speaker {speakerOf(s.Name)}. ", ". "))
            End If
        Next
        ' (people without a picture: described in words)
        For Each s In subjects.Where(Function(x) x.Picture = 0 AndAlso Not String.IsNullOrWhiteSpace(x.Description))
            sb.Append($"{s.Name} is {s.Description.Trim().TrimEnd("."c)}. ")
        Next
        For Each v In voices
            If String.IsNullOrWhiteSpace(v.Who) OrElse Not speakerOf.ContainsKey(v.Who) Then
                sb.Append($"<Audio {v.Audio}> is the voice-timbre reference for the speaking voice. ")
            Else
                sb.Append($"<Audio {v.Audio}> is the voice-timbre reference for {If(tagOf.ContainsKey(v.Who), tagOf(v.Who), v.Who)} {speakerOf(v.Who)}. ")
            End If
        Next
        sb.Append(If(voices.Count > 0, "[reference generation + audio reference] ", "[reference generation] "))
        sb.Append(p.Trim())
        If subjects.Any(Function(x) x.Picture > 0) Then sb.Append(" Keep the people and places looking exactly like their reference pictures.")
        For Each v In voices
            sb.Append($" <Audio {v.Audio}>: reference - only its voice timbre and delivery, not its words.")
        Next
        If speakerOf.Count > 1 Then sb.Append(" Each speaker keeps their own voice: every line is spoken only by the speaker named before it.")
        Return sb.ToString().Trim()
    End Function

    ''' <summary>The language of a spoken line, for its [Language] tag.</summary>
    Private Function LanguageOf(words As String) As String
        If Regex.IsMatch(words, "[Ͱ-Ͽἀ-῿]") Then Return "Greek"
        If Regex.IsMatch(words, "[Ѐ-ӿ]") Then Return "Russian"
        If Regex.IsMatch(words, "[぀-ヿ]") Then Return "Japanese"
        If Regex.IsMatch(words, "[가-힯]") Then Return "Korean"
        If Regex.IsMatch(words, "[一-鿿]") Then Return "Chinese"
        If Regex.IsMatch(words, "[؀-ۿ]") Then Return "Arabic"
        Return "English"
    End Function

    ''' <summary>A spoken line as MiniMax H3 wants it: only , . ? ! as punctuation, ending with one of them.</summary>
    Private Function DialogueText(words As String) As String
        Dim t = Regex.Replace(words.Trim(), "[;:…—–]+", ",")
        t = Regex.Replace(t, "[^\p{L}\p{N}\s,.?!';]", "").Trim()
        If t = "" Then Return "."
        If Not ".?!".Contains(t(t.Length - 1)) Then t &= "."
        Return t
    End Function

    ''' <summary>MP4 plays everywhere (iPhone too); keeps the original if ffmpeg is not available. The prompt file moves along.</summary>
    Public Async Function ToMp4Async(out As String, status As Action(Of String), ct As CancellationToken) As Task(Of String)
        If Not out.EndsWith(".webm", StringComparison.OrdinalIgnoreCase) Then Return out
        Try
            status?.Invoke("Converting to MP4…")
            Dim mp4 = Await VideoTools.ToMp4Async(out, status, ct)
            MediaStudio.MoveSettings(out, mp4)
            Return mp4
        Catch ex As OperationCanceledException
            Throw
        Catch
            Return out
        End Try
    End Function

    ''' <summary>A note added to the video's answer (e.g. voices that could not be used).</summary>
    Private _voiceNote As String = ""

    ''' <summary>
    ''' Who speaks with which voice: each character's own voice (set in 🎭 Characters), replaced by a voice asked for
    ''' them ("@Anna using @Grandpa"). A voice asked for nobody in particular goes to the only character without one.
    ''' </summary>
    Public Function AssignVoices(cast As List(Of CastLibrary.CastMember), voices As List(Of (Who As String, File As String))) As List(Of (Who As String, File As String))
        Dim byWho As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Dim people = If(cast, New List(Of CastLibrary.CastMember)()).Where(Function(x) Not x.IsLocation AndAlso Not String.IsNullOrWhiteSpace(x.Name)).ToList()
        For Each m In people.Where(Function(x) Not String.IsNullOrWhiteSpace(x.Voice))
            Dim sv = VoiceLibrary.Find(m.Voice)
            If sv IsNot Nothing Then byWho(m.Name) = sv.FullPath
        Next
        Dim loose As New List(Of String)()
        For Each x In If(voices, New List(Of (Who As String, File As String))())
            If Not String.IsNullOrWhiteSpace(x.Who) Then
                byWho(x.Who) = x.File
            ElseIf Not byWho.ContainsValue(x.File) AndAlso Not loose.Contains(x.File) Then
                loose.Add(x.File)
            End If
        Next
        Dim result = byWho.Select(Function(kv) (kv.Key, kv.Value)).ToList()
        Dim silent = people.Where(Function(p) Not byWho.ContainsKey(p.Name)).ToList()
        For Each f In loose
            If silent.Count = 1 Then
                result.Add((silent(0).Name, f)) : silent.Clear()
            ElseIf people.Count = 1 AndAlso silent.Count = 0 AndAlso result.Count = 1 Then
                result(0) = (result(0).Item1, f)      ' (one character, and the message names another voice for them)
            Else
                result.Add(("", f))
            End If
        Next
        Return result
    End Function

    ''' <summary>Voices for a video: a saved voice named in the tool call or as @name in the message, or the attached recording.</summary>
    Public Function VoicesFor(voiceArg As String, userText As String, payload As List(Of ChatMessage)) As List(Of (Who As String, File As String))
        Dim list As New List(Of (Who As String, File As String))()
        Dim names As New List(Of String)()
        If Not String.IsNullOrWhiteSpace(voiceArg) Then names.Add(voiceArg.Trim().TrimStart("@"c))
        For Each sv In VoiceLibrary.All()
            If Regex.IsMatch(If(userText, ""), "@" & Regex.Escape(sv.Name) & "\b", RegexOptions.IgnoreCase) Then names.Add(sv.Name)
        Next
        For Each n In names.Distinct(StringComparer.OrdinalIgnoreCase)
            If n.Equals("attached", StringComparison.OrdinalIgnoreCase) Then
                Dim rec = LastRecording(payload)
                If rec IsNot Nothing Then list.Add(("", rec))
                Continue For
            End If
            Dim sv = VoiceLibrary.Find(n)
            If sv Is Nothing Then Continue For
            ' "@Anna using @Grandpa", "@Anna with @Grandpa's voice", "@Anna (voice @Grandpa)": the voice is Anna's
            Dim who = ""
            For Each m In CastLibrary.Load().Where(Function(x) Not x.IsLocation AndAlso Not String.IsNullOrWhiteSpace(x.Name)).OrderByDescending(Function(x) x.Name.Length)
                If m.Name.Equals(sv.Name, StringComparison.OrdinalIgnoreCase) Then Continue For
                If Regex.IsMatch(If(userText, ""), "@" & Regex.Escape(m.Name) & "\b[^@\r\n.]{0,30}?\b(?:using|uses|with|in|voice|sounds? like|speaks? (?:with|like)|talks? (?:with|like)|με|φωνή)\b[^@\r\n.]{0,15}@" & Regex.Escape(sv.Name) & "\b", RegexOptions.IgnoreCase) Then
                    who = m.Name : Exit For
                End If
            Next
            list.Add((who, sv.FullPath))
        Next
        ' a recording attached with "use this voice / with my voice" and no saved one named
        If list.Count = 0 AndAlso AskClone.IsMatch(If(userText, "")) Then
            Dim rec = LastRecording(payload)
            If rec IsNot Nothing Then list.Add(("", rec))
        End If
        Return list
    End Function

    ''' <summary>
    ''' 🎵 Music mode, no chat model: the style and the lyrics from the message. "style: … lyrics: …" (or "στυλ:" /
    ''' "στίχοι:") when written; else the first line is the style and the lines after it the lyrics; else the words
    ''' before the first [verse] / [chorus]… tag. No lyrics = instrumental.
    ''' </summary>
    Public Function SplitSongText(text As String) As (Style As String, Lyrics As String)
        Dim t = If(text, "").Replace(vbCrLf, vbLf).Trim()
        Dim lab = Regex.Match(t, "^\s*(?:style|στυλ|στιλ|ύφος)\s*:\s*(.*?)\s*(?:\n|\s)(?:lyrics|στίχοι)\s*:\s*(.*)$", RegexOptions.IgnoreCase Or RegexOptions.Singleline)
        If lab.Success Then Return (lab.Groups(1).Value.Trim(), lab.Groups(2).Value.Trim())
        Dim nl = t.IndexOf(vbLf)
        If nl > 0 Then Return (t.Substring(0, nl).Trim(), t.Substring(nl + 1).Trim())
        Dim tag = Regex.Match(t, "\[(verse|chorus|intro|bridge|outro|pre-chorus|hook|ρεφρέν|κουπλέ)[^\]]*\]", RegexOptions.IgnoreCase)
        If tag.Success AndAlso tag.Index > 0 Then Return (t.Substring(0, tag.Index).Trim(), t.Substring(tag.Index).Trim())
        If tag.Success Then Return ("", t)
        Return (t, "")
    End Function

    ''' <summary>🗣 Voice mode, no chat model: a saved voice named first ("@Anna Good morning") and the words to say, as written.</summary>
    Public Function SplitVoiceText(text As String) As (VoiceName As String, Words As String)
        Dim t = If(text, "").Trim()
        Dim m = Regex.Match(t, "^@(\S+(?:\s\S+){0,3}?)(?=\s|$)")
        If m.Success Then
            ' (the longest name that is saved: "@Old Anna Hello" finds "Old Anna")
            Dim parts = t.Substring(1).Split(" "c)
            For n = Math.Min(4, parts.Length) To 1 Step -1
                Dim name = String.Join(" ", parts.Take(n)).TrimEnd(":"c, ","c)
                If VoiceLibrary.Find(name) IsNot Nothing Then Return (name, String.Join(" ", parts.Skip(n)).TrimStart(":"c, ","c, " "c).Trim())
            Next
        End If
        Return (Nothing, t)
    End Function

    Public Async Function MakeSongAsync(style As String, lyrics As String, status As Action(Of String), ct As CancellationToken) As Task(Of String)
        ' 🎵 the chat's music profile: its model, default style and the words always added
        Dim prof = ProfileLibrary.ForChatAudio("music")
        Dim m = If(prof IsNot Nothing, AudioStudio.Models().FirstOrDefault(Function(x) x.Id = prof.Model), Nothing)
        If m Is Nothing Then m = AudioStudio.Models().FirstOrDefault(Function(x) x.IsMusic AndAlso AudioStudio.IsInstalled(x))
        If m Is Nothing Then Return Localizer.T("(No music model is downloaded yet — open ⬇ Get models → Music to get one.)")
        If prof IsNot Nothing Then style = ProfileLibrary.Compose(prof, style, "").Prompt
        status?.Invoke("Composing…" & If(prof IsNot Nothing, " 🧩 " & prof.Name, ""))
        Dim wav = Await AudioStudio.GenerateAsync(New AudioStudio.AudioRequest With {.Model = m, .Text = style, .Lyrics = lyrics},
                                                  Sub(p, t) status?.Invoke(If(p > 0, $"{t} ({p}%)", t)), ct)
        MediaStudio.SaveInfo(wav, "music", m.Name, style, lyrics)
        Return $"[🎵 {EscapeAlt(style)}](https://outputs.localmind/{Uri.EscapeDataString(Path.GetFileName(wav))})" & ExportLink(wav)
    End Function

    '──────────────── voice cloning in the chat ────────────────
    Public ReadOnly AudioExtensions As String() = {".mp3", ".wav", ".m4a", ".ogg", ".oga", ".opus", ".flac", ".aac", ".wma", ".webm", ".mp4", ".mov", ".mkv"}

    Public Function IsAudioFile(path As String) As Boolean
        Return AudioExtensions.Contains(IO.Path.GetExtension(If(path, "")).ToLowerInvariant())
    End Function

    ''' <summary>Where sound files attached in the chat are kept (they stay with the conversation).</summary>
    Public ReadOnly Property ChatAudioFolder As String
        Get
            Dim d = Path.Combine(AppPaths.Roaming, "ChatAudio")
            Directory.CreateDirectory(d)
            Return d
        End Get
    End Property

    ''' <summary>Copies a sound file the user attached into the chat audio folder and returns the copy.</summary>
    Public Function KeepChatAudio(source As String) As String
        Dim dest = Path.Combine(ChatAudioFolder, $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N").Substring(0, 6)}-{Path.GetFileName(source)}")
        File.Copy(source, dest, True)
        Return dest
    End Function

    ''' <summary>A voice model that can copy a voice is installed.</summary>
    ''' <summary>A downloaded voice model of any kind (speaking needs no sample).</summary>
    Public Function CanSpeak() As Boolean
        Return AudioStudio.Models().Any(Function(m) Not m.IsMusic AndAlso AudioStudio.IsInstalled(m))
    End Function

    Public Function CanCloneVoice() As Boolean
        Return AudioStudio.Models().Any(Function(m) Not m.IsMusic AndAlso m.Clone AndAlso AudioStudio.IsInstalled(m))
    End Function

    ''' <summary>The newest sound file attached in the conversation (latest message first).</summary>
    Public Function LastRecording(payload As List(Of ChatMessage)) As String
        If payload Is Nothing Then Return Nothing
        For i = payload.Count - 1 To 0 Step -1
            Dim a = payload(i).AudioFiles
            If a IsNot Nothing Then
                For j = a.Count - 1 To 0 Step -1
                    If File.Exists(a(j)) Then Return a(j)
                Next
            End If
        Next
        Return Nothing
    End Function

    ''' <summary>Who should speak, asked in words: "in a woman's voice", "an old man says", "με γυναικεία φωνή"… ("" when not asked).</summary>
    Public Function SpeakerAsked(userText As String) As String
        Dim t = Regex.Replace(If(userText, ""), "\[Attached [^\]]*\]", "")
        ' (only the request part, not the words to say after the colon)
        Dim c = t.IndexOf(":"c)
        If c > 0 Then t = t.Substring(0, c)
        Dim m = Regex.Match(t, "\b(?:in|with)\s+(?:an?\s+)?((?:young|old|older|deep|soft|little)\s+)?(woman|man|girl|boy|female|male|child)(?:'s)?\s+voice\b|\b(?:an?\s+)((?:young|old|little)\s+)?(woman|man|girl|boy|child)\s+(?:says|speaks|reads|voice)\b", RegexOptions.IgnoreCase)
        If m.Success Then
            Dim age = If(m.Groups(1).Success AndAlso m.Groups(1).Value <> "", m.Groups(1).Value, m.Groups(3).Value).Trim().ToLowerInvariant()
            Dim who = If(m.Groups(2).Success AndAlso m.Groups(2).Value <> "", m.Groups(2).Value, m.Groups(4).Value).ToLowerInvariant()
            who = If(who = "female", "woman", If(who = "male", "man", who))
            If age = "deep" Then Return "deep male voice"
            If age = "soft" Then Return If(who = "man", "soft male voice", "soft female voice")
            Return (age & " " & who).Trim()
        End If
        Dim g = Regex.Match(t, "(γυναικεία|ανδρική|αντρική|παιδική)\s+φωνή|(μια|μία)\s+(γυναίκα|κοπέλα)|(ένας|ενας)\s+(άντρας|άνδρας)|(ένα|ενα)\s+(κορίτσι|αγόρι|παιδί)|(γέρος|ηλικιωμένος)|(γριά|ηλικιωμένη)", RegexOptions.IgnoreCase)
        If Not g.Success Then Return ""
        Dim v = g.Value.ToLowerInvariant()
        If v.Contains("γυναικεία") OrElse v.Contains("γυναίκα") OrElse v.Contains("κοπέλα") Then Return If(v.Contains("κοπέλα"), "young woman", "woman")
        If v.Contains("ανδρική") OrElse v.Contains("αντρική") OrElse v.Contains("άντρας") OrElse v.Contains("άνδρας") Then Return "man"
        If v.Contains("κορίτσι") Then Return "girl"
        If v.Contains("αγόρι") Then Return "boy"
        If v.Contains("παιδ") Then Return "child"
        If v.Contains("γέρος") OrElse v.Contains("ηλικιωμένος") Then Return "old man"
        If v.Contains("γριά") OrElse v.Contains("ηλικιωμένη") Then Return "old woman"
        Return ""
    End Function

    ''' <summary>What to say when the chat model did not fill in the text: the words after "say" / ":" or in quotes.</summary>
    Public Function WordsToSay(userText As String) As String
        Dim t = If(userText, "")
        t = Regex.Replace(t, "\[Attached [^\]]*\]", "").Trim()
        Dim q = Regex.Match(t, "[""" & ChrW(&H201C) & "«](.+?)[""" & ChrW(&H201D) & "»]", RegexOptions.Singleline)
        If q.Success Then Return q.Groups(1).Value.Trim()
        Dim c = t.IndexOf(":"c)
        If c >= 0 AndAlso c < t.Length - 1 Then Return t.Substring(c + 1).Trim()
        Dim s = Regex.Match(t, "\b(say|says|saying|speak|read)\b\s+(.+)$|(πες|λέει|να πει|διάβασε)\s+(.+)$", RegexOptions.IgnoreCase Or RegexOptions.Singleline)
        If s.Success Then
            Dim w = If(s.Groups(2).Success AndAlso s.Groups(2).Value <> "", s.Groups(2).Value, s.Groups(4).Value).Trim()
            ' ("say this" + the words on the next line: only the words)
            Return Regex.Replace(w, "^(this|that|it|these words|the following|αυτό|αυτά|το εξής|τα εξής|τα παρακάτω)(\s+(out|aloud|out loud))?\s*[:\r\n]+\s*", "", RegexOptions.IgnoreCase).Trim()
        End If
        Return t
    End Function

    ''' <summary>The voice model that copies voices: the voice profile's, then the read-aloud one, then any.</summary>
    Private Function CloneModel() As AudioModel
        Dim vprof = ProfileLibrary.ForChatAudio("voice")
        Return AudioStudio.Models().Where(Function(x) Not x.IsMusic AndAlso x.Clone AndAlso AudioStudio.IsInstalled(x)).
                    OrderBy(Function(x) If(vprof IsNot Nothing AndAlso x.Id = vprof.Model, 0, If(x.Id = AppCore.Settings.ReadAloudModel, 1, 2))).FirstOrDefault()
    End Function

    ''' <summary>Song lyrics written by the chat model from the request (its language and names), with [verse] / [chorus] tags.</summary>
    Private Async Function WriteLyricsAsync(userText As String, model As String, status As Action(Of String), ct As CancellationToken) As Task(Of String)
        status?.Invoke(Localizer.T("Writing the lyrics…"))
        Dim msgs As New List(Of ChatMessage) From {
            New ChatMessage With {.Role = "system", .Content = "You write song lyrics. Follow the user's request exactly: the language they ask for, and names kept the way they say. " &
                "Use [verse], [chorus] and [bridge] tags on their own lines; about 2 verses and a chorus. Reply with the lyrics only — no title, no notes."},
            New ChatMessage With {.Role = "user", .Content = Regex.Replace(If(userText, ""), "\[Attached [^\]]*\]", "").Trim()}}
        Try
            Dim r = Await AppCore.Backend.StreamChatAsync(msgs, New ChatRequestOptions With {.Model = model, .Temperature = 0.8, .EnableThinking = False}, Nothing, Nothing, ct)
            Dim t = Regex.Replace(If(r?.Content, ""), "<think>[\s\S]*?</think>", "").Trim()
            Return If(t.Length >= 20, t, "")
        Catch ex As OperationCanceledException
            Throw
        Catch
            Return ""
        End Try
    End Function

    ''' <summary>
    ''' 🎵🗣 A song performed by a copied voice. The music models can't sing in someone else's voice, so the music
    ''' model makes the backing track (instrumental, as long as the vocals) and the voice model performs the lyrics in
    ''' the copied voice, section by section; the two are mixed into one song.
    ''' </summary>
    Public Async Function MakeSongWithVoiceAsync(style As String, lyrics As String, recording As String, voiceName As String,
                                                 status As Action(Of String), ct As CancellationToken) As Task(Of String)
        Dim prof = ProfileLibrary.ForChatAudio("music")
        Dim mm = If(prof IsNot Nothing, AudioStudio.Models().FirstOrDefault(Function(x) x.Id = prof.Model), Nothing)
        If mm Is Nothing Then mm = AudioStudio.Models().FirstOrDefault(Function(x) x.IsMusic AndAlso AudioStudio.IsInstalled(x))
        If mm Is Nothing Then Return Localizer.T("(No music model is downloaded yet — open ⬇ Get models → Music to get one.)")
        Dim vm = CloneModel()
        Dim prepared = Await PrepareVoiceAsync(vm, recording, voiceName, Nothing, lyrics, status, ct)
        If prepared.Problem IsNot Nothing Then Return prepared.Problem
        If prof IsNot Nothing Then style = ProfileLibrary.Compose(prof, style, "").Prompt

        ' 1. the vocals: each section performed in the copied voice, with a short breath between them
        Dim sections = SongSections(lyrics)
        Dim parts As New List(Of String)()
        For i = 0 To sections.Count - 1
            Dim k = i
            parts.Add(Await VideoMaker.SpeakAsync(sections(i), prepared.Name,
                Sub(p, t) status?.Invoke($"🗣 {Localizer.T("Vocals")} {k + 1}/{sections.Count} — {t}" & If(p > 0, $" ({p}%)", "")), ct))
        Next
        Dim vocals = Path.Combine(Path.GetTempPath(), $"localmind-vocals-{Guid.NewGuid():N}.wav")
        ' (joined by ffmpeg: the voice models write different sample rates)
        Dim ins As New Text.StringBuilder(), fl As New Text.StringBuilder()
        For i = 0 To parts.Count - 1
            ins.Append($"-i ""{parts(i)}"" ")
            fl.Append($"[{i}:a]aresample=44100,aformat=channel_layouts=mono,apad=pad_dur=1.2[a{i}];")
        Next
        For i = 0 To parts.Count - 1
            fl.Append($"[a{i}]")
        Next
        fl.Append($"concat=n={parts.Count}:v=0:a=1[out]")
        Await VideoTools.FfmpegAsync($"-hide_banner -loglevel error -y {ins}-filter_complex ""{fl}"" -map ""[out]"" -c:a pcm_s16le ""{vocals}""", ct)
        Dim vInfo = Await VideoTools.InfoAsync(vocals, ct)

        ' 2. the backing track, a little longer than the vocals (an intro and an outro)
        Const Intro = 6.0
        Dim secs = CInt(Math.Ceiling(vInfo.Seconds + Intro + 6))
        status?.Invoke(Localizer.T("Composing…"))
        Dim music = Await AudioStudio.GenerateAsync(New AudioStudio.AudioRequest With {.Model = mm, .Text = style & ", instrumental, no vocals", .Lyrics = Nothing, .Seconds = secs},
                                                    Sub(p, t) status?.Invoke($"🎵 {t}" & If(p > 0, $" ({p}%)", "")), ct)

        ' 3. mixed: vocals in after the intro, a touch of room, the music under them
        status?.Invoke(Localizer.T("Mixing the song…"))
        Dim out = Path.Combine(MediaStudio.OutputFolder, $"{DateTime.Now:yyyyMMdd-HHmmss}-song-voice.wav")
        Dim ms = CInt(Intro * 1000)
        Await VideoTools.FfmpegAsync("-hide_banner -loglevel error -y " &
            $"-i ""{music}"" -i ""{vocals}"" -filter_complex " &
            $"""[1:a]aresample=44100,aformat=channel_layouts=stereo,adelay={ms}|{ms},aecho=0.8:0.6:60:0.18,volume=1.5[v];" &
            "[0:a]aresample=44100,aformat=channel_layouts=stereo,volume=0.6[m];" &
            "[m][v]amix=inputs=2:duration=longest:dropout_transition=0:normalize=0,alimiter=limit=0.95[out]"" " &
            $"-map ""[out]"" -c:a pcm_s16le ""{out}""", ct)
        For Each f In parts.Concat({vocals, music})
            Try : File.Delete(f) : Catch : End Try
        Next
        If Not File.Exists(out) Then Throw New Exception(Localizer.T("Could not mix the song."))
        MediaStudio.SaveInfo(out, "music", mm.Name & " + " & If(vm?.Name, "") & " · " & prepared.Name, style, lyrics)
        Return $"[🎵 {EscapeAlt(style)}](https://outputs.localmind/{Uri.EscapeDataString(Path.GetFileName(out))})" & ExportLink(out) & vbCrLf & vbCrLf &
               $"_{Localizer.T("Voice")}: {prepared.Name} · {If(vm?.Name, "")} — " &
               Localizer.T("the music models can't sing in a copied voice, so the copied voice performs the lyrics over music made for them") & "_"
    End Function

    ''' <summary>(The ⬇ MP3 / MP4 / WAV and 💾 Save as… buttons are drawn under every player now.)</summary>
    Public Function ExportLink(file As String) As String
        Return ""
    End Function

    ''' <summary>The lyrics split at their [verse] / [chorus] tags, without the tags (or in pieces of a few lines).</summary>
    Public Function SongSections(lyrics As String) As List(Of String)
        Dim list As New List(Of String)()
        Dim cur As New Text.StringBuilder()
        Dim lines = 0
        For Each raw In If(lyrics, "").Replace(vbCr, "").Split(ChrW(10))
            Dim l = raw.Trim()
            Dim isTag = Regex.IsMatch(l, "^\[[^\]]{1,30}\]$") OrElse Regex.IsMatch(l, "^\(?(verse|chorus|bridge|intro|outro|hook|pre-chorus)\b[^a-z]*\)?:?$", RegexOptions.IgnoreCase)
            If isTag OrElse (l = "" AndAlso lines > 0) OrElse lines >= 6 Then
                If cur.Length > 0 Then list.Add(cur.ToString().Trim())
                cur.Clear()
                lines = 0
                If isTag OrElse l = "" Then Continue For
            End If
            If l = "" Then Continue For
            cur.AppendLine(l)
            lines += 1
        Next
        If cur.Length > 0 Then list.Add(cur.ToString().Trim())
        Return list.Where(Function(x) x.Length > 0).ToList()
    End Function

    ''' <summary>
    ''' The voice to speak with: a saved one, or the attached recording cut to a clean 15-second sample, its words
    ''' written down when the model works better with them, and kept in the voice library ("saveAs", or
    ''' "Last chat voice"). Problem is the text to show when there is no voice.
    ''' </summary>
    Private Async Function PrepareVoiceAsync(m As AudioModel, recording As String, voiceName As String, saveAs As String, words As String,
                                             status As Action(Of String), ct As CancellationToken) As Task(Of (Name As String, Problem As String))
        If m Is Nothing Then Return (Nothing, Localizer.T("(No voice model that can copy a voice is downloaded yet — get Qwen3-TTS, Chatterbox or VoxCPM2 in ⬇ Get models → Voice.)"))
        Dim name As String
        If String.IsNullOrEmpty(recording) Then
            Dim saved = If(String.IsNullOrWhiteSpace(voiceName), Nothing, VoiceLibrary.Find(voiceName))
            If saved Is Nothing Then saved = If(String.IsNullOrWhiteSpace(saveAs), Nothing, VoiceLibrary.Find(saveAs))
            If saved Is Nothing Then
                Dim names = VoiceLibrary.All().Select(Function(v) v.Name).ToList()
                Return (Nothing, Localizer.T("(Attach a recording of the voice (MP3, WAV, M4A…) to your message and ask again.)") &
                       If(names.Count > 0, "  " & Localizer.T("Saved voices") & ": " & String.Join(", ", names), ""))
            End If
            name = saved.Name
        Else
            ' a clean sample: 15 seconds, mono, from just after the start
            status?.Invoke(Localizer.T("Preparing the voice sample…"))
            Dim info = Await VideoTools.InfoAsync(recording, ct)
            Dim start = If(info.Seconds > 20, 1.0, 0.0)
            Dim len = Math.Min(15.0, Math.Max(1.0, info.Seconds - start))
            Dim inv = Globalization.CultureInfo.InvariantCulture
            Dim sample = Path.Combine(Path.GetTempPath(), $"localmind-voice-{Guid.NewGuid():N}.wav")
            Await VideoTools.FfmpegAsync($"-hide_banner -loglevel error -y -ss {start.ToString("0.###", inv)} -t {len.ToString("0.###", inv)} -i ""{recording}"" -vn -ac 1 -ar 24000 -c:a pcm_s16le ""{sample}""", ct)
            If Not File.Exists(sample) Then Throw New Exception(Localizer.T("Could not read the sound in the attached file."))
            Dim spoken = ""
            If m.Transcript Then
                Try
                    Dim w16 = Path.Combine(Path.GetTempPath(), $"localmind-voice16-{Guid.NewGuid():N}.wav")
                    Await VideoTools.CutAudioAsync(sample, 0, len, w16, ct)
                    status?.Invoke(Localizer.T("Writing down the words of the recording…"))
                    spoken = Await Voice.TranscribeAsync(w16, Sub(t) status?.Invoke(Localizer.T(t)), ct)
                    Try : File.Delete(w16) : Catch : End Try
                Catch ex As OperationCanceledException
                    Throw
                Catch
                    spoken = ""          ' (cloning still works without the words, a little less close)
                End Try
            End If
            name = If(String.IsNullOrWhiteSpace(saveAs), Localizer.T("Last chat voice"), saveAs.Trim())
            VoiceLibrary.Add(name, sample, If(spoken, "").Trim(), If(Voice.IsGreek(words), "el", "en"))
            Try : File.Delete(sample) : Catch : End Try
        End If

        Return (name, Nothing)
    End Function

    ''' <summary>
    ''' Speaks the words in the voice of the attached recording (or of a saved voice). The recording is cut to a clean
    ''' 15-second sample, its words are written down when the model works better with them, and it is kept in
    ''' the voice library ("saveAs", or "Last chat voice"), so later messages can use it by name.
    ''' </summary>
    ''' <summary>
    ''' 🗣 The words in a new AI voice — no recording needed (Fish Audio S2 Pro and the other voice models make one up). The
    ''' voice is kept as "Last new voice" (or the name asked for) so later messages can use it again.
    ''' </summary>
    Private Async Function SpeakNewVoiceAsync(words As String, saveAs As String, status As Action(Of String), ct As CancellationToken) As Task(Of String)
        Dim vprof = ProfileLibrary.ForChatAudio("voice")
        Dim m = AudioStudio.Models().Where(Function(x) Not x.IsMusic AndAlso AudioStudio.IsInstalled(x)).
                    OrderBy(Function(x) If(vprof IsNot Nothing AndAlso x.Id = vprof.Model, 0, If(x.Id = AppCore.Settings.ReadAloudModel, 1, If(x.Id = "s2-pro", 2, 3)))).FirstOrDefault()
        If m Is Nothing Then Return Localizer.T("(No voice model is downloaded yet — get Fish Audio S2 Pro, Qwen3-TTS or another one in ⬇ Get models → Voice.)")
        ' ([cues] that change the tone in the middle: VoxCPM2 keeps one voice and gives each part its tone)
        Dim styled = VideoMaker.WantsStyledSpeech(words)
        Dim made = If(styled, Await VideoMaker.SpeakStyledAsync(words, Nothing, Sub(p, t) status?.Invoke(If(p > 0, $"{t} ({p}%)", t)), ct),
                      Await VideoMaker.SpeakNewAsync(words, m, Sub(p, t) status?.Invoke(If(p > 0, $"{t} ({p}%)", t)), ct))
        If styled Then m = VideoMaker.StyleModel()
        Dim name = If(String.IsNullOrWhiteSpace(saveAs), Localizer.T("Last new voice"), saveAs.Trim())
        Try
            If m.Clone AndAlso made.Sample IsNot Nothing Then VoiceLibrary.Add(name, made.Sample, made.SampleText, made.Language)
        Catch
            ' (the clip is made; only keeping its voice failed)
        Finally
            Try : If made.Sample IsNot Nothing Then File.Delete(made.Sample)
            Catch : End Try
        End Try
        MediaStudio.SaveInfo(made.Wav, "voice", m.Name & " · " & Localizer.T("new voice"), words, Nothing)
        Dim note = $"_{Localizer.T("Voice")}: {Localizer.T("a new voice")} · {m.Name}_"
        If m.Clone Then
            note &= "  " & If(String.IsNullOrWhiteSpace(saveAs),
                              String.Format(Localizer.T("(kept as ""{0}"" — say ""with the voice {0}: …"" to use it again, or ask for a new one and add ""save the voice as Anna"" to name it)"), name),
                              String.Format(Localizer.T("(saved — say ""with {0}'s voice"" next time)"), name))
        End If
        If Not styled AndAlso Voice.HasMidCues(Voice.CleanForSpeech(words)) AndAlso VideoMaker.StyleModel() Is Nothing Then
            note &= vbCrLf & vbCrLf & "_" & Localizer.T("(The [cues] in the middle barely change the tone with this model. Get VoxCPM2 in ⬇ Get models → Voice, and each [cue] will change the tone while the voice stays the same.)") & "_"
        End If
        Return $"[🗣 {EscapeAlt(words)}](https://outputs.localmind/{Uri.EscapeDataString(Path.GetFileName(made.Wav))})" & ExportLink(made.Wav) & vbCrLf & vbCrLf & note
    End Function

    Public Async Function CloneVoiceAsync(words As String, recording As String, voiceName As String, saveAs As String,
                                          status As Action(Of String), ct As CancellationToken) As Task(Of String)
        ' 🗣 the chat's voice profile: its model, and its saved voice when no recording is attached
        Dim vprof = ProfileLibrary.ForChatAudio("voice")
        Dim m = CloneModel()
        If vprof IsNot Nothing Then
            If String.IsNullOrEmpty(recording) AndAlso String.IsNullOrWhiteSpace(voiceName) AndAlso String.IsNullOrWhiteSpace(saveAs) Then voiceName = vprof.Voice
            If String.IsNullOrWhiteSpace(words) Then words = vprof.DefaultPrompt
        End If
        If String.IsNullOrWhiteSpace(words) Then Return Localizer.T("(Tell me what the voice should say, e.g. clone this voice and say: Good morning!)")
        ' 🗣 no recording and no voice named: a new AI voice, the same from the first word to the last
        ' (a voice named that is not saved — "in a male voice" read as a name — is a new voice too, and the answer says so)
        Dim unknown = Not String.IsNullOrWhiteSpace(voiceName) AndAlso VoiceLibrary.Find(voiceName) Is Nothing
        If String.IsNullOrEmpty(recording) AndAlso (String.IsNullOrWhiteSpace(voiceName) OrElse unknown) AndAlso
           (String.IsNullOrWhiteSpace(saveAs) OrElse VoiceLibrary.Find(saveAs) Is Nothing) Then
            Dim spoken = Await SpeakNewVoiceAsync(words, saveAs, status, ct)
            If unknown Then spoken &= vbCrLf & vbCrLf & "_" & String.Format(Localizer.T("(There is no saved voice called ""{0}"", so a new voice was made. To copy a voice, attach a recording of it.)"), voiceName.Trim()) & "_"
            Return spoken
        End If
        If m Is Nothing Then Return Localizer.T("(No voice model that can copy a voice is downloaded yet — get Qwen3-TTS, Chatterbox or VoxCPM2 in ⬇ Get models → Voice.)")

        Dim prepared = Await PrepareVoiceAsync(m, recording, voiceName, saveAs, words, status, ct)
        If prepared.Problem IsNot Nothing Then Return prepared.Problem
        Dim name = prepared.Name

        Dim wav = Await VideoMaker.SpeakAsync(words, name, Sub(p, t) status?.Invoke(If(p > 0, $"{t} ({p}%)", t)), ct)
        MediaStudio.SaveInfo(wav, "voice", m.Name & " · " & name, words, Nothing)
        Dim note = $"_{Localizer.T("Voice")}: {name} · {m.Name}_"
        If Not String.IsNullOrWhiteSpace(saveAs) Then note &= "  " & String.Format(Localizer.T("(saved — say ""with {0}'s voice"" next time)"), name)
        Return $"[🗣 {EscapeAlt(words)}](https://outputs.localmind/{Uri.EscapeDataString(Path.GetFileName(wav))})" & ExportLink(wav) & vbCrLf & vbCrLf & note
    End Function
End Module
