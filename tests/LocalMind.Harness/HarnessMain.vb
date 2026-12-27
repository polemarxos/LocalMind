Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Net.Http
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports Newtonsoft.Json.Linq

Module HarnessMain
    Private _fails As Integer
    Private Sub Check(cond As Boolean, name As String, Optional detail As String = "")
        Console.WriteLine(If(cond, "  PASS ", "  FAIL ") & name & If(detail <> "", "  → " & detail, ""))
        If Not cond Then _fails += 1
    End Sub

    Function Hw(vramGB As Double, ramGB As Double) As HardwareInfo
        Dim h As New HardwareInfo() With {.RamBytes = CLng(ramGB * 1024 ^ 3)}
        If vramGB > 0 Then h.Gpus.Add(New GpuDevice With {.Name = "Test GPU", .Vendor = GpuVendor.Nvidia, .VramBytes = CLng(vramGB * 1024 ^ 3)})
        Return h
    End Function

    Sub Main(args As String())
        RunAsync(args).GetAwaiter().GetResult()
        Console.WriteLine()
        Console.WriteLine(If(_fails = 0, "ALL TESTS PASSED", $"{_fails} FAILURE(S)"))
        Environment.Exit(If(_fails = 0, 0, 1))
    End Sub

    Async Function RunAsync(args As String()) As Task
        Dim only = If(args.Length > 0, args(0), "all")

        If only = "chathtml" Then
            ' 🖼 the chat view with one question and answer, as a page (to look at a change without Windows):
            ' chathtml <answer.md> <out.html> [user text]
            Dim answerHtml = MarkdownRenderer.ToHtml(File.ReadAllText(args(1)))
            Dim userText = If(args.Length > 3, args(3), "")
            Dim page = MarkdownRenderer.ShellHtml().Replace("</body>",
                "<script>window.addEventListener('load', function () {" &
                $"appendUser({Newtonsoft.Json.JsonConvert.SerializeObject(userText)}, null, '');" &
                "appendAssistantStart('m1');" &
                $"finalizeAssistant('m1', {Newtonsoft.Json.JsonConvert.SerializeObject(answerHtml)}, '', '');" &
                "});</script></body>")
            File.WriteAllText(args(2), page)
            Console.WriteLine("written " & args(2))
            Return
        End If

        If only = "plan" Then
            ' 🧭 the planning question against a real model (LOCALMIND_TEST_SERVER)
            Console.WriteLine("== Steps planned by a real model")
            Dim url = Environment.GetEnvironmentVariable("LOCALMIND_TEST_SERVER")
            Dim client As New OpenAiCompatService(url) With {.SendLlamaExtras = True}
            Dim offeredP = New List(Of String) From {"generate_image", "generate_video", "extend_video", "make_song", "clone_voice"}
            Dim toolsArr As New JArray(offeredP.Select(Function(n) New JObject From {{"function", New JObject From {{"name", n}}}}))
            Dim pf = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "prompts.json"))
            Dim names = New Dictionary(Of String, String) From {{"picture", "generate_image"}, {"video", "generate_video"}, {"longer-video", "extend_video"}, {"song", "make_song"}, {"voice", "clone_voice"}}
            For Each c In CType(JObject.Parse(File.ReadAllText(pf))("cases"), JArray)
                Dim prompt = c.Value(Of String)("prompt")
                Dim want = c("steps").Select(Function(x) names(x.ToString())).ToList()
                Dim wordPlan = ChatAgent.RequestedTools(prompt, toolsArr)
                If Not StepPlanner.MaybeAsks(prompt, wordPlan) Then
                    Check(want.Count = 0, $"(not asked) '{Left(prompt, 50)}'", "no planning")
                    Continue For
                End If
                Dim r = Await client.StreamChatAsync(New List(Of ChatMessage) From {
                                                         New ChatMessage With {.Role = "system", .Content = StepPlanner.SystemPrompt(offeredP)},
                                                         New ChatMessage With {.Role = "user", .Content = StepPlanner.UserPrompt(prompt)}},
                                                     New ChatRequestOptions With {.Model = "m", .Temperature = 0.2, .MaxTokens = 400, .EnableThinking = False}, Sub(x) Return, Sub(x) Return, CancellationToken.None)
                Dim rec = StepPlanner.Reconcile(r.Content, prompt, offeredP, wordPlan)
                Dim aiOnly = StepPlanner.ParseReply(r.Content, offeredP)
                Dim final = rec.Plan.Where(Function(x) Not rec.Unsure.Contains(x)).ToList()
                Check(String.Join(",", final) = String.Join(",", want), $"'{Left(prompt, 60)}'",
                      $"model: {If(aiOnly Is Nothing, "(unreadable)", String.Join("→", aiOnly))} · final: {String.Join("→", final)}{If(rec.Unsure.Count > 0, " · unsure: " & String.Join(",", rec.Unsure), "")}")
            Next
        End If

        If only = "digest" Then
            ' 📄 end to end with a real llama-server (LOCALMIND_TEST_SERVER, e.g. http://127.0.0.1:18090): a Greek book read in parts
            Console.WriteLine("== Reading a long Greek document with a real model")
            Dim url = Environment.GetEnvironmentVariable("LOCALMIND_TEST_SERVER")
            Dim client As New OpenAiCompatService(url) With {.SendLlamaExtras = True}
            Dim props = JObject.Parse(Await OpenAiCompatService.Http.GetStringAsync(url & "/props"))
            Dim ctxTok = props("default_generation_settings")("n_ctx").ToObject(Of Integer)()
            Dim count = Async Function(t As String) As Task(Of Integer)
                            Dim body As New StringContent(New JObject From {{"content", t}}.ToString(), Encoding.UTF8, "application/json")
                            Using r = Await OpenAiCompatService.Http.PostAsync(url & "/tokenize", body)
                                Return CType(JObject.Parse(Await r.Content.ReadAsStringAsync())("tokens"), JArray).Count
                            End Using
                        End Function
            Dim greek As New StringBuilder()
            Dim places = {"Μακράγκε", "Καλθ", "Αρμαγεδδών", "Τέρρα", "Ισταβάαν", "Κάντια"}
            For ch = 1 To 40
                greek.AppendLine($"Κεφάλαιο {ch}. Στον κόσμο {places(ch Mod places.Length)}, ο λοχαγός Ουριήλ και οι Διαστημικοί Πεζοναύτες της {ch}ης εταιρείας πολέμησαν τους Ορκ. " &
                                 String.Join(" ", Enumerable.Repeat("Η μάχη κράτησε όλη τη νύχτα και πολλοί πολεμιστές χάθηκαν, αλλά η γραμμή κράτησε.", 8)) &
                                 If(ch = 37, " Στο τέλος ο Ουριήλ βρήκε το χαμένο λάβαρο του Τάγματος στη Μακράγκε.", ""))
                greek.AppendLine()
            Next
            Dim payload As New List(Of ChatMessage) From {
                New ChatMessage With {.Role = "user", .Content = "Τι βρήκε ο Ουριήλ στο τέλος του βιβλίου;" & vbCrLf & vbCrLf & "[Attached document: βιβλίο.pdf]" & vbCrLf & greek.ToString() & vbCrLf & "[End of document]"}}
            Dim bookTokens = Await count(greek.ToString())
            Console.WriteLine($"  book: {greek.Length} letters = {bookTokens} tokens (model context {ctxTok})")
            Dim parts = 0, fails = 0
            Dim askModel = Async Function(sysT As String, userT As String) As Task(Of String)
                               parts += 1
                               Dim tok = Await count(sysT & userT)
                               Try
                                   Dim r = Await client.StreamChatAsync(New List(Of ChatMessage) From {New ChatMessage With {.Role = "system", .Content = sysT}, New ChatMessage With {.Role = "user", .Content = userT}},
                                                                        New ChatRequestOptions With {.Model = "m", .Temperature = 0.3, .MaxTokens = 300, .EnableThinking = False}, Sub(x) Return, Sub(x) Return, CancellationToken.None)
                                   Console.WriteLine($"    question {parts}: {tok} tokens in → ok" & If(r.Content.Contains("λάβαρο"), "  (notes mention the banner)", ""))
                                   Return r.Content
                               Catch ex As Exception
                                   fails += 1
                                   Console.WriteLine($"    question {parts}: {tok} tokens in → FAILED {ex.Message.Split(ChrW(10))(0)}")
                                   Throw
                               End Try
                           End Function
            Dim fitted = Await DocumentDigest.FitAsync(payload, ctxTok, askModel, Sub(t) Return, CancellationToken.None, count)
            Dim finalTok = Await count(payload(0).Content)
            Console.WriteLine("  --- notes the answer is written from ---")
            Console.WriteLine(payload(0).Content.Substring(0, Math.Min(2500, payload(0).Content.Length)))
            Console.WriteLine("  ---")
            Check(fitted AndAlso parts > 3 AndAlso finalTok < ctxTok, "the Greek book was read in parts and now fits", $"{parts} questions ({fails} too big, split), final {finalTok}/{ctxTok} tokens")
            Dim answer = Await client.StreamChatAsync(payload, New ChatRequestOptions With {.Model = "m", .Temperature = 0.3, .MaxTokens = 200, .EnableThinking = False}, Sub(x) Return, Sub(x) Return, CancellationToken.None)
            Check(Not String.IsNullOrWhiteSpace(answer.Content), "the model answers from the notes", answer.Content.Replace(vbLf, " ").Substring(0, Math.Min(160, answer.Content.Length)))
        End If

        If only = "all" OrElse only = "unit" OrElse only = "prompts" OrElse only = "export" Then
            Console.WriteLine("== Saving an answer as a document (Excel, Calc, CSV, text, Word / Writer)")
            Dim answer = "# Sales summary" & vbLf & vbLf & "The report covers **three** regions." & vbLf & vbLf &
                         "| Region | Q1 | Q2 | Note |" & vbLf & "|---|---|---|---|" & vbLf &
                         "| North | 120 | 135.5 | best, ""strong"" |" & vbLf & "| South | 80 | 95 | Ελλάδα |" & vbLf & vbLf &
                         "- point one" & vbLf & "- point two" & vbLf & vbLf & "[🎵 a song](https://outputs.localmind/s.wav)" & vbLf & vbLf &
                         "[💾 Export…](https://action.localmind/export?f=s.wav)"
            Dim tabs = DocExport.Tables(answer)
            Check(tabs.Count = 1 AndAlso tabs(0).Count = 3 AndAlso tabs(0)(0)(0) = "Region" AndAlso tabs(0)(1)(2) = "135.5" AndAlso tabs(0)(2)(3) = "Ελλάδα",
                  "the table is read (header + 2 rows, plain text)", String.Join(" | ", tabs.SelectMany(Function(t) t).Select(Function(r) String.Join(",", r))))
            Dim outDir = Path.Combine(Path.GetTempPath(), "lm-export")
            Directory.CreateDirectory(outDir)
            DocExport.WriteXlsx(answer, Path.Combine(outDir, "a.xlsx"))
            DocExport.WriteOds(answer, Path.Combine(outDir, "a.ods"))
            DocExport.WriteCsv(answer, Path.Combine(outDir, "a.csv"))
            DocExport.WriteXlsx("Just words, no table." & vbLf & vbLf & "Second line.", Path.Combine(outDir, "notable.xlsx"))
            Check(File.Exists(Path.Combine(outDir, "a.xlsx")) AndAlso File.Exists(Path.Combine(outDir, "a.ods")), "Excel and Calc files written")
            Dim csv = File.ReadAllText(Path.Combine(outDir, "a.csv"))
            Check(csv.Contains("North,120,135.5,""best, """"strong""""""") AndAlso csv.Contains("Ελλάδα"), "CSV quotes commas and quotes", csv.Split({vbCrLf, vbLf}, StringSplitOptions.None)(1))
            Dim txt = DocExport.PlainText(answer)
            Check(txt.Contains("three regions") AndAlso Not txt.Contains("**") AndAlso txt.Contains("a song") AndAlso Not txt.Contains("action.localmind"), "plain text: no Markdown marks, no buttons")
            Dim pandoc = If(OperatingSystem.IsWindows(), Nothing, If(File.Exists("/usr/bin/pandoc"), "/usr/bin/pandoc", Nothing))
            If pandoc IsNot Nothing Then
                For Each fmt In {"docx", "odt", "rtf"}
                    Dim target = Path.Combine(outDir, "a." & fmt)
                    Try
                        DocExport.PandocAsync(answer, "Summarize the sales report", target, fmt, Nothing, CancellationToken.None, pandoc).GetAwaiter().GetResult()
                        Check(File.Exists(target) AndAlso New FileInfo(target).Length > 1000, $"{fmt} made by pandoc", New FileInfo(target).Length & " bytes")
                    Catch ex As Exception
                        Check(False, $"{fmt} made by pandoc", ex.Message)
                    End Try
                Next
            Else
                Console.WriteLine("  SKIP Word / Writer / RTF: no pandoc here")
            End If
            Dim html = DocExport.StandaloneHtml(answer, "Summarize the sales report")
            Check(html.Contains("<table") AndAlso html.Contains("Summarize the sales report") AndAlso Not html.Contains("<audio") AndAlso Not html.Contains("media-bar"),
                  "PDF / web page: the table and title, no player or buttons")
            File.WriteAllText(Path.Combine(outDir, "a.html"), html)
            ' (a look at the chat with the buttons under a song, a picture and a video)
            Dim sample = MarkdownRenderer.ToHtml("Here is your song and picture." & vbLf & vbLf & "[🎵 Warhammer anthem](https://outputs.localmind/song.wav)" & vbLf & vbLf &
                                                 "![two space marines](https://outputs.localmind/pic.png)" & vbLf & vbLf & "[🎬 battle clip](https://outputs.localmind/clip.mp4)")
            File.WriteAllText(Path.Combine(outDir, "chat.html"), MarkdownRenderer.ShellHtml().Replace("</body>",
                "<script>loadAll([{role:'user',text:'make a song and a picture',imgs:[]},{role:'assistant',html:" & Newtonsoft.Json.JsonConvert.SerializeObject(sample) & ",meta:'12.3 s'}]);toast('✔ Saved to Downloads: song.mp3');</script></body>"))
        End If

        If only = "all" OrElse only = "unit" OrElse only = "prompts" Then
            Console.WriteLine("== Engine versions: keep the one that works, go back when a new one fails")
            Dim eroot = Path.Combine(Path.GetTempPath(), "lm-eh-" & Guid.NewGuid().ToString("N").Substring(0, 6))
            Dim target = Path.Combine(eroot, "cuda13")
            Dim mk = Function(tag As String) As String
                         Dim st = Path.Combine(eroot, "staging-" & tag)
                         Directory.CreateDirectory(st)
                         File.WriteAllText(Path.Combine(st, "version.txt"), tag)
                         Return st
                     End Function
            EngineHistory.Replace(target, mk("b1"))
            Check(EngineHistory.Version(target) = "b1" AndAlso Not EngineHistory.CanRollBack(target), "first install: nothing to go back to")
            EngineHistory.MarkWorks(target)
            EngineHistory.Replace(target, mk("b2"))
            Check(EngineHistory.Version(target) = "b2" AndAlso EngineHistory.Version(EngineHistory.PrevDir(target)) = "b1", "update keeps the working b1 as the previous one")
            Check(EngineHistory.CanRollBack(target), "b2 never worked: b1 can come back")
            Check(EngineHistory.RollBack(target, "test/cuda13", "test") AndAlso EngineHistory.Version(target) = "b1" AndAlso EngineHistory.IsBad("test/cuda13", "b2"),
                  "rollback: b1 is back, b2 is skipped from now on")
            EngineHistory.UndoRollBack(target, "test/cuda13")
            Check(EngineHistory.Version(target) = "b2" AndAlso Not EngineHistory.IsBad("test/cuda13", "b2") AndAlso EngineHistory.Works(EngineHistory.PrevDir(target)),
                  "b1 failed too: b2 goes back in and isn't counted as failed")
            Check(EngineHistory.RollBack(target, "test/cuda13", "test"), "rollback again")
            EngineHistory.MarkWorks(target)
            Check(EngineHistory.Version(target) = "b1" AndAlso Not Directory.Exists(target & ".bad") AndAlso EngineHistory.IsBad("test/cuda13", "b2"),
                  "b1 works: the rollback is kept, b2 is removed")
            EngineHistory.Replace(target, mk("b3"))
            EngineHistory.Replace(target, mk("b4"))
            Check(EngineHistory.Version(target) = "b4" AndAlso EngineHistory.Version(EngineHistory.PrevDir(target)) = "b1",
                  "b3 never worked: the previous one stays b1")
            Check(HardwareInfo.CudaForDriver(581.57) = 13.0 AndAlso HardwareInfo.CudaForDriver(572.16) = 12.8 AndAlso HardwareInfo.CudaForDriver(552.22) = 12.4 AndAlso
                  HardwareInfo.CudaForDriver(0) = 0, "driver version → CUDA version (581 → 13.0, 572 → 12.8, 552 → 12.4)")
            AppCore.Settings.BadEngineVersions.Remove("test/cuda13=b2")
            Try : Directory.Delete(eroot, True) : Catch : End Try
        End If

        If only = "all" OrElse only = "unit" Then
            ' 🗣 who speaks with which voice in a video
            Console.WriteLine("== Voices of the characters in videos")
            Dim anna As New CastLibrary.CastMember With {.Name = "Anna"}
            Dim bob As New CastLibrary.CastMember With {.Name = "Bob"}
            Dim park As New CastLibrary.CastMember With {.Name = "Park", .Kind = "location"}
            Dim show = Function(l As List(Of (Who As String, File As String))) String.Join(",", l.Select(Function(x) x.Who & "=" & x.File).OrderBy(Function(x) x))
            Dim r1 = ChatAgent.AssignVoices(New List(Of CastLibrary.CastMember) From {anna, park}, New List(Of (Who As String, File As String)) From {("", "g.wav")})
            Check(show(r1) = "Anna=g.wav", "one character: the voice asked for is theirs", show(r1))
            Dim r2 = ChatAgent.AssignVoices(New List(Of CastLibrary.CastMember) From {anna, bob}, New List(Of (Who As String, File As String)) From {("Bob", "b.wav"), ("", "x.wav")})
            Check(show(r2) = "Anna=x.wav,Bob=b.wav", "a named voice to Bob, the other one to Anna", show(r2))
            Dim r3 = ChatAgent.AssignVoices(New List(Of CastLibrary.CastMember) From {anna, bob}, New List(Of (Who As String, File As String)) From {("", "x.wav"), ("", "y.wav")})
            Check(show(r3) = "=x.wav,=y.wav", "two voices for two people, nobody named: not guessed", show(r3))
            Dim r4 = ChatAgent.AssignVoices(New List(Of CastLibrary.CastMember)(), New List(Of (Who As String, File As String)) From {("", "x.wav"), ("", "x.wav")})
            Check(show(r4) = "=x.wav", "the same voice once", show(r4))
            ' ⏳ GitHub's hourly limit is recognised, also inside another exception
            Check(GitHubApi.IsRateLimit(New Exception("x", New GitHubApi.RateLimitedException(DateTime.Now))) AndAlso Not GitHubApi.IsRateLimit(New Exception("403")),
                  "GitHub's hourly limit is told apart from a real failure")
            Check(GitHubApi.ConnectionProblem(New Net.Http.HttpRequestException("x", New Net.Sockets.SocketException(10013))) IsNot Nothing AndAlso
                  GitHubApi.ConnectionProblem(New Exception("other")) Is Nothing, "a firewall blocking LocalMind is said plainly")
            Check(EngineChanges.IsNewer("v1.9.6", "v1.9.2") AndAlso Not EngineChanges.IsNewer("v1.9.2", "v1.9.6") AndAlso EngineChanges.IsNewer("master-1236-da52b0f", "master-1226-8dfbec8") AndAlso
                  EngineChanges.IsNewer("b13200", "b13171") AndAlso Not EngineChanges.IsNewer("b13171", "b13171"), "engine versions compared (an older release is not 'newer')")
            ' ✂ edits keep the picture's shape; "keep the same resolution" keeps its size
            Dim keep = MediaSize.From(Nothing, "remove the car, keep same resolution")
            Dim kd = keep.EditDims(1920, 1080, 1024, 1024)
            Check(keep.KeepOriginal AndAlso kd.W = 1920 AndAlso Math.Abs(kd.H - 1080) <= 8, "keep same resolution: made at about 1920x1080, then scaled to exactly 1920x1080", $"{kd.W}x{kd.H}")
            Dim big = keep.EditDims(4000, 3000, 1024, 1024)
            Check(big.W * big.H <= 2_500_000 AndAlso Math.Abs(big.W / CDbl(big.H) - 4 / 3.0) < 0.02, "a 12 MP photo is made at about 2.4 MP in its shape", $"{big.W}x{big.H}")
            Dim plain = MediaSize.From(Nothing, "make her hair red")
            Dim pd = plain.EditDims(1920, 1080, 1024, 1024)
            Check(Not plain.KeepOriginal AndAlso Math.Abs(pd.W / CDbl(pd.H) - 16 / 9.0) < 0.05 AndAlso Math.Abs(pd.W * pd.H - 1024 * 1024) < 120_000, "an edit keeps the input's shape at the model's size", $"{pd.W}x{pd.H}")
            Check(MediaSize.KeepAsked("κράτα την ίδια ανάλυση") AndAlso MediaSize.KeepAsked("at its original size") AndAlso Not MediaSize.KeepAsked("a big castle"), "keep-size words (English, Greek)")
            ' ↩ going back to an engine's previous version by hand
            Dim gbRoot = Path.Combine(Path.GetTempPath(), "lm-goback-" & Guid.NewGuid().ToString("N"))
            Dim gbDir = Path.Combine(gbRoot, "cuda13")
            Directory.CreateDirectory(gbDir) : Directory.CreateDirectory(gbDir & ".prev")
            File.WriteAllText(Path.Combine(gbDir, "version.txt"), "b2") : File.WriteAllText(Path.Combine(gbDir, "works.txt"), "")
            File.WriteAllText(Path.Combine(gbDir & ".prev", "version.txt"), "b1") : File.WriteAllText(Path.Combine(gbDir & ".prev", "works.txt"), "")
            Dim wentBack = EngineHistory.GoBack(gbDir, "llama/test")
            Check(wentBack AndAlso EngineHistory.Version(gbDir) = "b1" AndAlso EngineHistory.IsBad("llama/test", "b2"), "going back by hand: b1 in place, b2 not installed again")
            Try : Directory.Delete(gbRoot, True) : Catch : End Try
            ' 📦 the files of an answer, by the paths written before them
            Dim answer = "Here is the app." & vbLf & vbLf & "`src/main.py`" & vbLf & "```python" & vbLf & "print('hi')" & vbLf & "```" & vbLf & vbLf &
                         "**index.html**" & vbLf & "```html" & vbLf & "<p>x</p>" & vbLf & "```" & vbLf & vbLf &
                         "```js title=""static/app.js""" & vbLf & "alert(1)" & vbLf & "```" & vbLf & vbLf & "Run it with:" & vbLf & "```bash" & vbLf & "python src/main.py" & vbLf & "```" & vbLf &
                         "```" & vbLf & "dotnet run" & vbLf & "```" & vbLf & "```bash" & vbLf & "#!/bin/bash" & vbLf & "for i in 1 2; do echo $i; done" & vbLf & "```"
            Dim cf = CodeFiles.FromAnswer(answer)
            Check(String.Join(",", cf.Select(Function(f) f.Path)) = "src/main.py,index.html,static/app.js" AndAlso cf(0).Text = "print('hi')",
                  "answer files: named by the line before / the fence; the 'python src/main.py' command left out", String.Join(",", cf.Select(Function(f) f.Path)))
            Dim zp = Path.Combine(Path.GetTempPath(), "lm-files-" & Guid.NewGuid().ToString("N") & ".zip")
            CodeFiles.SaveZip(cf, zp)
            Using z = IO.Compression.ZipFile.OpenRead(zp)
                Check(z.Entries.Count = 3 AndAlso z.Entries.Any(Function(e) e.FullName = "src/main.py"), "the ZIP keeps the folders")
            End Using
            File.Delete(zp)
            Dim unnamedOnly = CodeFiles.FromAnswer("```python" & vbLf & "import os" & vbLf & "print(1)" & vbLf & "```" & vbLf & "```bash" & vbLf & "dotnet run" & vbLf & "```")
            Check(unnamedOnly.Count = 1 AndAlso unnamedOnly(0).Path = "file1.py", "no names: the code kept as file1.py, the 'dotnet run' command left out", String.Join(",", unnamedOnly.Select(Function(f) f.Path)))
            Check(CodeFiles.AsksForCode("make me a snake game in python") AndAlso CodeFiles.AsksForCode("φτιάξε μου μια εφαρμογή") AndAlso Not CodeFiles.AsksForCode("how are you?"), "asks for code")
            Dim ten = MediaSize.From(Nothing, "make me a 10mp image of a supercar")
            Check(ten.Megapixels = 4 AndAlso Math.Abs(ten.RequestedMegapixels - 10) < 0.01, "10 MP asked: made at 4 MP, enlarged to 10 MP", $"{ten.Megapixels} / {ten.RequestedMegapixels}")
            ' 📅 how long ago an engine version came out
            Check(EngineChanges.Age(DateTime.Now) = "today" AndAlso EngineChanges.Age(DateTime.Now.AddDays(-1)) = "yesterday" AndAlso EngineChanges.Age(DateTime.Now.AddDays(-3)) = "3 days ago",
                  "release age: today / yesterday / 3 days ago")
            ' 🖼🖼 many pictures, one change for each
            Console.WriteLine("== Many pictures, one change")
            Dim kinds As (Text As String, Count As Integer, Archive As Boolean, Mode As Boolean, Want As BatchPictures.BatchKind)() = {
                ("αφαίρεσε το φόντο από όλες", 5, False, False, BatchPictures.BatchKind.Cutout),
                ("ΑΦΑΙΡΕΣΕ ΤΟ ΦΟΝΤΟ", 3, False, False, BatchPictures.BatchKind.Cutout),
                ("Αφαιρεσε το φοντο", 3, False, False, BatchPictures.BatchKind.Cutout),
                ("βγάλε το φόντο", 1, True, False, BatchPictures.BatchKind.Cutout),
                ("βγάλε το φόντο", 1, False, False, BatchPictures.BatchKind.Cutout),
                ("remove backround", 1, False, False, BatchPictures.BatchKind.Cutout),
                ("remove the backgound please", 1, False, False, BatchPictures.BatchKind.Cutout),
                ("remove bakground", 2, False, False, BatchPictures.BatchKind.Cutout),
                ("remove the back ground", 1, False, False, BatchPictures.BatchKind.Cutout),
                ("remove bg", 1, False, False, BatchPictures.BatchKind.Cutout),
                ("Remove the backround and put her on a beach", 1, False, False, BatchPictures.BatchKind.None),
                ("make it black and white", 1, False, False, BatchPictures.BatchKind.None),
                ("remove the background and make a video", 1, False, False, BatchPictures.BatchKind.None),
                ("fix the backend code", 3, False, False, BatchPictures.BatchKind.Edit),
                ("θέλω να είναι χωρίς φόντο", 2, False, False, BatchPictures.BatchKind.Cutout),
                ("κάνε το φόντο διάφανο", 2, False, False, BatchPictures.BatchKind.Cutout),
                ("remove the background from all of them", 4, False, False, BatchPictures.BatchKind.Cutout),
                ("Remove background", 2, False, False, BatchPictures.BatchKind.Cutout),
                ("make the backgrounds transparent", 2, False, False, BatchPictures.BatchKind.Cutout),
                ("cut out the people", 3, False, False, BatchPictures.BatchKind.Cutout),
                ("remove the background and put them on a beach", 3, False, False, BatchPictures.BatchKind.Edit),
                ("replace the background with a white studio", 3, False, False, BatchPictures.BatchKind.Edit),
                ("άλλαξε το φόντο σε παραλία", 3, False, False, BatchPictures.BatchKind.Edit),
                ("βγάλε το φόντο και βάλε λευκό φόντο", 2, False, False, BatchPictures.BatchKind.Edit),
                ("βγάλε το φόντο και βάλ' τους σε παραλία", 2, False, False, BatchPictures.BatchKind.Edit),
                ("make them black and white", 3, False, False, BatchPictures.BatchKind.Edit),
                ("κάν' τες ασπρόμαυρες", 3, False, False, BatchPictures.BatchKind.Edit),
                ("χρωμάτισε όλες τις φωτογραφίες", 2, False, False, BatchPictures.BatchKind.Edit),
                ("βγάλε τα γυαλιά από όλους", 2, False, False, BatchPictures.BatchKind.Edit),
                ("which one is better?", 2, False, False, BatchPictures.BatchKind.None),
                ("make a video from these pictures", 3, False, False, BatchPictures.BatchKind.None),
                ("combine them into one picture", 2, False, False, BatchPictures.BatchKind.None),
                ("φτιάξε ένα βίντεο με αυτές", 3, False, False, BatchPictures.BatchKind.None),
                ("τι δείχνουν αυτές οι φωτογραφίες;", 3, False, False, BatchPictures.BatchKind.None),
                ("ένωσε τις σε μία εικόνα", 2, False, False, BatchPictures.BatchKind.None),
                ("cyberpunk style", 3, False, True, BatchPictures.BatchKind.Edit),
                ("cyberpunk style", 3, False, False, BatchPictures.BatchKind.None),
                ("", 3, False, True, BatchPictures.BatchKind.None)}
            For Each k In kinds
                Dim got = BatchPictures.KindOf(k.Text, k.Count, k.Archive, k.Mode)
                Check(got = k.Want, $"many pictures: ""{k.Text}"" ({k.Count}{If(k.Archive, ", ZIP", "")}{If(k.Mode, ", picture mode", "")}) → {k.Want}", got.ToString())
            Next
            Check(BatchPictures.AsksCutout("remove the backround from that picture") AndAlso BatchPictures.AsksCutout("βγάλε το φόντο") AndAlso
                  Not BatchPictures.AsksCutout("change the background to a beach") AndAlso Not BatchPictures.AsksCutout("make a backend") AndAlso
                  Not BatchPictures.AsksCutout("a picture of a castle"), "asks only for the background removed (the background model, not the edit model)")
            Check(BatchPictures.TypedText("βγάλε το φόντο" & vbCrLf & vbCrLf & "[Attached ZIP photos.zip: 3 pictures]") = "βγάλε το φόντο", "the typed words without the attachment note")

            ' a ZIP: pictures only, by name only (nothing written outside the folder), duplicates renamed
            Dim bt = Path.Combine(Path.GetTempPath(), "lm-batch-test-" & Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(bt)
            Dim zin = Path.Combine(bt, "in.zip")
            Using z = IO.Compression.ZipFile.Open(zin, IO.Compression.ZipArchiveMode.Create)
                For Each e In {"a.jpg", "sub/a.jpg", "../../evil.png", "__MACOSX/._a.jpg", ".hidden.png", "notes.txt", "C:\x\win.PNG", "deep/er/photo.heic"}
                    Using w As New StreamWriter(z.CreateEntry(e).Open())
                        w.Write("x")
                    End Using
                Next
                z.CreateEntry("empty.png")
                z.CreateEntry("folder/")
            End Using
            Check(BatchPictures.ZipHasPictures(zin), "a ZIP with pictures is seen as pictures")
            Dim into = Path.Combine(bt, "out")
            Dim got1 = BatchPictures.CopyPictures(zin, into)
            Dim names = String.Join(",", got1.Files.Select(Function(f) Path.GetFileName(f)))
            Check(names = "evil.png,a.jpg,win.PNG,photo.heic,a (2).jpg", "ZIP pictures: names only, duplicates renamed, others left out", names)
            Check(got1.Files.All(Function(f) Path.GetDirectoryName(f) = into) AndAlso Not File.Exists(Path.Combine(bt, "evil.png")) AndAlso
                  Not File.Exists(Path.Combine(Path.GetDirectoryName(bt), "evil.png")), "a ZIP entry can't write outside its folder")
            Check(got1.Skipped = 4, "ZIP: the macOS copy, the hidden file, the text and the empty picture are left out", got1.Skipped.ToString())
            Dim ztxt = Path.Combine(bt, "docs.zip")
            Using z = IO.Compression.ZipFile.Open(ztxt, IO.Compression.ZipArchiveMode.Create)
                Using w As New StreamWriter(z.CreateEntry("readme.txt").Open())
                    w.Write("x")
                End Using
            End Using
            Check(Not BatchPictures.ZipHasPictures(ztxt) AndAlso Not BatchPictures.ZipHasPictures(Path.Combine(bt, "none.zip")), "a ZIP without pictures stays a document")
            ' at most 300 pictures from one ZIP
            Dim zbig = Path.Combine(bt, "big.zip")
            Using z = IO.Compression.ZipFile.Open(zbig, IO.Compression.ZipArchiveMode.Create)
                For i = 1 To 305
                    Using w As New StreamWriter(z.CreateEntry($"p{i:000}.jpg").Open())
                        w.Write("x")
                    End Using
                Next
            End Using
            Dim gotBig = BatchPictures.CopyPictures(zbig, Path.Combine(bt, "big"))
            Check(gotBig.Files.Count = 300 AndAlso gotBig.Skipped = 5, "at most 300 pictures from one ZIP", $"{gotBig.Files.Count} / {gotBig.Skipped}")
            ' a folder (and the folders in it)
            Dim fold = Path.Combine(bt, "photos")
            Directory.CreateDirectory(Path.Combine(fold, "day2"))
            File.WriteAllText(Path.Combine(fold, "1.jpg"), "x")
            File.WriteAllText(Path.Combine(fold, "day2", "2.png"), "x")
            File.WriteAllText(Path.Combine(fold, "list.txt"), "x")
            Check(BatchPictures.FolderHasPictures(fold) AndAlso Not BatchPictures.FolderHasPictures(Path.Combine(bt, "out-none")), "a folder with pictures is seen as pictures")
            Dim gotF = BatchPictures.CopyPictures(fold, Path.Combine(bt, "fold"))
            Check(String.Join(",", gotF.Files.Select(Function(f) Path.GetFileName(f))) = "1.jpg,2.png" AndAlso gotF.Skipped = 1, "folder: its pictures and those in its folders",
                  String.Join(",", gotF.Files.Select(Function(f) Path.GetFileName(f))))

            ' the results in one ZIP, named after their pictures
            Dim m1 = Path.Combine(bt, "20261224-1-cutout.png"), m2 = Path.Combine(bt, "20261224-2-cutout.png")
            File.WriteAllText(m1, "1") : File.WriteAllText(m2, "2")
            Dim resZip = BatchPictures.SaveResultsZip({(Path.Combine("in", "beach.jpg"), m1), (Path.Combine("in", "beach.png"), m2), (Path.Combine("in", "gone.jpg"), Path.Combine(bt, "missing.png"))}, "cutout", Path.Combine(bt, "outputs"))
            Using z = IO.Compression.ZipFile.OpenRead(resZip)
                Dim zn = String.Join(",", z.Entries.Select(Function(e) e.FullName))
                Check(zn = "beach-cutout.png,beach-cutout (2).png", "results ZIP: named after the pictures, a missing result left out", zn)
            End Using
            Check(BatchPictures.SaveResultsZip(New List(Of (Source As String, Made As String))(), "cutout", bt) Is Nothing, "no results: no ZIP")
            Check(BatchPictures.UniqueName("a/b:c?.png", New HashSet(Of String)()) = "a_b_c_.png" AndAlso BatchPictures.UniqueName("..", New HashSet(Of String)()) = "picture.png", "safe file names")
            Check(BatchPictures.TimeLeft(2, 10, TimeSpan.FromSeconds(20)) = "~2 min left" AndAlso BatchPictures.TimeLeft(1, 3, TimeSpan.FromSeconds(10)) = "~20 s left" AndAlso
                  BatchPictures.TimeLeft(0, 3, TimeSpan.Zero) = "", "time left", BatchPictures.TimeLeft(2, 10, TimeSpan.FromSeconds(20)))
            Check(BatchPictures.MadeFile("![x](https://outputs.localmind/20261224-1-cutout.png)" & vbLf & "_model_", bt) = m1 AndAlso
                  BatchPictures.MadeFile("(No picture model is downloaded yet)", bt) Is Nothing, "the picture an answer shows")

            Dim answers = {"![a](https://outputs.localmind/20261224-1-cutout.png)" & vbLf & "![b](https://outputs.localmind/20261224-2-cutout.png)", "no picture here", "[🎬 v](https://outputs.localmind/x.mp4)"}
            Check(BatchPictures.LastPicture(answers, bt) = m2 AndAlso BatchPictures.LastPicture({"![a](https://outputs.localmind/gone.png)"}, bt) Is Nothing,
                  "the last picture made in the chat (still on disk)")
            Dim single1 = BatchPictures.Answer(True, 1, New List(Of (Source As String, Made As String)) From {(Path.Combine("in", "me.jpg"), m1)}, Nothing, New List(Of String)(), Nothing, TimeSpan.FromSeconds(6), True)
            Check(Not single1.Contains("1/1") AndAlso Not single1.Contains("savezip") AndAlso Not MarkdownRenderer.ToHtml(single1).Contains("gallery"), "one picture: no count, no ZIP, shown as usual", single1)
            ' the answer: what was done, the pictures side by side (each with small buttons), the ZIP button
            Dim res As New List(Of (Source As String, Made As String)) From {(Path.Combine("in", "beach.jpg"), m1), (Path.Combine("in", "dog [1].png"), m2)}
            Dim amd = BatchPictures.Answer(True, 3, res, resZip, New List(Of String) From {"cat.jpg: out of memory"}, Nothing, TimeSpan.FromSeconds(75), True)
            Dim ah = MarkdownRenderer.ToHtml(amd)
            Check(amd.Contains("2/3") AndAlso amd.Contains("1 min 15 s"), "answer: 2 of 3 done, the time it took", amd)
            Check(ah.Contains("class=""gallery") AndAlso Text.RegularExpressions.Regex.Matches(ah, "class=""cell""").Count = 2 AndAlso ah.Contains("cell-name") AndAlso
                  ah.Contains("onclick=""zoom(this.src)"""), "answer: the pictures side by side, with their names; a click shows them big", ah)
            Check(Text.RegularExpressions.Regex.Matches(ah, "download\?f=20261224").Count = 2 AndAlso Not ah.Contains("variations?f=") AndAlso Not Text.RegularExpressions.Regex.IsMatch(ah, "<img src=""https://outputs"),
                  "answer: small buttons per picture (not the full row)")
            Check(ah.Contains("action.localmind/savezip?f=") AndAlso ah.Contains("cat.jpg: out of memory"), "answer: the ZIP button stays, failures listed")
            Dim one = MarkdownRenderer.ToHtml("![x](https://outputs.localmind/a.png)")
            Check(Not one.Contains("gallery") AndAlso one.Contains("variations?f="), "one picture: shown as before, with all its buttons")
            Dim editAns = BatchPictures.Answer(False, 2, res, Nothing, New List(Of String)(), "Make the photo black and white", TimeSpan.FromSeconds(5), False)
            Check(editAns.Contains("> Make the photo black and white") AndAlso Not editAns.Contains("savezip"), "edit answer: the instruction shown; no ZIP yet while working")

            ' ✂ which background model: the full one with 16 GB of RAM or more
            Dim cutR = MediaStudio.CutoutRecipe()
            Check(cutR IsNot Nothing AndAlso cutR.Variants.Count = 2, "background tool has two models")
            If cutR IsNot Nothing Then
                Check(MediaStudio.CutoutVariant(cutR, 31L * 1024 * 1024 * 1024).Label = "full 1024" AndAlso MediaStudio.CutoutVariant(cutR, 15800L * 1024 * 1024).Label = "full 1024" AndAlso
                      MediaStudio.CutoutVariant(cutR, 8L * 1024 * 1024 * 1024).Label = "lite 512", "full model with 16 GB of RAM, lite with 8 GB")
                Check(cutR.Variants(0).Repo = "onnx-community/BiRefNet-ONNX" AndAlso cutR.Variants(0).Size = 972666916, "full model file")
            End If

            ' ✂ the background model itself (when its files are here: LM_BIREFNET=folder with lite.onnx, full.onnx and the reference data)
            Dim birDir = Environment.GetEnvironmentVariable("LM_BIREFNET")
            If Not String.IsNullOrEmpty(birDir) AndAlso Directory.Exists(birDir) Then
                For Each nm In {"lite", "full"}
                    Dim raw = File.ReadAllBytes(Path.Combine(birDir, $"t-{nm}.bin"))
                    Dim tens(raw.Length \ 4 - 1) As Single
                    Buffer.BlockCopy(raw, 0, tens, 0, raw.Length)
                    Dim want = File.ReadAllBytes(Path.Combine(birDir, $"a-{nm}.bin"))
                    Dim asked = 0
                    Dim sw2 = Diagnostics.Stopwatch.StartNew()
                    Dim r = OnnxTools.AlphaFrom(Path.Combine(birDir, nm & ".onnx"), Function(side)
                                                                                         asked = side
                                                                                         Return tens
                                                                                     End Function)
                    Dim diff = 0L, maxDiff = 0
                    For i = 0 To want.Length - 1
                        Dim dd = Math.Abs(CInt(r.Alpha(i)) - CInt(want(i)))
                        diff += dd
                        maxDiff = Math.Max(maxDiff, dd)
                    Next
                    Dim wantSide = If(nm = "full", 1024, 512)
                    Check(asked = wantSide AndAlso r.Side = wantSide AndAlso r.Alpha.Length = wantSide * wantSide, $"BiRefNet {nm}: reads {wantSide}×{wantSide}", $"{asked} {r.Side}")
                    Check(diff / CDbl(want.Length) < 0.5 AndAlso maxDiff <= 2, $"BiRefNet {nm}: the same mask as the reference ({sw2.Elapsed.TotalSeconds:0.0} s)", $"mean {diff / CDbl(want.Length):0.000}, max {maxDiff}")
                    Dim opaque = r.Alpha.Where(Function(x) x > 128).Count() / CDbl(r.Alpha.Length)
                    Check(opaque > 0.2 AndAlso opaque < 0.6, $"BiRefNet {nm}: the cats kept, the background gone ({opaque:P0} kept)")
                Next
                OnnxTools.ReleaseModels()
            Else
                Console.WriteLine("  (BiRefNet model test skipped: set LM_BIREFNET)")
            End If
            Try : Directory.Delete(bt, True) : Catch : End Try
            ' 🔍 zoom by words
            Console.WriteLine("== Zoom")
            For Each z In {("ζούμαρε το φεγγάρι", True), ("θέλω να μου ζουμάρεις τον άνθρωπο με το μαύρο σακάκι", True), ("Ζουμαρε την πινακιδα", True),
                           ("μεγέθυνε τη φωτογραφία", True), ("κάνε ένα κοντινό στο πρόσωπο", True), ("zoom in on the moon", True),
                           ("Zoom into the man in the black jacket", True), ("enhance the license plate", True), ("give me a close-up of the dog", True),
                           ("make a video with a slow zoom", False), ("φτιάξε βίντεο με ζουμ", False), ("what is in this picture?", False),
                           ("βγάλε το φόντο", False), ("make it black and white", False)}
                Check(ZoomTools.AsksZoom(z.Item1) = z.Item2, $"zoom: ""{z.Item1}"" → {z.Item2}")
            Next
            Check(ZoomTools.AsksToPick("ζούμαρε, θα σου δείξω εγώ πού") AndAlso ZoomTools.AsksToPick("I'll show you where") AndAlso ZoomTools.AsksToPick("let me pick the area") AndAlso
                  ZoomTools.AsksToPick("να το διαλέξω εγώ") AndAlso ZoomTools.AsksToPick("με το ποντίκι") AndAlso Not ZoomTools.AsksToPick("zoom in on the moon") AndAlso
                  Not ZoomTools.AsksToPick("ζούμαρε τον άνθρωπο"), "zoom: the user marks the area themselves")
            Check(ZoomTools.AsksPreview("ζούμαρε το φεγγάρι αλλά δείξε μου πρώτα") AndAlso ZoomTools.AsksPreview("show me where before you zoom") AndAlso
                  Not ZoomTools.AsksPreview("ζούμαρε το φεγγάρι"), "zoom: show the area first")
            For Each z In {("upscale this image", True), ("upscale", True), ("enlarge the photo", True), ("enlarge image 2x", True), ("μεγέθυνε την εικόνα", True), ("μεγέθυνε τη φωτογραφία 2 φορές", True), ("μεγάλωσε την εικόνα", True), ("κάν' την 10 MP", True), ("θέλω την φωτογραφία σε μεγαλύτερη ανάλυση", True), ("make the picture bigger", True), ("higher resolution please", True), ("make it 20 megapixels", True), ("μεγέθυνε το φεγγάρι", False), ("μεγέθυνε το φεγγάρι 2x", False), ("zoom in on the moon", False), ("ζούμαρε τον άνθρωπο με το μαύρο σακάκι", False), ("zoom the picture 4x", False), ("upscale the video", False), ("θα σου δείξω πού να μεγεθύνει", False), ("ζούμαρε", False), ("enhance", False)}
                Check(ZoomTools.AsksEnlarge(z.Item1) = z.Item2, $"enlarge: ""{z.Item1}"" → {z.Item2}")
            Next
            For Each z In {("enhance image and enlarge to 12mp", True, True), ("βελτίωσε την εικόνα και μεγάλωσέ την 12 MP", True, True), ("upscale image", True, False), ("καθάρισε τη φωτογραφία και κάν' την 20 MP", True, True), ("enlarge the photo 2x", True, False), ("upscale with more detail", True, True), ("μεγέθυνε την εικόνα", True, False)}
                Check(ZoomTools.AsksEnlarge(z.Item1) = z.Item2 AndAlso ZoomTools.AsksEnhance(z.Item1) = z.Item3, $"enlarge: ""{z.Item1}"" → enlarge {z.Item2}, AI pass first {z.Item3}")
            Next
            For Each z In {"i want to zoom selected area", "zoom into the selected area", "zoom the area I select", "ζούμαρε την επιλεγμένη περιοχή", "κάνε ζουμ στην περιοχή που θα διαλέξω"}
                Check(ZoomTools.AsksZoom(z) AndAlso ZoomTools.AsksToPick(z) AndAlso Not ZoomTools.AsksEnlarge(z), $"zoom: ""{z}"" opens the area window")
            Next
            Check(Not ZoomTools.AsksToPick("zoom in on the moon") AndAlso Not ZoomTools.AsksToPick("ζούμαρε το φεγγάρι"), "zoom: a named part is found, not marked")
            Dim et1 = ZoomTools.EnlargeTarget(1000, 1000, "upscale"), et2 = ZoomTools.EnlargeTarget(1000, 500, "enlarge 2x"), et3 = ZoomTools.EnlargeTarget(1024, 1024, "κάν' την 10 MP"), et4 = ZoomTools.EnlargeTarget(4000, 4000, "upscale")
            Check(et1 = New Drawing.Size(4000, 4000) AndAlso et2 = New Drawing.Size(2000, 1000) AndAlso Math.Abs(et3.Width * et3.Height / 1000000.0 - 10) < 0.1 AndAlso et4 = New Drawing.Size(4000, 4000),
                  "enlarge: 4× by default (16 MP at most), 2× asked, 10 MP asked, a large picture stays", $"{et1} {et2} {et3} {et4}")
            Check(ZoomTools.AsksWhole("μεγέθυνε τη φωτογραφία") AndAlso ZoomTools.AsksWhole("ζούμαρε") AndAlso ZoomTools.AsksWhole("upscale this picture") AndAlso
                  ZoomTools.AsksWhole("enhance the whole photo") AndAlso Not ZoomTools.AsksWhole("ζούμαρε το φεγγάρι") AndAlso Not ZoomTools.AsksWhole("zoom in on the moon"),
                  "zoom: the whole picture vs a part")
            Check(ZoomTools.AsksMaxDetail("ζούμαρε το φεγγάρι με μέγιστη λεπτομέρεια") AndAlso ZoomTools.AsksMaxDetail("zoom with maximum detail") AndAlso
                  Not ZoomTools.AsksMaxDetail("ζούμαρε το φεγγάρι"), "zoom: maximum detail only when asked")
            Check(ZoomTools.IsCorrection("όχι, τον αριστερό") AndAlso ZoomTools.IsCorrection("no, the left one") AndAlso ZoomTools.IsCorrection("πιο πάνω") AndAlso
                  ZoomTools.IsCorrection("λάθος, τον άλλο") AndAlso Not ZoomTools.IsCorrection("ευχαριστώ!") AndAlso Not ZoomTools.IsCorrection("thanks, perfect") AndAlso
                  Not ZoomTools.IsCorrection("τι ώρα είναι;"), "zoom: a correction of the last zoom (not a thank-you)")
            Check(ZoomTools.FactorAsked("ζούμαρε 8x το φεγγάρι") = 8 AndAlso ZoomTools.FactorAsked("zoom x2") = 2 AndAlso ZoomTools.FactorAsked("4 φορές") = 4 AndAlso
                  ZoomTools.FactorAsked("ζούμαρε το φεγγάρι") = 0, "zoom: 2×, 4×, 8× asked")
            Check(ZoomTools.MentionsPerson("τον άνθρωπο με το μαύρο σακάκι") AndAlso ZoomTools.MentionsPerson("the woman's face") AndAlso Not ZoomTools.MentionsPerson("το φεγγάρι"),
                  "zoom: a person (faces repaired)")
            Check(ZoomTools.VisionSize(640, 480) = New Drawing.Size(616, 476) AndAlso ZoomTools.VisionSize(4000, 3000) = New Drawing.Size(1148, 840) AndAlso
                  ZoomTools.VisionSize(4000, 3000).Width * ZoomTools.VisionSize(4000, 3000).Height <= ZoomTools.VisionMaxPixels, "zoom: picture size for the vision model (28-pixel blocks)",
                  ZoomTools.VisionSize(4000, 3000).ToString())
            ' the vision model's answer (a real one) → boxes in the photo's pixels
            Dim vlReply = "```json" & vbLf & "[" & vbLf & vbTab & "{""bbox_2d"": [12, 54, 305, 469], ""label"": ""cat""}" & vbLf & "]" & vbLf & "```"
            Dim bx = ZoomTools.ParseBoxes(vlReply, New Drawing.Size(616, 476), New Drawing.Size(640, 480))
            Check(bx.Count = 1 AndAlso bx(0).Box = Drawing.Rectangle.FromLTRB(12, 54, 317, 473) AndAlso bx(0).Label = "cat", "zoom: the answer's box mapped to the photo",
                  If(bx.Count > 0, bx(0).Box.ToString(), "none"))
            Dim two = ZoomTools.ParseBoxes("[{""bbox_2d"": [319, 77, 356, 187], ""label"": ""remote""}, {""bbox_2d"": [40, 72, 175, 115], ""label"": ""remote""}, {""bbox_2d"": [320, 78, 355, 186], ""label"": ""remote""}]",
                                           New Drawing.Size(616, 476), New Drawing.Size(616, 476))
            Check(two.Count = 2, "zoom: several boxes, a repeated one dropped", two.Count.ToString())
            Check(ZoomTools.ParseBoxes("[]", New Drawing.Size(100, 100), New Drawing.Size(100, 100)).Count = 0 AndAlso
                  ZoomTools.ParseBoxes("I can't see a moon here.", New Drawing.Size(100, 100), New Drawing.Size(100, 100)).Count = 0, "zoom: nothing found")
            Check(ZoomTools.ParseBoxes("The moon is at 400, 50, 480, 130.", New Drawing.Size(616, 476), New Drawing.Size(1232, 952)).FirstOrDefault().Box = Drawing.Rectangle.FromLTRB(800, 100, 960, 260),
                  "zoom: numbers in plain text")
            Check(ZoomTools.ParseBoxes("[0.1, 0.2, 0.5, 0.6]", New Drawing.Size(100, 100), New Drawing.Size(1000, 1000)).FirstOrDefault().Box = Drawing.Rectangle.FromLTRB(100, 200, 500, 600),
                  "zoom: 0–1 numbers")
            Check(ZoomTools.ParseBoxes("[{""bbox_2d"": [-20, -5, 700, 500]}]", New Drawing.Size(640, 480), New Drawing.Size(640, 480)).FirstOrDefault().Box = New Drawing.Rectangle(0, 0, 640, 480),
                  "zoom: a box outside the picture is cut to it")
            ' the part to cut: a margin, at least 64 px, inside the picture
            Check(ZoomTools.CropArea(New Drawing.Rectangle(100, 100, 200, 100), New Drawing.Size(1000, 1000)) = New Drawing.Rectangle(70, 85, 260, 130), "zoom: 15 % margin")
            Check(ZoomTools.CropArea(New Drawing.Rectangle(0, 0, 10, 10), New Drawing.Size(1000, 1000)) = New Drawing.Rectangle(0, 0, 64, 64), "zoom: a tiny box grows to 64 px (inside the picture)")
            Check(ZoomTools.CropArea(New Drawing.Rectangle(950, 950, 50, 50), New Drawing.Size(1000, 1000)) = New Drawing.Rectangle(934, 934, 66, 66), "zoom: at the corner it stays inside",
                  ZoomTools.CropArea(New Drawing.Rectangle(950, 950, 50, 50), New Drawing.Size(1000, 1000)).ToString())
            Check(ZoomTools.Passes(New Drawing.Size(300, 200), 0) = 2 AndAlso ZoomTools.Passes(New Drawing.Size(800, 600), 0) = 1 AndAlso ZoomTools.Passes(New Drawing.Size(800, 600), 8) = 2 AndAlso
                  ZoomTools.Passes(New Drawing.Size(100, 100), 2) = 1, "zoom: one or two 4× passes")
            Check(ZoomTools.ResultSize(New Drawing.Size(300, 200), 2, 0) = New Drawing.Size(4096, 2731) AndAlso ZoomTools.ResultSize(New Drawing.Size(500, 400), 1, 0) = New Drawing.Size(2000, 1600) AndAlso
                  ZoomTools.ResultSize(New Drawing.Size(500, 400), 1, 2) = New Drawing.Size(1000, 800), "zoom: result size (at most 4096)", ZoomTools.ResultSize(New Drawing.Size(300, 200), 2, 0).ToString())
            Check(ZoomTools.FaceSquare(New Drawing.Rectangle(100, 100, 50, 80), New Drawing.Size(1000, 1000)) = New Drawing.Rectangle(69, 84, 112, 112) AndAlso
                  ZoomTools.FaceSquare(New Drawing.Rectangle(0, 0, 50, 50), New Drawing.Size(1000, 1000)).Location = Drawing.Point.Empty, "zoom: face square (40 % around, inside)",
                  ZoomTools.FaceSquare(New Drawing.Rectangle(100, 100, 50, 80), New Drawing.Size(1000, 1000)).ToString())
            Dim zr As New List(Of ZoomTools.ZoomResult) From {New ZoomTools.ZoomResult With {.Label = "man in black jacket", .File = "x\20261225-zoom-man.png", .Size = New Drawing.Size(2000, 1600), .Faces = 1}}
            Dim zmd = ZoomTools.Answer("x\20261225-zoom-area.png", zr, "ζούμαρε τον άνθρωπο", False, Nothing)
            Dim zh = MarkdownRenderer.ToHtml(zmd)
            Check(zh.Contains("class=""gallery") AndAlso zmd.Contains("2000×1600") AndAlso zmd.Contains("CodeFormer") AndAlso zmd.Contains("⚠") AndAlso zmd.Contains("I’ll show you"),
                  "zoom answer: the marked photo and the zoom side by side, faces noted, how to correct", zmd)
            Dim zm2 = ZoomTools.Answer("a.png", New List(Of ZoomTools.ZoomResult) From {New ZoomTools.ZoomResult With {.File = "b.png", .Size = New Drawing.Size(800, 800)}}, "zoom in on the moon", True, Nothing)
            Check(Not zm2.Contains("⚠") AndAlso zm2.Contains("area chosen by you"), "zoom answer: the moon needs no warning; a marked area is said")
            Check(ZoomTools.Answer(Nothing, New List(Of ZoomTools.ZoomResult)(), "x", False, "not found").Contains("not found"), "zoom answer: nothing found is said")
            Check(ZoomTools.LocatePrompt("όχι, τον αριστερό", "ζούμαρε τον άνθρωπο").Contains("Now they correct it") AndAlso ZoomTools.LocatePrompt("x").Contains("bbox_2d"),
                  "zoom: the question (with the earlier request for a correction)")
            Dim zcat = MediaStudio.Recipes().FirstOrDefault(Function(x) x.Id = "upscale-nomos8ksc")
            Dim fcat = MediaStudio.Recipes().FirstOrDefault(Function(x) x.Id = "face-codeformer")
            Check(zcat IsNot Nothing AndAlso zcat.IsUpscaler AndAlso zcat.Variants(0).Size = 33467822 AndAlso fcat IsNot Nothing AndAlso fcat.Kind = "tool" AndAlso fcat.Can("restore-face") AndAlso
                  Not fcat.Can("remove-bg") AndAlso MediaStudio.CutoutRecipe().Id = "remove-bg", "zoom: the enlarger and face repair are in the model list",
                  $"{zcat?.Id} {zcat?.IsUpscaler} {zcat?.Variants?.FirstOrDefault()?.Size} | {fcat?.Id} {fcat?.Kind} {String.Join(",", If(fcat?.Tasks, New List(Of String)()))} | {MediaStudio.CutoutRecipe()?.Id}")

            ' 🙂 CodeFormer itself, against the reference (LM_ZOOM = folder with codeformer.onnx, cf-in.bin, cf-out.bin)
            Dim zDir = Environment.GetEnvironmentVariable("LM_ZOOM")
            If Not String.IsNullOrEmpty(zDir) AndAlso File.Exists(Path.Combine(zDir, "cf-in.bin")) Then
                Dim rawIn = File.ReadAllBytes(Path.Combine(zDir, "cf-in.bin")), rawOut = File.ReadAllBytes(Path.Combine(zDir, "cf-out.bin"))
                Dim tin(rawIn.Length \ 4 - 1) As Single, tout(rawOut.Length \ 4 - 1) As Single
                Buffer.BlockCopy(rawIn, 0, tin, 0, rawIn.Length)
                Buffer.BlockCopy(rawOut, 0, tout, 0, rawOut.Length)
                Dim swf = Diagnostics.Stopwatch.StartNew()
                Dim got = OnnxTools.FacesFrom(Path.Combine(zDir, "codeformer.onnx"), New List(Of Single()) From {tin})(0)
                Dim maxD = 0.0
                For i = 0 To tout.Length - 1
                    maxD = Math.Max(maxD, Math.Abs(got(i) - tout(i)))
                Next
                Check(got.Length = 512 * 512 * 3 AndAlso maxD < 0.01, $"CodeFormer: the same face as the reference ({swf.Elapsed.TotalSeconds:0.0} s)", $"max diff {maxD:0.0000}")
            Else
                Console.WriteLine("  (CodeFormer test skipped: set LM_ZOOM)")
            End If

            ' 🔍 SeedVR2 for enlarging: parts, putting them back, colours, the engine's script
            Check(SeedTools.Parts(900, 1024, 96).SequenceEqual({0}) AndAlso SeedTools.Parts(3000, 1024, 96).SequenceEqual({0, 659, 1317, 1976}), "SeedVR2: the parts of a long side", String.Join(",", SeedTools.Parts(3000, 1024, 96)))
            Dim sk As New Pic(700, 500)
            For i = 0 To sk.D.Length - 1 : sk.D(i) = CByte((i * 7 + i \ 2100) Mod 256) : Next
            Dim sxs = SeedTools.Parts(700, 512, SeedTools.Lap), sys = SeedTools.Parts(500, 512, SeedTools.Lap)
            Dim sparts As New List(Of Pic)
            For Each y In sys
                For Each x In sxs
                    sparts.Add(sk.Crop(x, y, Math.Min(512, 700), Math.Min(512, 500)))
                Next
            Next
            Dim smerged = SeedTools.Merge(sparts, sxs, sys, Math.Min(512, 700), Math.Min(512, 500), 700, 500)
            Check(sparts.Count = 2 AndAlso smerged.D.SequenceEqual(sk.D), "SeedVR2: the parts put back give the same picture", $"{sparts.Count} parts")
            Dim warm = sk.Clone()
            For i = 2 To warm.D.Length - 1 Step 3 : warm.D(i) = CByte(Math.Min(255, warm.D(i) + 6)) : Next
            Dim matched = SeedTools.MatchColors(sk, warm)
            Dim avgR = Function(pp As Pic) Enumerable.Range(0, pp.W * pp.H).Average(Function(q) CDbl(pp.D(q * 3 + 2)))
            Check(Math.Abs(avgR(matched) - avgR(sk)) < 1.5, "SeedVR2: the colours of the plain picture kept", $"{avgR(sk):0.0} / {avgR(warm):0.0} → {avgR(matched):0.0}")
            Dim sc = SeedTools.Script({("C:\in\a.png", "C:\out\a.png")}.ToList(), "D:\m\seedvr2_3b.safetensors", "D:\m\vae.safetensors", True)
            Check(sc.Contains("load_dit(""D:/m/seedvr2_3b.safetensors"", params_backend = ""cpu"")") AndAlso sc.Contains("saved0 = restore(""C:/in/a.png"", ""C:/out/a.png""") AndAlso
                  sc.Contains("seedvr2::positive_embedding(dit)") AndAlso Not sc.Contains(vbCr), "SeedVR2: the engine's script")
            Dim seedRec = SeedTools.Recipe()
            Check(seedRec IsNot Nothing AndAlso SeedTools.VariantFor(seedRec, 16).Label.StartsWith("7B") AndAlso SeedTools.VariantFor(seedRec, 8).Label.StartsWith("3B") AndAlso
                  seedRec.Parts.Any(Function(x) x.Role = "vae") AndAlso ModelFamilies.MediaAllowed(seedRec), "SeedVR2: in the model list, 7B on 16 GB, 3B on 8 GB")
            ' (the recommended sets: Nomos + SeedVR2 for enlarging, the edition LocalMind uses on that card; no Real-ESRGAN)
            For Each tier In {("8gb", 8.0), ("12gb", 12.0), ("16gb", 16.0)}
                Dim su = SetupLibrary.BuiltIn(tier.Item1)
                Dim seedIt = su?.Items.FirstOrDefault(Function(x) x.Id = SeedTools.RecipeId)
                Dim ok = su IsNot Nothing AndAlso seedIt IsNot Nothing AndAlso seedIt.Variant = SeedTools.VariantFor(seedRec, tier.Item2 - 0.1).Label AndAlso
                         su.Items.Any(Function(x) x.Id = SeedTools.EnlargerId) AndAlso Not su.Items.Any(Function(x) x.Id = "upscale-realesrgan") AndAlso
                         su.Items.Where(Function(x) x.Kind = "media").All(Function(x) MediaStudio.Recipes().Any(Function(r) r.Id = x.Id AndAlso r.Variants.Any(Function(v) v.Label = x.Variant)))
                Check(ok, $"setup {tier.Item1}: Nomos + SeedVR2 {seedIt?.Variant} for enlarging, every model in the list exists")
            Next
            ' 🎬🎵 music video: what it is asked for, the song's beat, the scenes, the story, the clips fitted to the music
            For Each z In {("make a music video for this song", True), ("φτιάξε μουσικό βίντεο για αυτό το τραγούδι", True), ("θέλω βίντεο κλιπ", True),
                           ("φτιάξε ένα βίντεο για το τραγούδι με αυτές τις φωτογραφίες", True), ("make a video for this song with these pictures", True),
                           ("make a video of a cat", False), ("γράψε μου ένα τραγούδι", False), ("animate this photo", False)}
                Check(MusicVideo.AsksMusicVideo(z.Item1) = z.Item2, $"music video: ""{z.Item1}"" → {z.Item2}")
            Next
            Check(MusicVideo.WantsAutomatic("φτιάξε μουσικό βίντεο αυτόματα") AndAlso MusicVideo.WantsAutomatic("make a music video, don't ask") AndAlso
                  Not MusicVideo.WantsAutomatic("make a music video") AndAlso MusicVideo.WantsReview("φτιάξε βίντεο κλιπ, δείξε μου πρώτα την ιστορία") AndAlso
                  Not MusicVideo.WantsReview("make a music video"), "music video: automatically / story first / neither (asked at the start)")
            Check(MusicVideo.WantsLyrics("music video with lyrics") AndAlso MusicVideo.WantsLyrics("με στίχους") AndAlso Not MusicVideo.WantsLyrics("music video") AndAlso
                  MusicVideo.WantsVertical("κάθετο για tiktok") AndAlso Not MusicVideo.WantsVertical("music video"), "music video: with the words, upright")
            ' a click every half second (120 BPM) with a little noise, 40 s
            Dim rate = 11025, rnd As New Random(7)
            Dim clicks(rate * 40 - 1) As Short
            For i = 0 To clicks.Length - 1
                clicks(i) = CShort(rnd.Next(-300, 300))
            Next
            For tc = 0.25 To 39.9 Step 0.5
                Dim at = CInt(tc * rate)
                For j = 0 To 400
                    clicks(at + j) = CShort(Math.Max(-32000, Math.Min(32000, 20000 * Math.Exp(-j / 80.0) * Math.Sin(j * 0.7))))
                Next
            Next
            Dim shp = MusicVideo.Analyze(clicks, rate)
            Dim gaps = shp.Beats.Zip(shp.Beats.Skip(1), Function(a, b) b - a).ToList()
            Check(Math.Abs(shp.Bpm - 120) <= 2 AndAlso gaps.Count > 50 AndAlso gaps.All(Function(g) Math.Abs(g - 0.5) < 0.05) AndAlso
                  shp.Beats.All(Function(b) Math.Abs(((b - 0.25) / 0.5) - Math.Round((b - 0.25) / 0.5)) < 0.12),
                  "music video: tempo and beats of a 120 BPM click track", $"{shp.Bpm} BPM, {shp.Beats.Count} beats, first {String.Join(" ", shp.Beats.Take(4))}")
            For Each tempo In {84.0, 97.0, 140.0, 172.0}
                Dim beat = 60 / tempo
                Dim music(rate * 30 - 1) As Short
                For i = 0 To music.Length - 1
                    music(i) = CShort(rnd.Next(-1500, 1500))
                Next
                Dim bq = 0.3
                Dim nb = 0
                While bq < 29.5
                    Dim at = CInt(bq * rate), loud = If(nb Mod 2 = 0, 24000.0, 12000.0)
                    For j = 0 To 600
                        music(at + j) = CShort(Math.Max(-32000, Math.Min(32000, music(at + j) + loud * Math.Exp(-j / 120.0) * Math.Sin(j * 0.15))))
                    Next
                    bq += beat : nb += 1
                End While
                Dim sh2 = MusicVideo.Analyze(music, rate)
                Check(Math.Abs(sh2.Bpm - tempo) <= 1.5, $"music video: tempo of a {tempo} BPM beat with noise", $"{sh2.Bpm} BPM")
            Next
            Dim longSong As New MusicVideo.SongShape With {.Seconds = 210, .Bpm = 120}
            For tb = 0.25 To 209.9 Step 0.5 : longSong.Beats.Add(tb) : Next
            Dim slots = MusicVideo.SceneSlots(longSong)
            Check(slots.Count = 30 AndAlso Math.Abs(slots.Sum(Function(x) x.Length) - 210) < 0.05 AndAlso slots.All(Function(x) x.Length >= 2.5) AndAlso
                  slots.Skip(1).All(Function(x) Math.Abs(((x.Start - 0.25) / 0.5) - Math.Round((x.Start - 0.25) / 0.5)) < 0.01),
                  "music video: a 3:30 song in 30 scenes, cut on the beat", $"{slots.Count} scenes, starts {String.Join(" ", slots.Take(4).Select(Function(x) x.Start))}")
            Dim huge = MusicVideo.SceneSlots(New MusicVideo.SongShape With {.Seconds = 600})
            Check(huge.Count = MusicVideo.MostScenes AndAlso Math.Abs(huge.Sum(Function(x) x.Length) - 600) < 0.05, "music video: a 10-minute song: fewer, longer scenes", $"{huge.Count}")
            Dim cuesMv = MusicVideo.ReadSrt("1" & vbLf & "00:00:01,000 --> 00:00:04,500" & vbLf & "I walk alone" & vbLf & vbLf & "2" & vbLf & "00:00:08,000 --> 00:00:12,000" & vbLf & "[Music]" & vbLf & vbLf &
                                            "3" & vbLf & "00:00:15,200 --> 00:00:18,000" & vbLf & "under the city lights" & vbLf)
            Dim few = MusicVideo.SceneSlots(New MusicVideo.SongShape With {.Seconds = 28})
            MusicVideo.AddWords(few, cuesMv)
            Check(cuesMv.Count = 2 AndAlso few.Count = 4 AndAlso few(0).Words = "I walk alone" AndAlso few(2).Words = "under the city lights" AndAlso few(1).Words = "",
                  "music video: the words sung in each scene ([Music] left out)", String.Join(" | ", few.Select(Function(x) x.Words)))
            Dim story = MusicVideo.ParseStory("Here it is: {""title"":""Night Walk"",""summary"":""Μια βόλτα."",""style"":""neon noir"",""scenes"":[" &
                                              "{""n"":1,""pictures"":[1],""prompt"":""a man walks in the rain""},{""n"":2,""pictures"":[5],""prompt"":""city lights""},{""n"":3,""prompt"":""dawn""}]}", few, 2)
            Check(story.Title = "Night Walk" AndAlso story.Style = "neon noir" AndAlso story.Scenes.Count = 4 AndAlso story.Scenes(0).Pictures.SequenceEqual({1}) AndAlso
                  story.Scenes(1).Pictures.SequenceEqual({2}) AndAlso story.Scenes(3).Prompt.StartsWith("dawn") AndAlso story.Scenes(3).Words = "",
                  "music video: the story read; a picture out of range dropped, an unused picture put in; a missing scene carries on",
                  String.Join(" | ", story.Scenes.Select(Function(x) $"{String.Join(",", x.Pictures)}:{x.Prompt}")))
            Dim cut = MusicVideo.ParseStory("```json" & vbLf & "{""title"":""Cut"",""style"":""warm"",""scenes"":[{""n"":1,""pictures"":[2],""prompt"":""a girl on a \""red\"" bike""},{""n"":2,""prompt"":""the sea at noon""},{""n"":3,""prompt"":""the sea at ni", few, 2)
            Check(cut.Title = "Cut" AndAlso cut.Scenes(0).Prompt = "a girl on a ""red"" bike" AndAlso cut.Scenes(0).Pictures.SequenceEqual({2}) AndAlso cut.Scenes(1).Prompt = "the sea at noon" AndAlso
                  cut.Scenes(1).Pictures.SequenceEqual({1}), "music video: a story cut off mid-way is still used", String.Join(" | ", cut.Scenes.Select(Function(x) $"{String.Join(",", x.Pictures)}:{x.Prompt}")))
            Dim mvRef = MusicVideo.ReferencePrompt("She dances on the balcony at sunset, slow orbit.", "cinematic, warm 35mm", {"a young woman with dark hair, a green top and a long blue skirt.", "a sea view with hills"})
            Check(mvRef.StartsWith("<Subject 1> is a young woman with dark hair, a green top and a long blue skirt, whose face, hair, body and clothes come from <Picture 1>.") AndAlso
                  mvRef.Contains("<Subject 2> is a sea view with hills") AndAlso mvRef.Contains("[reference generation] She dances on the balcony at sunset, slow orbit. cinematic, warm 35mm.") AndAlso
                  mvRef.EndsWith("not the background of the pictures."), "music video: the MiniMax reference prompt (<Picture n> as <Subject n>)", mvRef)
            Check(MusicVideo.WantsPerformance("make me a music video for this song with this picture.girl will sing and dance") AndAlso MusicVideo.WantsPerformance("η κοπέλα να τραγουδάει και να χορεύει") AndAlso
                  Not MusicVideo.WantsPerformance("make a music video for this song") AndAlso MusicVideo.StorySystemPrompt(10, 1).Contains("unless the user's wishes ask for it"),
                  "music video: singing and dancing asked for are shown")
            Check(ChatAgent.WordsToSay("say this" & vbLf & "The dead rise every night") = "The dead rise every night" AndAlso ChatAgent.WordsToSay("say this: Good morning everyone") = "Good morning everyone" AndAlso
                  ChatAgent.WordsToSay("πες αυτό: Καλημέρα σε όλους") = "Καλημέρα σε όλους", "voice: 'say this: …' speaks only the words after it")
            ' 🗣 Fish S2 Pro: a story with [cues] made in one go (each cue then changes the tone where it stands)
            Dim tale = "[sad, slow storyteller voice] Long ago the First Mage lost everyone he loved. So he began one great spell that would end death itself. " &
                       "[pause] [low voice] He died before he could say its last word. [low voice] The spell never stopped, and now the dead rise from their graves every night. " &
                       "[pause] [serious, warning] His three pupils closed his grave with three seals. They guard them still, afraid of what would come out. [serious, warning] Until somebody ends the spell, the sun will not rise. " &
                       "[pause] [soft, sad voice] She was his first pupil. [whisper] I only call them so that he is not alone, she whispers. [calm storyteller voice] Then she points north, where the snow never melts. " &
                       "[pause] [cold, tired voice] He froze a whole village so that nobody in it would ever grow old. The seals must hold, he says. [sad] He would not know us any more. " &
                       "[pause] [deep, firm voice] He made the seals with his own hammer. They break only in the deepest night. If you go down that far, finish what he began."
            Dim s2 = AudioStudio.Models().FirstOrDefault(Function(x) x.Id = "s2-pro")
            Dim talePieces = Voice.Chunks(SpeechText.Plain(tale), Voice.PieceSize(s2))
            Check(s2 IsNot Nothing AndAlso talePieces.Count = 1 AndAlso talePieces(0).Contains("[whisper] I only call them") AndAlso Voice.Chunks(tale).Count > 3,
                  "voice: S2 Pro reads a whole story with its [cues] in one go (others in short pieces)", $"{talePieces.Count} piece(s)")
            Check(Voice.ForVox("[whisper] Hello there.") = "(whisper)Hello there." AndAlso Voice.ForVox("[pause] [low voice] He died.") = "(low voice)He died." AndAlso
                  Voice.ForVox("(sad, slow)Already styled.") = "(sad, slow)Already styled." AndAlso Voice.ForVox("No cues.") = "No cues." AndAlso
                  Voice.ForVox("[ψιθυριστά] Καλημέρα σε όλους.") = "(ψιθυριστά)Καλημέρα σε όλους.",
                  "voice: VoxCPM2 gets the [cues] as a style in round brackets (never spoken aloud)")
            For Each tierName In {"8gb", "12gb", "16gb"}
                Dim root = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..")
                Dim own = JToken.Parse(File.ReadAllText(Path.Combine(root, "src", "LocalMind", "Resources", $"setup-{tierName}.json")))
                Dim pub = JToken.Parse(File.ReadAllText(Path.Combine(root, "setups", $"{tierName}.json")))
                Check(JToken.DeepEquals(own, pub), $"setups/{tierName}.json (downloaded by the app) is the same as the built-in setup")
            Next
            For Each setupName In {"setup-8gb.json", "setup-12gb.json", "setup-16gb.json"}
                Dim sj = JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "LocalMind", "Resources", setupName)))
                Check(sj("Items").Any(Function(x) x.Value(Of String)("Id") = "voxcpm2") AndAlso Not sj.ToString().Contains("""s2-pro""") AndAlso
                      sj("Profiles").Any(Function(x) x.Value(Of String)("Kind") = "voice" AndAlso x.Value(Of String)("Model") = "voxcpm2"),
                      $"{setupName}: VoxCPM2 is the recommended voice model")
            Next
            ' 🎵 / 🗣 modes (no chat model): the message split as written
            Dim sg1 = ChatAgent.SplitSongText("dark synthwave, female vocals" & vbLf & "[verse]" & vbLf & "Neon rain")
            Dim sg2 = ChatAgent.SplitSongText("epic orchestral, choir [chorus] Rise again")
            Dim sg3 = ChatAgent.SplitSongText("calm piano, rain sounds")
            Dim sg4 = ChatAgent.SplitSongText("στυλ: λαϊκό, μπουζούκι στίχοι: Σ' αγαπώ")
            Check(sg1.Style = "dark synthwave, female vocals" AndAlso sg1.Lyrics = "[verse]" & vbLf & "Neon rain" AndAlso sg2.Style = "epic orchestral, choir" AndAlso
                  sg2.Lyrics = "[chorus] Rise again" AndAlso sg3.Style = "calm piano, rain sounds" AndAlso sg3.Lyrics = "" AndAlso
                  sg4.Style = "λαϊκό, μπουζούκι" AndAlso sg4.Lyrics = "Σ' αγαπώ", "music mode: first line = style, the rest = lyrics (or before the first tag, or style: / lyrics:)")
            Dim sv1 = ChatAgent.SplitVoiceText("[woman] [whisper] Good night.")
            Check(sv1.VoiceName Is Nothing AndAlso sv1.Words = "[woman] [whisper] Good night." AndAlso ChatAgent.SplitVoiceText("@Nobody here hello").VoiceName Is Nothing,
                  "voice mode: the words spoken as written; @ only for a saved voice")
            ' 🧑 who speaks
            Check(Voice.IsVoiceCue("woman") AndAlso Voice.IsVoiceCue("old man") AndAlso Voice.IsVoiceCue("deep male voice") AndAlso Voice.IsVoiceCue("a young woman") AndAlso
                  Voice.IsVoiceCue("γυναίκα") AndAlso Not Voice.IsVoiceCue("whisper") AndAlso Not Voice.IsVoiceCue("sad, slow storyteller voice") AndAlso
                  Voice.SpeechCues.Where(Function(c) c.Group = "voice").All(Function(c) Voice.IsVoiceCue(c.Cue)) AndAlso
                  Voice.SpeechCues.Where(Function(c) c.Group <> "voice").All(Function(c) Not Voice.IsVoiceCue(c.Cue)),
                  "voice: [woman] / [old man] / [deep male voice] say who speaks; tones don't")
            Dim wParts = Voice.SplitByCues("[woman] [sad] I lost him. [whisper] He is gone.")
            Check(Voice.VoiceCueIn("[woman] [sad] I lost him.") = "woman" AndAlso wParts.Count = 2 AndAlso wParts(0).Style = "sad" AndAlso wParts(1).Style = "whisper" AndAlso
                  Not Voice.HasMidCues("[woman] [sad] Just one tone.") AndAlso Voice.ForVox("[old man] Hello.") = "(old man)Hello." AndAlso
                  VideoMaker.VoiceDescription("woman") = "woman, a clear, natural voice, calm and steady, normal speaking volume",
                  "voice: [woman] picks the voice of the new voice, not the tone of a part")
            Check(ChatAgent.SpeakerAsked("say in a woman's voice: good morning") = "woman" AndAlso ChatAgent.SpeakerAsked("read this aloud in an old man's voice: hello") = "old man" AndAlso
                  ChatAgent.SpeakerAsked("say it in a deep male voice: you shall not pass") = "deep male voice" AndAlso ChatAgent.SpeakerAsked("a little girl says: hi") = "little girl" AndAlso
                  ChatAgent.SpeakerAsked("πες με γυναικεία φωνή: Καλημέρα") = "woman" AndAlso ChatAgent.SpeakerAsked("πες με φωνή: ένας άντρας λέει") = "" AndAlso
                  ChatAgent.SpeakerAsked("say this: the woman left") = "", "voice: who speaks, asked in words (English and Greek)")
            Dim taleParts = Voice.SplitByCues(SpeechText.Plain(tale))
            Check(taleParts.Count = 9 AndAlso taleParts(0).Style = "sad, slow storyteller voice" AndAlso taleParts(0).PauseBefore = 0 AndAlso
                  taleParts(1).Style = "low voice" AndAlso Math.Abs(taleParts(1).PauseBefore - 0.7) < 0.01 AndAlso taleParts(1).Text.EndsWith("from their graves every night.") AndAlso
                  taleParts(3).Style = "soft, sad voice" AndAlso taleParts(4).Style = "whisper" AndAlso taleParts(4).PauseBefore = 0 AndAlso
                  taleParts(4).Text.StartsWith("I only call them") AndAlso taleParts(7).Style = "sad" AndAlso taleParts(8).Style = "deep, firm voice" AndAlso Voice.HasMidCues(tale) AndAlso
                  Not Voice.HasMidCues("[whisper] Only one cue, at the start. Still one tone.") AndAlso Not Voice.HasMidCues("No cues at all."),
                  "voice: a story split at its [cues] — a tone per part, [pause] as silence, a repeated cue goes on",
                  String.Join(" | ", taleParts.Select(Function(x) $"{x.Style}/{x.PauseBefore}")))
            Check(Voice.WithoutCues("[pause] [low voice] He died before he could say its last word.") = "He died before he could say its last word.",
                  "voice: a voice sample's words without the [cues]")
            ' 🎤 lip sync
            Check(MusicVideo.WantsLipSync("make a music video, she sings the song") AndAlso MusicVideo.WantsLipSync("music video with lip sync") AndAlso
                  MusicVideo.WantsLipSync("φτιάξε μουσικό βίντεο, η κοπέλα να τραγουδάει") AndAlso Not MusicVideo.WantsLipSync("make a music video, they dance on the beach") AndAlso
                  Not MusicVideo.WantsLipSync("make a music video for this song"), "music video: lip sync asked for (sings / lip sync / τραγουδάει), not for dancing")
            Check(MusicVideo.StorySystemPrompt(10, 1, True).Contains("""sings"":true") AndAlso MusicVideo.StorySystemPrompt(10, 1, True).Contains("""sings"":false,") AndAlso
                  Not MusicVideo.StorySystemPrompt(10, 1).Contains("sings"""), "music video: the story marks the sung scenes only when lip sync is asked for")
            Dim singRaw = "{""title"":""T"",""style"":""s"",""scenes"":[{""n"":1,""pictures"":[1],""sings"":true,""prompt"":""a""},{""n"":2,""pictures"":[1],""sings"":false,""prompt"":""b""}]}"
            Dim singSt = MusicVideo.ParseStory(singRaw, few, 1)
            Dim singCut = MusicVideo.ParseStory("{""scenes"":[{""n"":1,""pictures"":[1],""sings"":true,""prompt"":""a""},{""n"":2,""pictures"":[1],""prompt"":""b", few, 1)
            Check(singSt.Scenes(0).Sings AndAlso Not singSt.Scenes(1).Sings AndAlso singCut.Scenes(0).Sings AndAlso Not singCut.Scenes(1).Sings,
                  "music video: the sung scenes read from the story (also when cut off)")
            Dim sungStory As New MusicVideo.Story()
            For k = 1 To 6
                sungStory.Scenes.Add(New MusicVideo.Scene With {.Index = k, .Start = (k - 1) * 7, .Length = If(k = 6, 1.5, 7), .Words = If(k = 4, "", "la la"), .Pictures = If(k = 5, New List(Of Integer)(), New List(Of Integer) From {1})})
            Next
            MusicVideo.PickSung(sungStory)
            Check(String.Join("", sungStory.Scenes.Select(Function(x) If(x.Sings, "1", "0"))) = "110000",
                  "music video: unmarked story: scenes with words and a picture are sung, at most two in a row, never too short", String.Join("", sungStory.Scenes.Select(Function(x) If(x.Sings, "1", "0"))))
            Check(MusicVideo.SingFrames(7.0, 24) = 169 AndAlso MusicVideo.SingFrames(30, 24) = 361 AndAlso MusicVideo.CanSing(New MusicVideo.Scene With {.Length = 7, .Pictures = New List(Of Integer) From {1}}) AndAlso
                  Not MusicVideo.CanSing(New MusicVideo.Scene With {.Length = 16, .Pictures = New List(Of Integer) From {1}}), "music video: a sung scene is made at its full length (at most 15 s)")
            Dim singP = MusicVideo.SingPrompt("She stands by the sea at night, slow push-in.", "cinematic", {"a woman with short brown hair"})
            Check(singP.StartsWith("<Subject 1> is a woman with short brown hair, whose face, hair, body and clothes come from <Picture 1>. <Audio 1> is the isolated lead vocal") AndAlso
                  singP.Contains("[reference generation] She stands by the sea at night, slow push-in. <Subject 1> sings the vocals of <Audio 1>") AndAlso
                  singP.Contains("<Subject 1>: fully_preserved from <Picture 1>.") AndAlso singP.EndsWith("<Audio 1>: fully_copy — <Audio 1> is reused 1:1 as the target video's complete audio."),
                  "music video: the lip sync prompt (<Audio 1> sung, fully copied)", singP)
            ' 🎤 the voice taken out: the transform, the pieces put back together, the spectrum the network reads
            Dim vRnd As New Random(7)
            Dim odd As New OddFft(15, 512)
            Dim fr(odd.Size - 1) As Single, fi(odd.Size - 1) As Single
            For k = 0 To odd.Size - 1 : fr(k) = CSng(vRnd.NextDouble() - 0.5) : fi(k) = CSng(vRnd.NextDouble() - 0.5) : Next
            Dim fr0 = CType(fr.Clone(), Single()), fi0 = CType(fi.Clone(), Single())
            Dim small As New OddFft(3, 4)
            Dim sr = New Single() {1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12}, si(11) As Single
            small.Forward(sr, si)
            Dim dftOk = True
            For k = 0 To 11
                Dim er = 0.0, ei = 0.0
                For j = 0 To 11
                    er += (j + 1) * Math.Cos(2 * Math.PI * j * k / 12) : ei -= (j + 1) * Math.Sin(2 * Math.PI * j * k / 12)
                Next
                If Math.Abs(er - sr(k)) > 0.001 OrElse Math.Abs(ei - si(k)) > 0.001 Then dftOk = False
            Next
            odd.Forward(fr, fi) : odd.Inverse(fr, fi)
            Dim fftErr = Enumerable.Range(0, odd.Size).Max(Function(k) Math.Max(Math.Abs(fr(k) - fr0(k)), Math.Abs(fi(k) - fi0(k))))
            Check(dftOk AndAlso fftErr < 0.0001, "voice: the 15 × 512 transform (matches the plain sum, and comes back)", $"{fftErr:E1}")
            Dim songL(700000 - 1) As Single, songR(700000 - 1) As Single
            For k = 0 To songL.Length - 1 : songL(k) = CSng(Math.Sin(k * 0.031)) : songR(k) = CSng(Math.Cos(k * 0.017) * 0.5) : Next
            Dim pieces = 0
            Dim back = VocalSplitter.Split(songL, songR, Function(l, r)
                                                             pieces += 1
                                                             Return {CType(l.Clone(), Single()), CType(r.Clone(), Single())}
                                                         End Function, Nothing, Threading.CancellationToken.None)
            Dim joinErr = Enumerable.Range(0, songL.Length).Max(Function(k) Math.Max(Math.Abs(back.Left(k) - songL(k)), Math.Abs(back.Right(k) - songR(k))))
            Check(pieces = 3 AndAlso joinErr < 0.0001, "voice: the song cut into overlapping pieces and put back together exactly", $"{pieces} pieces, {joinErr:E1}")
            Dim cl(VocalSplitter.Chunk - 1) As Single, cr(VocalSplitter.Chunk - 1) As Single
            For k = 0 To cl.Length - 1 : cl(k) = CSng(Math.Sin(2 * Math.PI * 440 * k / 44100.0)) : cr(k) = CSng(0.3 * Math.Sin(2 * Math.PI * 1000 * k / 44100.0)) : Next
            Dim hn = VocalSplitter.Hann(odd.Size)
            Dim spec = VocalSplitter.FromSpectrum(VocalSplitter.ToSpectrum(cl, cr, odd, hn), cl.Length, odd, hn)
            Dim specErr = Enumerable.Range(20000, 200000).Max(Function(k) Math.Max(Math.Abs(spec(0)(k) / 1.009F - cl(k)), Math.Abs(spec(1)(k) / 1.009F - cr(k))))
            Check(specErr < 0.002, "voice: a piece of song to the network's spectrum and back (left and right kept apart)", $"{specErr:E1}")
            Check(Math.Abs(MusicVideo.ClipSeconds(56, 24, 7.0) - 2.333) < 0.01 AndAlso Math.Abs(MusicVideo.ClipSeconds(56, 24, 2.0) - 2.0) < 0.01 AndAlso
                  MusicVideo.ClipSeconds(0, 24, 5.0) = 5.0, "music video: a clip's length is its frames, not its sound track")
            Check(MusicVideo.StorySystemPrompt(30, 1).Contains("not always where the picture was taken") AndAlso
                  MusicVideo.ReferencePrompt("walks on the beach", "cinematic", {"a woman"}).Contains("not the background of the pictures"),
                  "music video: a hero's photo gives the look, the scenes go to other places")
            Dim junk = MusicVideo.ParseStory("sorry, I can't", few, 0)
            Check(junk.Scenes.Count = 4 AndAlso junk.Scenes.All(Function(x) x.Prompt.Length > 10) AndAlso junk.Style.Length > 0, "music video: no story written: plain scenes")
            Check(MusicVideo.StorySystemPrompt(30, 3).Contains("exactly 30 scenes") AndAlso MusicVideo.StorySystemPrompt(30, 3).Contains("3 pictures") AndAlso
                  MusicVideo.StoryUserPrompt("in anime style", longSong, slots, {"a woman with red hair"}).Contains("Picture 1: a woman with red hair"), "music video: the story prompt")
            ' the clips fitted to the scenes and put under the song (real ffmpeg)
            Dim ffm = Environment.GetEnvironmentVariable("LM_FFMPEG")
            If Not String.IsNullOrEmpty(ffm) AndAlso File.Exists(ffm) Then
                Dim mvDir = Path.Combine(Path.GetTempPath(), "lm-mv-test")
                Directory.CreateDirectory(mvDir)
                Dim ff = Function(fa As String) As Integer
                             Using p = Process.Start(New ProcessStartInfo(ffm, fa) With {.UseShellExecute = False, .RedirectStandardError = True, .CreateNoWindow = True})
                                 p.StandardError.ReadToEnd()
                                 p.WaitForExit()
                                 Return p.ExitCode
                             End Using
                         End Function
                Dim dur = Function(f As String) As Double
                              Using p = Process.Start(New ProcessStartInfo("ffprobe", $"-v error -show_entries format=duration -of csv=p=0 ""{f}""") With {.UseShellExecute = False, .RedirectStandardOutput = True})
                                  Dim o = p.StandardOutput.ReadToEnd()
                                  p.WaitForExit()
                                  Dim d As Double
                                  Double.TryParse(o.Trim(), Globalization.NumberStyles.Float, Globalization.CultureInfo.InvariantCulture, d)
                                  Return d
                              End Using
                          End Function
                Dim clip = Path.Combine(mvDir, "clip.webm"), song = Path.Combine(mvDir, "song.mp3"), still = Path.Combine(mvDir, "still.png")
                ff($"-hide_banner -loglevel error -y -f lavfi -i testsrc=size=832x480:rate=16 -t 5.06 -c:v libvpx-vp9 -b:v 1M ""{clip}""")
                ff($"-hide_banner -loglevel error -y -f lavfi -i sine=frequency=440:duration=20 ""{song}""")
                ff($"-hide_banner -loglevel error -y -f lavfi -i testsrc=size=640x640 -frames:v 1 ""{still}""")
                Dim segs As New List(Of String)()
                Dim want = {3.5, 7.2, 6.1, 3.2}
                Dim got As New List(Of Double)()
                For i = 0 To want.Length - 1
                    Dim seg = Path.Combine(mvDir, $"seg{i}.mp4")
                    Dim code = If(i = 3, ff(MusicVideo.StillArgs(still, want(i), 480, 832, seg)), ff(MusicVideo.FitArgs(clip, 5.06, want(i), 480, 832, seg)))
                    got.Add(If(code = 0, dur(seg), -1))
                    segs.Add(seg)
                Next
                Check(got.Zip(want, Function(g, w) Math.Abs(g - w) < 0.1).All(Function(x) x), "music video: clips cut, slowed, played back and forth, a still — each lasts its scene (upright 480×832)",
                      String.Join(" ", got.Select(Function(g) g.ToString("0.00"))))
                Dim list = Path.Combine(mvDir, "list.txt")
                File.WriteAllLines(list, segs.Select(Function(x) "file '" & x.Replace("'", "'\''") & "'"))
                Dim joinedMv = Path.Combine(mvDir, "joined.mp4"), finalMv = Path.Combine(mvDir, "final.mp4")
                ff($"-hide_banner -loglevel error -y -f concat -safe 0 -i ""{list}"" -c copy ""{joinedMv}""")
                Dim totalMv = want.Sum()
                Dim mc = ff(MusicVideo.MuxArgs(joinedMv, song, totalMv, finalMv))
                Check(mc = 0 AndAlso Math.Abs(dur(finalMv) - totalMv) < 0.2, "music video: the clips joined with the song under them", $"exit {mc}, {dur(finalMv):0.00} s of {totalMv:0.00}")
                ' a short MiniMax-like clip (56 frames at 24 fps) whose sound runs far longer than its picture
                Dim h3 = Path.Combine(mvDir, "h3.webm"), h3seg = Path.Combine(mvDir, "h3seg.mp4")
                ff($"-hide_banner -loglevel error -y -f lavfi -i testsrc=size=864x480:rate=24 -frames:v 56 -c:v libvpx-vp9 -b:v 1M ""{h3}.v.webm""")
                ff($"-hide_banner -loglevel error -y -i ""{h3}.v.webm"" -f lavfi -i sine=frequency=300:duration=7 -c:v copy -c:a libopus ""{h3}""")
                Dim h3secs = MusicVideo.ClipSeconds(56, 24, dur(h3))
                Dim hc = ff(MusicVideo.FitArgs(h3, h3secs, 7.0, 864, 480, h3seg))
                Check(Math.Abs(h3secs - 56 / 24.0) < 0.01 AndAlso hc = 0 AndAlso Math.Abs(dur(h3seg) - 7.0) < 0.1,
                      "music video: a 2.3 s clip with a longer sound track still fills its 7 s scene", $"clip {h3secs:0.00} s, file {dur(h3):0.00} s, scene {dur(h3seg):0.00} s")
                Dim padMv = Path.Combine(mvDir, "padded.mp4")
                Dim pc = ff(MusicVideo.PadArgs(h3seg, 3.0, padMv))
                Check(pc = 0 AndAlso Math.Abs(dur(padMv) - 10.0) < 0.15, "music video: a video short of its song is held on its last picture to the end", $"{dur(padMv):0.00} s")
                ' the voice written as a WAV, and a scene's part of it cut out as the video model reads it
                Dim vw = Path.Combine(mvDir, "voice.wav"), vs = Path.Combine(mvDir, "voice-slice.wav")
                Dim tone(44100 * 10 - 1) As Single
                For k = 0 To tone.Length - 1 : tone(k) = CSng(0.4 * Math.Sin(2 * Math.PI * 330 * k / 44100.0)) : Next
                VocalSplitter.WriteWav(vw, tone, tone, 44100)
                Dim vc = ff(MusicVideo.VoiceSliceArgs(vw, 2.5, 7.0, vs))
                Check(Math.Abs(dur(vw) - 10.0) < 0.05 AndAlso vc = 0 AndAlso Math.Abs(dur(vs) - 7.0) < 0.05,
                      "voice: written as a WAV, a scene's 7 s cut out at 32 kHz", $"{dur(vw):0.00} s, slice {dur(vs):0.00} s")
                ' a quiet voice clip brought to normal speech loudness
                Dim quiet = Path.Combine(mvDir, "quiet.wav"), loud = Path.Combine(mvDir, "loud.wav")
                Dim qt(48000 * 6 - 1) As Single
                For k = 0 To qt.Length - 1 : qt(k) = CSng(0.01 * Math.Sin(2 * Math.PI * 220 * k / 48000.0) * (1 + Math.Sin(k / 9000.0))) : Next
                VocalSplitter.WriteWav(quiet, qt, qt, 48000)
                Dim lc = ff(VideoMaker.LoudnessArgs(quiet, loud))
                Check(lc = 0 AndAlso File.Exists(loud) AndAlso Math.Abs(dur(loud) - 6.0) < 0.1, "voice: a quiet clip evened out to speech loudness", $"{dur(loud):0.00} s")
                Dim raw = Path.Combine(mvDir, "song.raw")
                ff(MusicVideo.PcmArgs(song, raw))
                Check(Math.Abs(MusicVideo.ReadPcm(raw).Length / 11025.0 - 20) < 0.1, "music video: the song read as samples for the beat")
            Else
                Console.WriteLine("  (music video ffmpeg test skipped: set LM_FFMPEG)")
            End If

            Dim sdDir = Environment.GetEnvironmentVariable("LM_SEED"), sdExe = Environment.GetEnvironmentVariable("LM_SDCLI")
            If Not String.IsNullOrEmpty(sdDir) AndAlso File.Exists(Path.Combine(sdDir, "dit3b.safetensors")) AndAlso File.Exists(sdExe) Then
                Dim swsd = Diagnostics.Stopwatch.StartNew()
                Dim sOut = Path.Combine(sdDir, "out.png")
                If File.Exists(sOut) Then File.Delete(sOut)
                Await SeedTools.RunAsync(sdExe, False, 0, Path.Combine(sdDir, "dit3b.safetensors"), Path.Combine(sdDir, "vae.safetensors"),
                                         {(Path.Combine(sdDir, "in.png"), sOut)}.ToList(), sdDir, Nothing, CancellationToken.None)
                Check(File.Exists(sOut) AndAlso New FileInfo(sOut).Length > 10000, $"SeedVR2 3B: a picture cleaned by the engine ({swsd.Elapsed.TotalSeconds:0} s)")
            Else
                Console.WriteLine("  (SeedVR2 engine test skipped: set LM_SEED and LM_SDCLI)")
            End If

            ' 🔍 the vision model itself, as LocalMind runs it (LM_MTMD = llama-mtmd-cli; LM_ZOOM with the Qwen2.5-VL files and cats-seen.png)
            Dim mtmd = Environment.GetEnvironmentVariable("LM_MTMD")
            If Not String.IsNullOrEmpty(mtmd) AndAlso File.Exists(mtmd) AndAlso Not String.IsNullOrEmpty(zDir) AndAlso File.Exists(Path.Combine(zDir, "cats-seen.png")) Then
                Dim swv = Diagnostics.Stopwatch.StartNew()
                Dim reply = Await VisionLocator.AskAsync(mtmd, Path.Combine(zDir, "qwen-vl-7b-q4km.gguf"), Path.Combine(zDir, "mmproj-f16.gguf"), Path.Combine(zDir, "cats-seen.png"),
                                                         ZoomTools.LocatePrompt("ζούμαρε τη γάτα στα δεξιά"), CancellationToken.None, 0)
                Dim catR = ZoomTools.ParseBoxes(reply, New Drawing.Size(616, 476), New Drawing.Size(640, 480))
                ' (the right cat: roughly x 330–640, y 20–370 in the photo)
                Dim want As Drawing.Rectangle = Drawing.Rectangle.FromLTRB(330, 20, 640, 370)
                Check(catR.Count >= 1 AndAlso ZoomTools.Overlap(catR(0).Box, want) > 0.75 AndAlso catR(0).Box.Left > 250,
                      $"vision model: finds 'the cat on the right' from Greek words ({swv.Elapsed.TotalSeconds:0} s)", reply.Trim())
            Else
                Console.WriteLine("  (vision model test skipped: set LM_MTMD and LM_ZOOM)")
            End If

            ' 📝 every result in the chat (picture, video, sound) has a Prompt button
            For Each link In {"![x](https://outputs.localmind/a.png)", "[v](https://outputs.localmind/b.mp4)", "[s](https://outputs.localmind/c.wav)"}
                Dim h = MarkdownRenderer.ToHtml(link)
                Check(h.Contains("action.localmind/prompt?f="), "prompt button under " & link)
            Next
            ' 🔧 engine release notes and what changed between two versions
            Dim sdLine As New EngineChanges.EngineLine With {.Name = "Pictures & video (stable-diffusion.cpp)", .Version = "sd-master-1226-8dfbec8-r8  ✓", .OldVersion = "sd-master-1158-b3319c0"}
            Check(EngineChanges.PageUrl(sdLine) = "https://github.com/leejet/stable-diffusion.cpp/compare/b3319c0...8dfbec8", "engine: what changed link", EngineChanges.PageUrl(sdLine))
            Check(EngineChanges.PageUrl(New EngineChanges.EngineLine With {.Name = "Chat (llama.cpp) · cuda13", .Version = "b13171  ✓"}) = "https://github.com/ggml-org/llama.cpp/releases/tag/b13171", "engine: release notes link")
            Dim sdChanges = EngineChanges.ChangesAsync(sdLine, 5, CancellationToken.None).GetAwaiter().GetResult()
            ' (GitHub's API may be closed to this test machine: only reported)
            Console.WriteLine("  INFO engine changes read from GitHub: " & If(sdChanges.Count = 0, "(none — API not reachable here?)", String.Join(" | ", sdChanges)))
            ' 🔄 model updates: a Hugging Face file recorded from its address; a changed copy is found, the same one isn't
            Console.WriteLine("== Model updates")
            Dim oldModels = AppCore.Settings.ModelsFolder
            Dim tmpModels = Path.Combine(Path.GetTempPath(), "lm-models-" & Guid.NewGuid().ToString("N"))
            Try
                AppCore.Settings.ModelsFolder = tmpModels
                Dim repo = "OliviaRossi/Minimax-h3_Singularity-x-10Eros-Max_PRISM"
                Dim url = $"https://huggingface.co/{repo}/resolve/main/README.md"
                Dim real = Path.Combine(tmpModels, "Images", "a", "README.md")
                Dim stale = Path.Combine(tmpModels, "Images", "b", "README.md")
                Directory.CreateDirectory(Path.GetDirectoryName(real))
                Directory.CreateDirectory(Path.GetDirectoryName(stale))
                Using hc As New Net.Http.HttpClient()
                    File.WriteAllBytes(real, hc.GetByteArrayAsync(url).GetAwaiter().GetResult())
                End Using
                File.WriteAllText(stale, "an older README")
                ModelFiles.RecordDownload(url, real)
                ModelFiles.RecordDownload(url, stale)
                Dim e = ModelFiles.AllEntries().FirstOrDefault(Function(kv) kv.Key.EndsWith(Path.Combine("a", "README.md"))).Value
                Check(e IsNot Nothing AndAlso e.Source = "huggingface" AndAlso e.Repo = repo AndAlso e.RepoPath = "README.md", "a download is recorded from its address", If(e Is Nothing, "none", e.Repo & " " & e.RepoPath))
                Dim found = ModelFiles.CheckAsync(Nothing, CancellationToken.None).GetAwaiter().GetResult()
                Check(found.Count = 1 AndAlso found(0).RelPath.EndsWith(Path.Combine("b", "README.md")) AndAlso found(0).Kind = "replaced",
                      "the changed copy is offered as an update, the same one isn't", String.Join(", ", found.Select(Function(u) u.RelPath)))
                Dim e2 = ModelFiles.AllEntries().First(Function(kv) kv.Key.EndsWith(Path.Combine("a", "README.md"))).Value
                Check(Not String.IsNullOrEmpty(e2.Sha256), "the fingerprint of the same file is noted", e2.Sha256)
                ' updating it: the new content is downloaded, checked and put in place
                Dim line = ModelFiles.ApplyAsync(found(0), Nothing, CancellationToken.None).GetAwaiter().GetResult()
                Check(File.ReadAllBytes(stale).SequenceEqual(File.ReadAllBytes(real)) AndAlso Not File.Exists(stale & ".update"), "an update replaces the file", line)
                Dim afterUpdate = ModelFiles.CheckAsync(Nothing, CancellationToken.None).GetAwaiter().GetResult()
                Check(afterUpdate.Count = 0, "after updating, nothing is offered", afterUpdate.Count.ToString())
                File.WriteAllText(stale, "an older README again")
                ModelFiles.RecordDownload(url, stale)
                found = ModelFiles.CheckAsync(Nothing, CancellationToken.None).GetAwaiter().GetResult()
                ModelFiles.SkipUpdate(found(0))
                Dim again = ModelFiles.CheckAsync(Nothing, CancellationToken.None).GetAwaiter().GetResult()
                Check(again.Count = 0, "a skipped update isn't offered again", again.Count.ToString())
                File.Delete(stale)
                ModelFiles.ApplyPendingAndTidy()
                Check(Not ModelFiles.AllEntries().Any(Function(kv) kv.Key.EndsWith(Path.Combine("b", "README.md"))), "a deleted file's entry is dropped")
                For Each kv In ModelFiles.AllEntries()
                    ModelFiles.ForgetFile(ModelFiles.FileOf(kv.Key))
                Next
            Finally
                AppCore.Settings.ModelsFolder = oldModels
                Try : Directory.Delete(tmpModels, True) : Catch : End Try
            End Try
            ' the prompt in MiniMax H3's reference format: each line with its speaker and voice
            Dim subj As New List(Of ChatAgent.RefSubject) From {
                New ChatAgent.RefSubject With {.Name = "Homelander", .Picture = 1}, New ChatAgent.RefSubject With {.Name = "Peter", .Picture = 2}}
            Dim rp = ChatAgent.ReferencePrompt("Wide aerial cinematic shot of Athens, Greece. @Peter and @Homelander  fly toward each other at supersonic speed. They collide violently. " &
                                               "@Homelander says ""Your time has come"" and @Peter responds ""Nopeee""", subj,
                                               New List(Of (Who As String, Audio As Integer)) From {("Homelander", 1), ("Peter", 2)}, False)
            Console.WriteLine("    " & rp)
            Check(rp.Contains("<Subject 1> (S1) says: <d>[English] Your time has come.</d>") AndAlso rp.Contains("<Subject 2> (S2) responds: <d>[English] Nopeee.</d>") AndAlso
                  rp.Contains("<Audio 1> is the voice-timbre reference for <Subject 1> (S1).") AndAlso rp.Contains("<Audio 2> is the voice-timbre reference for <Subject 2> (S2).") AndAlso
                  rp.Contains("<Subject 2> and <Subject 1>  fly") AndAlso Not rp.Contains("@"), "two speakers: each line with its own voice")
            Dim rg = ChatAgent.ReferencePrompt("Η @Άννα λέει: «Καλημέρα σε όλους»", New List(Of ChatAgent.RefSubject) From {New ChatAgent.RefSubject With {.Name = "Άννα", .Picture = 1}},
                                               New List(Of (Who As String, Audio As Integer)) From {("Άννα", 1)}, False)
            Console.WriteLine("    " & rg)
            Check(rg.Contains("<Subject 1> (S1) λέει: <d>[Greek] Καλημέρα σε όλους.</d>") OrElse rg.Contains("<d>[Greek] Καλημέρα σε όλους.</d>"), "a Greek line is tagged [Greek]")
        End If

        If only = "all" OrElse only = "unit" OrElse only = "prompts" Then
            ' 🔍 (Windows) the zoom's picture work: cut, resize, mark the areas, blend a repaired square back in
            If OperatingSystem.IsWindows() Then
                Console.WriteLine("== Zoom: picture files (Windows)")
                Dim zt = Path.Combine(Path.GetTempPath(), "lm-zoom-win-" & Guid.NewGuid().ToString("N"))
                Directory.CreateDirectory(zt)
                Try
                    ' 400×300: grey, a red square at (100,80)–(180,160)
                    Dim src = Path.Combine(zt, "src.png")
                    Using bmp As New Drawing.Bitmap(400, 300)
                        Using g = Drawing.Graphics.FromImage(bmp)
                            g.Clear(Drawing.Color.Gray)
                            g.FillRectangle(Drawing.Brushes.Red, 100, 80, 80, 80)
                        End Using
                        bmp.Save(src, Drawing.Imaging.ImageFormat.Png)
                    End Using
                    Check(ImageTools.SizeOf(src) = New Drawing.Size(400, 300), "zoom: picture size read")
                    Dim cut = Path.Combine(zt, "cut.png")
                    ImageTools.CropTo(src, New Drawing.Rectangle(100, 80, 80, 80), cut)
                    Using b = New Drawing.Bitmap(cut)
                        Check(b.Width = 80 AndAlso b.Height = 80 AndAlso b.GetPixel(40, 40).R > 200 AndAlso b.GetPixel(40, 40).G < 50, "zoom: the part cut out", $"{b.Width}×{b.Height} {b.GetPixel(40, 40)}")
                    End Using
                    Dim big = Path.Combine(zt, "big.png")
                    ImageTools.SaveResized(cut, 320, 320, big)
                    Check(ImageTools.SizeOf(big) = New Drawing.Size(320, 320), "zoom: resized exactly")
                    Dim marked = Path.Combine(zt, "marked.png")
                    ImageTools.DrawAreas(src, New List(Of Drawing.Rectangle) From {New Drawing.Rectangle(100, 80, 80, 80), New Drawing.Rectangle(250, 150, 100, 100)}, marked)
                    Using b = New Drawing.Bitmap(marked)
                        Dim edge = b.GetPixel(100, 120)
                        Check(b.Width = 400 AndAlso edge.R > 200 AndAlso edge.G > 150 AndAlso edge.B < 100, "zoom: the areas marked in yellow", edge.ToString())
                    End Using
                    ' a white square blended over the middle: white in the centre, the edge unchanged (soft oval)
                    Dim white = Path.Combine(zt, "white.png")
                    Using bmp As New Drawing.Bitmap(512, 512)
                        Using g = Drawing.Graphics.FromImage(bmp)
                            g.Clear(Drawing.Color.White)
                        End Using
                        bmp.Save(white, Drawing.Imaging.ImageFormat.Png)
                    End Using
                    Dim blended = Path.Combine(zt, "blended.png")
                    ImageTools.BlendPatches(src, New List(Of (File As String, Area As Drawing.Rectangle)) From {(white, New Drawing.Rectangle(200, 100, 100, 100))}, blended)
                    Using b = New Drawing.Bitmap(blended)
                        Dim mid = b.GetPixel(250, 150), corner = b.GetPixel(201, 101), outside = b.GetPixel(190, 150)
                        Check(mid.R > 245 AndAlso mid.G > 245 AndAlso corner.R < 140 AndAlso outside.R < 140, "zoom: a repaired face blends in (no seam at its edge)", $"{mid} {corner} {outside}")
                    End Using
                    ' a model's -1…1 output saved as a picture
                    Dim tens(3 * 4 * 4 - 1) As Single
                    For i = 0 To 15 : tens(i) = 1.0F : tens(16 + i) = -1.0F : tens(32 + i) = 0.0F : Next
                    Dim fromT = Path.Combine(zt, "t.png")
                    ImageTools.SaveFromTensor(tens, 4, 4, fromT)
                    Using b = New Drawing.Bitmap(fromT)
                        Dim c = b.GetPixel(1, 1)
                        Check(c.R = 255 AndAlso c.G = 0 AndAlso (c.B = 127 OrElse c.B = 128), "zoom: model output (−1…1) to colours", c.ToString())
                    End Using
                Finally
                    Try : Directory.Delete(zt, True) : Catch : End Try
                End Try
            End If

            ' 🖼🖼 (Windows: the picture files themselves) a phone photo stored sideways stands up; the background of a real
            ' photo is removed end to end (picture → model → see-through PNG)
            If OperatingSystem.IsWindows() Then
                Console.WriteLine("== Many pictures: picture files (Windows)")
                Dim wt = Path.Combine(Path.GetTempPath(), "lm-batch-win-" & Guid.NewGuid().ToString("N"))
                Directory.CreateDirectory(wt)
                Try
                    ' 40×20, red top-left corner, saved with "turn 90° right" (EXIF orientation 6)
                    Dim side = Path.Combine(wt, "side.jpg")
                    Using bmp As New Drawing.Bitmap(40, 20)
                        Using g = Drawing.Graphics.FromImage(bmp)
                            g.Clear(Drawing.Color.White)
                            g.FillRectangle(Drawing.Brushes.Red, 0, 0, 8, 8)
                        End Using
                        Dim pi = CType(Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(GetType(Drawing.Imaging.PropertyItem)), Drawing.Imaging.PropertyItem)
                        pi.Id = &H112 : pi.Type = 3 : pi.Len = 2 : pi.Value = {6, 0}
                        bmp.SetPropertyItem(pi)
                        bmp.Save(side, Drawing.Imaging.ImageFormat.Jpeg)
                    End Using
                    Dim up = ImageTools.UprightCopy(side, wt)
                    Using b = New Drawing.Bitmap(up)
                        Dim corner = b.GetPixel(b.Width - 3, 2)
                        Check(b.Width = 20 AndAlso b.Height = 40 AndAlso corner.R > 200 AndAlso corner.G < 80, "a sideways phone photo stands up (red corner now top-right)",
                              $"{b.Width}×{b.Height} {corner}")
                    End Using
                    Dim plain = Path.Combine(wt, "plain.png")
                    Using bmp As New Drawing.Bitmap(10, 10)
                        bmp.Save(plain, Drawing.Imaging.ImageFormat.Png)
                    End Using
                    Check(ImageTools.UprightCopy(plain, wt) = plain, "a picture that stands already is used as it is")

                    ' the lite model (190 MB) and a real photo; skipped when they can't be downloaded
                    Dim model = Path.Combine(wt, "lite.onnx"), photo = Path.Combine(wt, "cats.jpg")
                    Dim got = False
                    Try
                        Using http As New HttpClient() With {.Timeout = TimeSpan.FromMinutes(5)}
                            File.WriteAllBytes(model, Await http.GetByteArrayAsync("https://huggingface.co/studioludens/birefnet-lite-512/resolve/main/onnx/model.onnx"))
                            File.WriteAllBytes(photo, Await http.GetByteArrayAsync("https://huggingface.co/datasets/Xenova/transformers.js-docs/resolve/main/cats.jpg"))
                        End Using
                        got = True
                    Catch ex As Exception
                        Console.WriteLine("  (background test skipped: download failed: " & ex.Message & ")")
                    End Try
                    If got Then
                        Dim cut = Path.Combine(wt, "cats-cutout.png")
                        Dim sw3 = Diagnostics.Stopwatch.StartNew()
                        Await OnnxTools.RemoveBackgroundAsync(model, photo, cut)
                        Dim t1 = sw3.Elapsed.TotalSeconds
                        ' (the second picture uses the model already loaded)
                        Dim cut2 = Path.Combine(wt, "cats-cutout2.png")
                        sw3.Restart()
                        Await OnnxTools.RemoveBackgroundAsync(model, photo, cut2)
                        Dim t2 = sw3.Elapsed.TotalSeconds
                        OnnxTools.ReleaseModels()
                        Using b = New Drawing.Bitmap(cut)
                            Dim kept = 0
                            For y = 0 To b.Height - 1 Step 4
                                For x = 0 To b.Width - 1 Step 4
                                    If b.GetPixel(x, y).A > 128 Then kept += 1
                                Next
                            Next
                            Dim share = kept / CDbl(((b.Width + 3) \ 4) * ((b.Height + 3) \ 4))
                            Check(b.Width = 640 AndAlso b.Height = 480 AndAlso b.PixelFormat = Drawing.Imaging.PixelFormat.Format32bppArgb, "cutout: same size, with see-through", $"{b.Width}×{b.Height} {b.PixelFormat}")
                            Check(b.GetPixel(2, 2).A < 40 AndAlso share > 0.2 AndAlso share < 0.6, $"cutout: background gone, cats kept ({share:P0} kept, {t1:0.0} s then {t2:0.0} s)", $"corner alpha {b.GetPixel(2, 2).A}")
                        End Using
                        Check(File.ReadAllBytes(cut).Length = File.ReadAllBytes(cut2).Length, "cutout: the kept model gives the same result")
                    End If
                Finally
                    OnnxTools.ReleaseModels()
                    Try : Directory.Delete(wt, True) : Catch : End Try
                End Try
            End If

        End If

        If only = "all" OrElse only = "unit" OrElse only = "prompts" Then
            ' 🪜 tests/prompts.json: real messages and the steps they must give (checked by every build)
            Console.WriteLine("== Reading the steps of real messages (tests/prompts.json)")
            Dim names = New Dictionary(Of String, String) From {
                {"picture", "generate_image"}, {"video", "generate_video"}, {"longer-video", "extend_video"},
                {"song", "make_song"}, {"voice", "clone_voice"}}
            Dim offeredAll As New JArray()
            For Each n In names.Values
                offeredAll.Add(New JObject From {{"function", New JObject From {{"name", n}}}})
            Next
            Dim pf = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "prompts.json"))
            Dim cases = CType(JObject.Parse(File.ReadAllText(pf))("cases"), JArray)
            For Each c In cases
                Dim prompt = c.Value(Of String)("prompt")
                Dim want = c("steps").Select(Function(x) names(x.ToString())).ToList()
                Dim got = ChatAgent.RequestedTools(prompt, offeredAll)
                Dim shortP = If(prompt.Length > 70, prompt.Substring(0, 70) & "…", prompt)
                Check(String.Join(",", got) = String.Join(",", want), $"'{shortP}' → {If(want.Count = 0, "normal answer", String.Join(" → ", c("steps")))}",
                      If(got.Count = 0, "(no steps)", String.Join(" → ", got.Select(Function(g) names.First(Function(kv) kv.Value = g).Key))))
            Next
            ' ⬇ the buttons under every result in the chat
            Dim songHtml = MarkdownRenderer.ToHtml("[🎵 epic](https://outputs.localmind/song%201.wav)" & vbCrLf & vbCrLf & "[💾 Export (MP3 / MP4)…](https://action.localmind/export?f=song%201.wav)")
            Check(songHtml.Contains("<audio") AndAlso songHtml.Contains("download?f=song%201.wav&as=mp3") AndAlso songHtml.Contains("&as=mp4") AndAlso
                  songHtml.Contains("&as=wav") AndAlso songHtml.Contains("export?f=song%201.wav"), "song: ⬇ MP3 / MP4 / WAV and Save as… under the player")
            Check(System.Text.RegularExpressions.Regex.Matches(songHtml, "export\?f=").Count = 1, "the old separate Export link is gone (one Save as… only)")
            Dim picHtml = MarkdownRenderer.ToHtml("![a castle](https://outputs.localmind/pic.png)")
            Check(picHtml.Contains("download?f=pic.png""") AndAlso picHtml.Contains("export?f=pic.png"), "picture: ⬇ Download and Save as…")
            Check(picHtml.Contains("variations?f=pic.png") AndAlso picHtml.Contains("pinseed?f=pic.png"), "picture: 🔁 More like this and 📌 Keep seed")
            Dim vidHtml = MarkdownRenderer.ToHtml("[🎬 clip](https://outputs.localmind/clip.mp4)")
            Check(vidHtml.Contains("<video") AndAlso vidHtml.Contains("download?f=clip.mp4""") AndAlso Not vidHtml.Contains("as=mp3"), "video: ⬇ Download and Save as…")
            Check(vidHtml.Contains("variations?f=clip.mp4") AndAlso vidHtml.Contains("pinseed?f=clip.mp4"), "video: 🔁 Again, new seed and 📌 Keep seed")
            Dim songHtml2 = MarkdownRenderer.ToHtml("[🎵 song](https://outputs.localmind/song.wav)")
            Check(Not songHtml2.Contains("variations") AndAlso Not songHtml2.Contains("pinseed"), "song: no seed buttons")
            Check(Not MarkdownRenderer.ToHtml("![x](https://example.com/a.png)").Contains("media-bar"), "pictures from the web get no buttons")
            ' 🆕 the update window: one short plain line per change since the version you have
            Dim clog = File.ReadAllText(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "CHANGELOG.md")))
            Dim wn = Updater.WhatsNew(clog, New Version(2, 26, 33))
            Check(wn.Count >= 4 AndAlso wn.Contains("New: File → 📤 Export my setup / 📥 Import a setup") AndAlso
                  wn.All(Function(l) Not l.Contains("**") AndAlso Not l.Contains("](") AndAlso l.Length < 130),
                  "update window: short plain lines for every version since 2.26.33", String.Join(" | ", wn.Take(4)))
            Check(Not wn.Any(Function(l) l.Contains("Buttons under every picture")), "…and nothing from 2.26.33 itself")
            ' 🔊 what the voice reads: no emoji (they set the mood of their sentence), no Markdown
            Dim sp = SpeechText.Prepare("**Great news!** 🎉 The Space Marines won. Sadly the Ork chief escaped 😢. Hmm 🤔 what next?")
            Check(sp.Count = 4 AndAlso sp(0).Text = "Great news!" AndAlso sp(0).Mood = "happy" AndAlso sp(1).Mood = "" AndAlso sp(2).Mood = "sad" AndAlso
                  sp(2).Text = "Sadly the Ork chief escaped." AndAlso sp(3).Mood = "calm" AndAlso
                  Not sp.Any(Function(p) p.Text.Contains("🎉") OrElse p.Text.Contains("*")),
                  "emoji set the mood and are not read", String.Join(" | ", sp.Select(Function(p) p.Mood & ":" & p.Text)))
            Check(SpeechText.Plain("Γεια σου! 😄 Τι κάνεις; 👍") = "Γεια σου! Τι κάνεις;", "Greek kept, emoji gone", SpeechText.Plain("Γεια σου! 😄 Τι κάνεις; 👍"))
            Check(Voice.IsGreek("Οι Space Marines του Warhammer 40k είναι οι καλύτεροι πολεμιστές.") AndAlso Not Voice.IsGreek("The Space Marines are the best."),
                  "Greek answers with English names count as Greek")
            Check(SpeechText.ToSapiXml(New SpeechText.Part With {.Text = "Tom & Jerry <3", .Mood = "sad"}).Contains("Tom &amp; Jerry &lt;3") AndAlso
                  SpeechText.ToSapiXml(New SpeechText.Part With {.Text = "x", .Mood = "sad"}).Contains("rate speed=""-2"""), "sad sentence: slower and lower, text escaped")
            ' 📄 a scanned PDF (pictures of pages) is told apart from one with real text
            Dim filesDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "files"))
            Dim scanPdf = DocumentService.ExtractAnyFile(Path.Combine(filesDir, "scan.pdf"))
            Dim textPdf = DocumentService.ExtractAnyFile(Path.Combine(filesDir, "text.pdf"))
            Check(scanPdf.NeedsOcr AndAlso Not textPdf.NeedsOcr AndAlso textPdf.Text.Contains("North region"), "scanned PDF found (read with text recognition), normal PDF read as text")
            ' 📄 a book that doesn't fit in the model: read in parts, answered from the notes of every part
            Dim book As New Text.StringBuilder()
            For ch = 1 To 60
                book.AppendLine($"Chapter {ch}. The Space Marines of the {ch}th company fought the Orks on world {ch * 7}. " & New String("x"c, 0) &
                                String.Join(" ", Enumerable.Repeat("The battle went on through the night and many were lost.", 50))).AppendLine()
            Next
            Dim bookPayload As New List(Of ChatMessage) From {
                New ChatMessage With {.Role = "user", .Content = "[Attached document: old.pdf]" & vbCrLf & New String("y"c, 50000) & vbCrLf & "[End of document]"},
                New ChatMessage With {.Role = "assistant", .Content = "ok"},
                New ChatMessage With {.Role = "user", .Content = "Summarize this book" & vbCrLf & vbCrLf & "[Attached document: book.pdf]" & vbCrLf & book.ToString() & vbCrLf & "[End of document]"}}
            Dim askedParts = 0
            Dim lastPart = ""
            Dim fitted = DocumentDigest.FitAsync(bookPayload, 8192,
                Function(sysT, userT)
                    askedParts += 1
                    Dim pm = System.Text.RegularExpressions.Regex.Match(userT, "part (\d+) of (\d+)")
                    If pm.Success Then lastPart = pm.Value
                    Return Task.FromResult("notes " & askedParts)
                End Function, Nothing, CancellationToken.None).GetAwaiter().GetResult()
            Dim finalText = bookPayload(2).Content
            Check(fitted AndAlso askedParts > 5 AndAlso finalText.Contains("Summarize this book") AndAlso finalText.Contains("notes taken from all of it") AndAlso
                  finalText.Contains("(Part 1/") AndAlso Not finalText.Contains("Chapter 60") AndAlso bookPayload(0).Content.Contains("attached earlier, not repeated") AndAlso
                  DocumentDigest.EstimateTokens(String.Join(vbLf, bookPayload.Select(Function(m) m.Content))) < 8192,
                  "a book too long for the model is read in parts, to the end", $"{book.Length} letters → {askedParts} questions, last {lastPart}")
            Dim smallPayload As New List(Of ChatMessage) From {New ChatMessage With {.Role = "user", .Content = "hi [Attached document: a.txt]" & vbCrLf & "short" & vbCrLf & "[End of document]"}}
            Check(Not DocumentDigest.FitAsync(smallPayload, 8192, Function(a, b) Task.FromResult(""), Nothing, CancellationToken.None).GetAwaiter().GetResult(),
                  "a document that fits is sent whole")
            ' 🧭 the model's plan, checked against the words
            Dim offeredP = New List(Of String) From {"generate_image", "generate_video", "make_song", "clone_voice", "extend_video"}
            Dim necrons = "generate me an image of warhammer 40k necrons killing tyranid swarm.from this image generate me a 0.2mp 6sec video but make it brutal.also create a song for that"
            Dim fenced = "Here is the plan:" & vbLf & "```json" & vbLf & "{""steps"": [{""tool"": ""generate_image"", ""about"": ""necrons""}, {""tool"": ""generate_video"", ""about"": ""from it""}, {""tool"": ""make_song"", ""about"": ""song""}]}" & vbLf & "```"
            Dim rp = StepPlanner.Reconcile(fenced, necrons, offeredP, New List(Of String) From {"generate_image", "make_song"})
            Check(rp.FromModel AndAlso String.Join(",", rp.Plan) = "generate_image,generate_video,make_song" AndAlso rp.Unsure.Count = 0,
                  "the model's plan is used (picture → video → song), even in a ```json fence", String.Join(",", rp.Plan))
            Dim bad = StepPlanner.Reconcile("I think you want a picture!", "draw me a cat", offeredP, New List(Of String) From {"generate_image"})
            Check(Not bad.FromModel AndAlso String.Join(",", bad.Plan) = "generate_image", "an unreadable plan falls back to the words")
            Dim extra = StepPlanner.Reconcile("{""steps"":[{""tool"":""generate_image""},{""tool"":""make_song""}]}", "draw me a cat", offeredP, New List(Of String) From {"generate_image"})
            Check(extra.Unsure.Contains("make_song") AndAlso Not extra.Unsure.Contains("generate_image"), "a planned step the message gives no hint of is marked unsure")
            Dim missing = StepPlanner.Reconcile("{""steps"":[{""tool"":""make_song""}]}", "make a picture of a cat then a song about it", offeredP, New List(Of String) From {"generate_image", "make_song"})
            Check(String.Join(",", missing.Plan) = "generate_image,make_song", "a step the words clearly ask for, left out of the plan, is added in its place", String.Join(",", missing.Plan))
            Dim none = StepPlanner.Reconcile("{""steps"":[]}", "draw me a dragon", offeredP, New List(Of String) From {"generate_image"})
            Check(String.Join(",", none.Plan) = "generate_image", "the model seeing nothing where the words ask for a picture: the words win")
            Check(Not StepPlanner.MaybeAsks("tell me a joke", New List(Of String)()) AndAlso StepPlanner.MaybeAsks("a dragon picture and a song for it please", New List(Of String)()),
                  "the model is asked to plan only when the message may ask for something to be made")
            ' 🧩 several of a kind: a picture per profile named, a video for each picture
            Dim templars = "generate me a photoreastic image of black templar space marines of warhammer 40k to kill necrons in athens.make it brutal.use krea 2 profile and generate one with same prompt using qwen 2.1 profile for image generation.for each generated image make me a realistic 4sec video"
            Dim ex2 = StepPlanner.Expand(New List(Of String) From {"generate_image", "generate_video"}, templars, 2)
            Check(String.Join(",", ex2) = "generate_image,generate_image,generate_video,generate_video", "two profiles named + 'for each image': 2 pictures, then 2 videos", String.Join(",", ex2))
            Dim ex1 = StepPlanner.Expand(New List(Of String) From {"generate_image", "generate_video"}, "draw a cat then a video of it", 0)
            Check(String.Join(",", ex1) = "generate_image,generate_video", "a plain picture → video stays one of each", String.Join(",", ex1))
            Dim rep4 = StepPlanner.Reconcile("{""steps"":[{""tool"":""generate_image"",""profile"":""Krea 2""},{""tool"":""generate_image"",""profile"":""Qwen 2.1""},{""tool"":""generate_video""},{""tool"":""generate_video""}]}",
                                             templars, offeredP, New List(Of String) From {"generate_image", "generate_video"})
            Check(String.Join(",", rep4.Plan) = "generate_image,generate_image,generate_video,generate_video", "the model's plan keeps repeated steps when the message asks for several", String.Join(",", rep4.Plan))
            Dim rep1 = StepPlanner.Reconcile("{""steps"":[{""tool"":""generate_image""},{""tool"":""generate_image""}]}", "draw me a cat", offeredP, New List(Of String) From {"generate_image"})
            Check(String.Join(",", rep1.Plan) = "generate_image", "a step repeated by mistake (one picture asked) runs once", String.Join(",", rep1.Plan))
            ' a picture size the AI made up by itself is ignored; one the user asked for is kept
            Dim made = MediaSize.From(New JObject From {{"megapixels", 2}}, "generate me an image of two ultra marines")
            Check(made.Megapixels = 0, "size the AI made up is ignored", made.Megapixels.ToString())
            Dim asked = MediaSize.From(New JObject From {{"megapixels", 2}}, "a 2 megapixel picture of a castle")
            Check(asked.Megapixels = 2, "size the user asked for is kept", asked.Megapixels.ToString())
            Dim hd = MediaSize.From(New JObject From {{"megapixels", 2}}, "a high resolution wallpaper of a forest")
            Check(hd.Megapixels = 2, "'high resolution' counts as asking for a size", hd.Megapixels.ToString())
        End If

        If only = "all" OrElse only = "unit" Then
            Console.WriteLine("== ThinkTagSplitter")
            Dim th As New StringBuilder(), co As New StringBuilder()
            Dim sp As New ThinkTagSplitter(Sub(t) th.Append(t), Sub(t) co.Append(t))
            For Each c In {"<thi", "nk>abc", "</th", "ink>", vbLf & "Hello <think> x <", "/b>"}
                sp.Feed(c)
            Next
            sp.Flush()
            Check(th.ToString() = "abc", "thinking extracted", th.ToString())
            Check(co.ToString() = "Hello <think> x </b>", "content keeps later tags", co.ToString().Replace(vbLf, "\n"))

            Console.WriteLine("== ParseQuant")
            For Each pair In {("gemma-4-12b-it-Q4_K_M.gguf", "Q4_K_M"), ("Qwen3.6-35B-A3B-UD-Q4_K_XL.gguf", "UD-Q4_K_XL"),
                              ("Qwen3.6-35B-A3B-BF16-00001-of-00002.gguf", "BF16"), ("model.IQ3_XXS.gguf", "IQ3_XXS"),
                              ("gpt-oss-20b-MXFP4.gguf", "MXFP4"), ("Qwen3.6-35B-A3B-MXFP4_MOE.gguf", "MXFP4_MOE"),
                              ("Meta-Llama-3.1-8B-Instruct-Q8_0.gguf", "Q8_0"), ("model-q5_k_s.gguf", "Q5_K_S")}
                Check(ModelCatalog.ParseQuant(pair.Item1) = pair.Item2, pair.Item1, ModelCatalog.ParseQuant(pair.Item1))
            Next

            Console.WriteLine("== Markdown safety")
            Dim html = MarkdownRenderer.ToHtml("Hi <script>alert(1)</script> <img src=x onerror=alert(2)>")
            Check(Not html.Contains("<script>") AndAlso Not html.Contains("<img"), "raw HTML disabled", html.Trim())

            Console.WriteLine("== Portable folders")
            Check(AppPaths.IsPortable AndAlso AppPaths.Roaming = Path.Combine(AppPaths.AppDir, "Data"), "settings/chats in Data\ next to exe", AppPaths.Roaming)
            Check(AppPaths.EngineFolder = Path.Combine(AppPaths.AppDir, "Engine") AndAlso AppPaths.DefaultModelsFolder = Path.Combine(AppPaths.AppDir, "Models"), "Engine\ and Models\ next to exe")

            Console.WriteLine("== Math rendering")
            Dim mh = MarkdownRenderer.ToHtml("Area \(\pi r^2\) and" & vbLf & "\[\frac{a}{b} = \sqrt{x^2+1}\]" & vbLf & "Keep `\(code\)` and $5 price." & vbLf & "```" & vbLf & "\[not math\]" & vbLf & "```")
            File.WriteAllText("/tmp/math.html", mh)
            Check(mh.Contains("<span class=""math"">") AndAlso mh.Contains("<div class=""math"">") AndAlso mh.Contains("<code>\(code\)</code>") AndAlso mh.Contains("\[not math\]"),
                  "LaTeX → math blocks, code untouched", mh.Replace(vbLf, " "))

            Console.WriteLine("== Embedded catalog")
            Dim emb = ModelCatalog.LoadEmbedded()
            Check(emb.Count > 500, "embedded catalog loads", emb.Count & " entries")
            Dim q = emb.First(Function(e) e.Repo = "unsloth/Qwen3.6-35B-A3B-GGUF")
            Check(q.IsMoE AndAlso q.IsVision AndAlso q.ActiveParamsB = 3, "Qwen3.6-35B-A3B flags", q.Badges)
            Dim fits8 = emb.Where(Function(e) ModelCatalog.Fit(e, ModelCatalog.EstimateFileBytes(e, ModelCatalog.AutoQuant(e, Hw(8, 16), 16384)), Hw(8, 16), 16384) <> FitLevel.TooBig).Count()
            Dim fits24 = emb.Where(Function(e) ModelCatalog.Fit(e, ModelCatalog.EstimateFileBytes(e, ModelCatalog.AutoQuant(e, Hw(24, 64), 16384)), Hw(24, 64), 16384) <> FitLevel.TooBig).Count()
            Check(fits8 > 100 AndAlso fits24 > fits8, "fit filter scales with hardware", $"8GB/16GB: {fits8} runnable, 24GB/64GB: {fits24}")

            Console.WriteLine("== Default view: best models that fit the GPU")
            For Each prof In {(0.0, 16.0), (6.0, 16.0), (8.0, 32.0), (12.0, 32.0), (16.0, 32.0), (24.0, 64.0)}
                Dim h = Hw(prof.Item1, prof.Item2)
                Dim best = ModelCatalog.BestThatFit(emb, h, 16384)
                Dim sample = emb.Where(Function(e) best.Contains(e.Repo)).OrderByDescending(Function(e) e.Params).Take(6).Select(Function(e) $"{e.Name}[{ModelCatalog.AutoQuant(e, h, 16384)}]")
                Dim allFit = emb.Where(Function(e) best.Contains(e.Repo)).All(Function(e) prof.Item1 = 0 OrElse ModelCatalog.Fit(e, ModelCatalog.EstimateFileBytes(e, ModelCatalog.AutoQuant(e, h, 16384)), h, 16384) = FitLevel.Fits)
                Check(best.Count >= 5 AndAlso best.Count <= 400 AndAlso allFit, $"{prof.Item1:0}GB VRAM: {best.Count} shown", "largest: " & String.Join(", ", sample))
            Next

            For Each vram In {8.0, 16.0}
                Dim h = Hw(vram, 32)
                Dim unc = ModelCatalog.BestThatFit(emb, h, 16384, uncensored:=True)
                Dim names = emb.Where(Function(e) unc.Contains(e.Repo)).Select(Function(e) e.Name).Take(6)
                Check(unc.Count >= 3 AndAlso emb.Where(Function(e) unc.Contains(e.Repo)).All(Function(e) e.IsUncensored),
                      $"{vram:0}GB VRAM uncensored best: {unc.Count} shown", String.Join(", ", names))
            Next

            Console.WriteLine("== Payload building")
            AppCore.Settings.HistoryMessages = 4
            AppCore.Settings.KeepImagesInLastMessages = 2
            Dim s As New ChatSession()
            For i = 1 To 5
                s.Messages.Add(New ChatMessage With {.Role = "user", .Content = "q" & i, .Images = New List(Of String) From {"iVBORimg" & i}})
                s.Messages.Add(New ChatMessage With {.Role = "assistant", .Content = "a" & i})
            Next
            Dim p = AppCore.BuildPayload(s, New Persona With {.Name = "x", .SystemPrompt = "SYS"})
            Check(p(0).Role = "system" AndAlso p(1).Role = "user", "system first, history starts on user", String.Join(",", p.Select(Function(m) m.Role & ":" & m.Content & ":" & m.Images.Count)))
            Check(p.Last().Content = "a5" AndAlso p.Count = 5, "history window (system + last 4)", p.Count.ToString())
        End If

        If only = "all" OrElse only = "live" Then
            Console.WriteLine("== Live Hugging Face catalog")
            Dim live = Await ModelCatalog.FetchLiveAsync(CancellationToken.None)
            Check(live.Count > 500, "live catalog", live.Count & " entries")
            Dim hits = Await ModelCatalog.SearchHubAsync("mistral", CancellationToken.None)
            Check(hits.Count > 5, "hub search 'mistral'", hits.Count & " results, e.g. " & String.Join(", ", hits.Take(3).Select(Function(h) h.Repo)))

            Console.WriteLine("== Auto-update check (GitHub Releases)")
            Dim upd = Await Updater.CheckAsync(CancellationToken.None)
            Check(upd IsNot Nothing AndAlso upd.ZipUrl IsNot Nothing AndAlso upd.Version > Updater.CurrentVersion,
                  "finds newer release than this build", $"current {Updater.CurrentVersion} → {upd?.Tag} ({upd?.ZipUrl})")

            Dim gf = Await ModelCatalog.GetRepoFilesAsync("unsloth/gemma-4-12b-it-GGUF", Nothing, CancellationToken.None)
            Check(gf.Mtp IsNot Nothing AndAlso gf.Mtp.Path.Contains("mtp-") AndAlso gf.Quants.All(Function(q) q.Files.All(Function(f) Not f.Path.Contains("mtp-"))),
                  "MTP speed-up file detected and kept out of the quant list", $"{gf.Mtp?.Path} ({Downloader.FormatBytes(If(gf.Mtp?.Size, 0L))})")

            Console.WriteLine("== Auto quant on real files")
            For Each repoName In {"unsloth/gemma-4-12b-it-GGUF", "unsloth/Qwen3.6-35B-A3B-GGUF", "bartowski/Meta-Llama-3.1-8B-Instruct-GGUF"}
                Dim e = live.FirstOrDefault(Function(x) x.Repo = repoName)
                If e Is Nothing Then e = ModelCatalog.LoadEmbedded().First(Function(x) x.Repo = repoName)
                Dim files = Await ModelCatalog.GetRepoFilesAsync(repoName, Nothing, CancellationToken.None)
                Dim line = repoName & ": " & files.Quants.Count & " quants, mmproj=" & If(files.Mmproj?.Path, "none") & vbLf
                For Each prof In {(0.0, 16.0), (8.0, 16.0), (12.0, 32.0), (16.0, 32.0), (24.0, 64.0)}
                    Dim h = Hw(prof.Item1, prof.Item2)
                    Dim pick = ModelCatalog.PickQuant(e, files, "Auto", h, 16384)
                    line &= $"        {prof.Item1:0}GB VRAM/{prof.Item2:0}GB RAM → {pick.Label} ({Downloader.FormatBytes(pick.TotalBytes)}, {ModelCatalog.FitText(ModelCatalog.Fit(e, pick.TotalBytes, h, 16384))})" & vbLf
                Next
                Check(files.Quants.Count > 5, line.TrimEnd())
            Next
        End If

        If only = "all" OrElse only = "download" Then
            Console.WriteLine("== Download manager (real download, cancel + resume, SHA-256)")
            AppCore.Settings.ModelsFolder = "/tmp/oc-models"
            AppCore.Settings.VerifyDownloads = True
            Dim entry As New CatalogEntry With {.Repo = "bartowski/SmolLM2-135M-Instruct-GGUF", .Name = "SmolLM2-135M-Instruct", .Params = 134515008}
            Dim job = AppCore.Downloads.Enqueue(entry, "Q8_0")
            ' cancel shortly after it starts downloading, then resume
            Dim sw = Diagnostics.Stopwatch.StartNew()
            While job.Status <> DownloadStatus.Downloading AndAlso sw.Elapsed.TotalSeconds < 60
                Await Task.Delay(50)
            End While
            Await Task.Delay(400)
            Dim before = job.BytesDone
            AppCore.Downloads.Cancel(job)
            While job.Status = DownloadStatus.Downloading
                Await Task.Delay(50)
            End While
            Dim partFile = Directory.GetFiles(job.TargetDir, "*.part").FirstOrDefault()
            Dim partLen = If(partFile IsNot Nothing, New FileInfo(partFile).Length, 0)
            Check(job.Status = DownloadStatus.Cancelled AndAlso partLen > 0, "cancel keeps partial file", $"{Downloader.FormatBytes(partLen)} saved of {Downloader.FormatBytes(job.BytesTotal)}")
            AppCore.Downloads.Retry(job)
            sw.Restart()
            While job.Status <> DownloadStatus.Completed AndAlso job.Status <> DownloadStatus.Failed AndAlso sw.Elapsed.TotalSeconds < 300
                Await Task.Delay(200)
            End While
            Check(job.Status = DownloadStatus.Completed, "resume completes + checksum verified", job.StatusText)
            AppCore.Library.Refresh()
            Dim m = AppCore.Library.All().FirstOrDefault()
            Check(m IsNot Nothing AndAlso m.DisplayName = "SmolLM2-135M-Instruct · Q8_0", "model registered in library", m?.DisplayName)

            ' a reasoning model for the thinking test + a pending-job resume test
            Dim qwen As New CatalogEntry With {.Repo = "unsloth/Qwen3-0.6B-GGUF", .Name = "Qwen3-0.6B", .Params = 596049920}
            Dim j2 = AppCore.Downloads.Enqueue(qwen, "Q4_K_M")
            sw.Restart()
            While j2.Status <> DownloadStatus.Completed AndAlso j2.Status <> DownloadStatus.Failed AndAlso sw.Elapsed.TotalSeconds < 300
                Await Task.Delay(200)
            End While
            Check(j2.Status = DownloadStatus.Completed, "second model", j2.StatusText)
        End If

        If only = "server" Then
            Console.WriteLine("== OpenAI-compatible client vs real llama-server")
            AppCore.Settings.Backend = BackendKind.OpenAiCompatible
            AppCore.Settings.OpenAiUrl = "http://127.0.0.1:18080"
            AppCore.Settings.OpenAiKey = ""
            AppCore.ResetBackend()
            Dim be = AppCore.Backend
            Check(Await be.IsOnlineAsync(), "online", be.DisplayName)
            Dim names = Await be.ListModelsAsync()
            Check(names.Count > 0, "list models", String.Join(",", names))
            Dim mdl = names(0)
            Dim thinkBuf As New StringBuilder(), tokBuf As New StringBuilder()
            Dim r1 = Await be.StreamChatAsync(New List(Of ChatMessage) From {New ChatMessage With {.Role = "user", .Content = "What is 17+25? Answer briefly."}},
                New ChatRequestOptions With {.Model = mdl, .MaxTokens = 3000, .Temperature = 0.6, .EnableThinking = True}, Sub(t) thinkBuf.Append(t), Sub(t) tokBuf.Append(t), CancellationToken.None)
            Check(r1.Thinking.Length > 20 AndAlso r1.Content.Contains("42") AndAlso thinkBuf.ToString() = r1.Thinking AndAlso tokBuf.ToString() = r1.Content,
                  "thinking + answer streamed separately", $"{r1.Thinking.Length} thinking chars, answer '{r1.Content.Trim()}', {r1.Tokens} tok @ {r1.EngineTokensPerSecond:0} tok/s")
            Dim r2 = Await be.StreamChatAsync(New List(Of ChatMessage) From {New ChatMessage With {.Role = "user", .Content = "What is 17+25? Answer briefly."}},
                New ChatRequestOptions With {.Model = mdl, .MaxTokens = 200, .EnableThinking = False}, Sub(t) Return, Sub(t) Return, CancellationToken.None)
            Check(r2.Thinking.Length = 0 AndAlso r2.Content.Contains("42"), "thinking toggle off", r2.Content.Trim())

            Dim cts0 As New CancellationTokenSource(700)
            Dim cancelled = False
            Try
                Await be.StreamChatAsync(New List(Of ChatMessage) From {New ChatMessage With {.Role = "user", .Content = "Write a 2000 word story."}},
                    New ChatRequestOptions With {.Model = mdl, .EnableThinking = False}, Sub(t) Return, Sub(t) Return, cts0.Token)
            Catch ex As OperationCanceledException
                cancelled = True
            End Try
            Check(cancelled, "Stop button cancels a stream")

            Console.WriteLine("== LAN server (phone page API + OpenAI proxy)")
            AppCore.Settings.LastModel = mdl
            AppCore.Settings.LanPin = "424242"
            AppCore.Settings.LanRequirePin = True
            AppCore.Settings.LanOpenAiApi = True
            AppCore.Lan = New LanServer()
            Await AppCore.Lan.StartAsync(18484)
            Dim http As New HttpClient() With {.BaseAddress = New Uri("http://127.0.0.1:18484")}
            Dim page = Await http.GetStringAsync("/")
            Check(page.Contains("LocalMind") AndAlso page.Contains("/api/chat"), "web UI served", page.Length & " bytes")
            Dim js = Await http.GetAsync("/assets/hljs.js")
            Check(js.IsSuccessStatusCode AndAlso (Await js.Content.ReadAsByteArrayAsync()).Length > 100000, "highlight.js served offline")
            Check(CInt((Await http.GetAsync("/api/info")).StatusCode) = 401, "API rejects missing PIN")
            Check(CInt((Await http.GetAsync("/v1/models")).StatusCode) = 401, "/v1 rejects missing key")
            Dim authed As New HttpClient() With {.BaseAddress = New Uri("http://127.0.0.1:18484")}
            authed.DefaultRequestHeaders.Add("X-Pin", "424242")
            Dim info = JObject.Parse(Await authed.GetStringAsync("/api/info"))
            Check(CType(info("models"), JArray).Count >= 1, "API info", info("backend").ToString())

            Dim req As New HttpRequestMessage(HttpMethod.Post, "/api/chat") With {
                .Content = New StringContent(New JObject From {{"model", mdl}, {"message", "What is 6*7? Think, then answer."}, {"think", True}}.ToString(), Encoding.UTF8, "application/json")}
            Dim resp = Await authed.SendAsync(req, HttpCompletionOption.ResponseHeadersRead)
            Check(resp.Content.Headers.ContentType.MediaType = "text/event-stream", "SSE content type")
            Dim body = Await resp.Content.ReadAsStringAsync()
            Dim evs = body.Split({vbLf & vbLf}, StringSplitOptions.RemoveEmptyEntries).Where(Function(l) l.StartsWith("data: ")).Select(Function(l) JObject.Parse(l.Substring(6))).ToList()
            Dim types = evs.Select(Function(e) e("type").ToString()).Distinct().ToList()
            Dim done = evs.LastOrDefault()
            Check(types.SequenceEqual({"start", "thinking", "token", "done"}), "SSE events start→thinking→token→done", String.Join(",", types) & $" ({evs.Count} events, {done?("tps")} tok/s)")
            Check(done("html").ToString().Contains("42"), "server-rendered answer", done("html").ToString().Trim())
            Dim chatId = done("chatId").ToString()
            Dim saved = AppCore.History.Load(chatId)
            Check(saved IsNot Nothing AndAlso saved.Messages.Count = 2 AndAlso saved.Messages(1).Thinking.Length > 0, "chat saved to shared history (with thinking)", saved?.Title)

            Dim req2 As New HttpRequestMessage(HttpMethod.Post, "/api/chat") With {
                .Content = New StringContent(New JObject From {{"chatId", chatId}, {"model", mdl}, {"message", "Now add 8 to that."}, {"think", False},
                                                               {"images", New JArray("data:image/png;base64,iVBORw0KGgo=")}}.ToString(), Encoding.UTF8, "application/json")}
            Dim b2 = Await (Await authed.SendAsync(req2)).Content.ReadAsStringAsync()
            Dim s2 = AppCore.History.Load(chatId)
            Check(s2.Messages.Count = 4 AndAlso s2.Messages(2).Images.Count = 1 AndAlso s2.Messages(2).Images(0) = "iVBORw0KGgo=", "follow-up in same chat, photo stored", s2.Messages(3).Content.Trim().Replace(vbLf, " "))
            Dim chat = JObject.Parse(Await authed.GetStringAsync("/api/chats/" & chatId))
            Check(CType(chat("messages"), JArray).Count = 4 AndAlso chat("messages")(2)("images")(0).ToString().StartsWith("data:image/png;base64,"), "chat fetch for phone (images as data URLs)")
            Dim list = JArray.Parse(Await authed.GetStringAsync("/api/chats"))
            Check(list.Any(Function(x) x("id").ToString() = chatId), "chat list")
            Check(CInt((Await authed.GetAsync("/api/chats/..%2F..%2Fsettings")).StatusCode) = 404, "path traversal blocked")

            Dim models = JObject.Parse(Await authed.GetStringAsync("/v1/models"))
            Check(CType(models("data"), JArray).Count >= 1, "/v1/models proxied")
            Dim oai As New OpenAiCompatService("http://127.0.0.1:18484", "424242")
            Dim r4 = Await oai.StreamChatAsync(New List(Of ChatMessage) From {New ChatMessage With {.Role = "user", .Content = "Reply with the word OK."}},
                                              New ChatRequestOptions With {.Model = mdl, .MaxTokens = 50}, Sub(t) Return, Sub(t) Return, CancellationToken.None)
            Check(r4.Content.Length > 0, "another PC using this one via /v1 (streamed through proxy)", r4.Content.Trim())

            Dim cts As New CancellationTokenSource()
            ' Behave like a browser closing the tab: drop the socket, don't drain the response for reuse.
            Dim phone As New HttpClient(New SocketsHttpHandler With {.MaxResponseDrainSize = 0}) With {.BaseAddress = New Uri("http://127.0.0.1:18484")}
            phone.DefaultRequestHeaders.Add("X-Pin", "424242")
            Dim req5 As New HttpRequestMessage(HttpMethod.Post, "/api/chat") With {
                .Content = New StringContent(New JObject From {{"model", mdl}, {"message", "Write a very long story about the sea."}, {"think", False}}.ToString(), Encoding.UTF8, "application/json")}
            Dim resp5 = Await phone.SendAsync(req5, HttpCompletionOption.ResponseHeadersRead, cts.Token)
            Dim st = Await resp5.Content.ReadAsStreamAsync()
            Dim buf(1023) As Byte
            Await st.ReadAsync(buf, 0, buf.Length)
            Await Task.Delay(500)
            Check(AppCore.Lan.ActiveClients = 1, "phone generating", "active=" & AppCore.Lan.ActiveClients)
            cts.Cancel()
            st.Dispose()
            resp5.Dispose()
            phone.Dispose()
            Await Task.Delay(1500)
            Check(AppCore.Lan.ActiveClients = 0, "closing the phone page stops generation", "active=" & AppCore.Lan.ActiveClients)


            Dim bad As New HttpClient() With {.BaseAddress = New Uri("http://127.0.0.1:18484")}
            bad.DefaultRequestHeaders.Add("X-Pin", "000000")
            Dim codes As New List(Of Integer)
            For i = 1 To 9
                codes.Add(CInt((Await bad.GetAsync("/api/info")).StatusCode))
            Next
            Check(codes.Last() = 429 AndAlso CInt((Await authed.GetAsync("/api/info")).StatusCode) = 429, "PIN brute-force lockout (per IP)", String.Join(",", codes))
            Await AppCore.Lan.StopAsync()
            Check(Not AppCore.Lan.IsRunning, "LAN server stops cleanly")
        End If

        If only = "media" Then
            Console.WriteLine("== Image & video catalog")
            Dim recs = MediaStudio.Recipes()
            Check(recs.Count >= 20 AndAlso recs.All(Function(r) r.Variants.Count > 0 AndAlso (r.Parts.Count > 0 OrElse r.IsUpscaler OrElse r.Kind = "tool" OrElse r.Variants.All(Function(v) v.Format = "checkpoint"))) AndAlso
                  recs.All(Function(r) r.Tasks.Count > 0), "recipes load", recs.Count & " models, " & recs.Where(Function(r) r.Speed IsNot Nothing).Count() & " with ⚡ speed LoRAs")
            For Each prof In {(0.0, 16.0), (8.0, 32.0), (12.0, 32.0), (16.0, 64.0), (24.0, 64.0)}
                Dim h = Hw(prof.Item1, prof.Item2)
                Dim best = MediaStudio.BestForGpu(h)
                Dim picks = best.Select(Function(r) $"{r.Name} [{MediaStudio.PickVariant(r, h).Label}]")
                Check(prof.Item1 = 0 OrElse best.All(Function(r) MediaStudio.Fit(r, MediaStudio.PickVariant(r, h), h) = FitLevel.Fits),
                      $"{prof.Item1:0}GB VRAM/{prof.Item2:0}GB RAM: {best.Count} shown", String.Join(", ", picks))
            Next
            Dim anima = recs.First(Function(r) r.Id = "anima")
            Dim small = anima.Variants.OrderBy(Function(v) v.Size).First()
            If Environment.GetEnvironmentVariable("LM_CONVROT") = "1" Then small = anima.Variants.First(Function(v) v.Label.Contains("ConvRot"))
            Await MediaStudio.DownloadAsync(anima, small, Sub(p, t) Return, CancellationToken.None)
            Check(MediaStudio.IsInstalled(anima, small), "download Anima " & small.Label & " + VAE + text encoder",
                  String.Join(", ", MediaStudio.FilesFor(anima, small).Select(Function(f) IO.Path.GetFileName(MediaStudio.LocalPath(f)))))
            If ExternalTools.FindExe(New ExternalTools.ToolPackage With {.Name = "sd", .Flavor = "cpu", .ExeName = "sd-cli.exe"}) IsNot Nothing Then
                Dim last = ""
                Dim sw = Diagnostics.Stopwatch.StartNew()
                Dim out = Await MediaStudio.GenerateAsync(New MediaStudio.GenerateRequest With {
                    .Recipe = anima, .Variant = small, .Prompt = "a red apple on a wooden table, illustration", .Negative = anima.Negative,
                    .Width = 384, .Height = 384, .Steps = 6, .Cfg = anima.Cfg, .Seed = 42}, Sub(p, t) last = $"{p}% {t}", CancellationToken.None)
                Dim ok = File.Exists(out) AndAlso New FileInfo(out).Length > 10000
                Check(ok, "generated an image with sd.cpp", $"{out} ({If(ok, New FileInfo(out).Length \ 1024, 0)} KB, {sw.Elapsed.TotalSeconds:0}s, last progress: {last})")
                If ok Then File.Copy(out, "/tmp/anima-test.png", True)
            Else
                Console.WriteLine("  SKIP generation (no sd-cli in Engine/sd/cpu)")
            End If
        End If

        If only = "edit" Then
            Console.WriteLine("== Picture editing with sd.cpp")
            Dim recs = MediaStudio.Recipes()
            Dim src = "/tmp/anima-test.png"
            Dim Run = Async Function(rid As String, label As String, req As MediaStudio.GenerateRequest) As Task(Of String)
                          Dim r = recs.First(Function(x) x.Id = rid)
                          Dim v = If(label Is Nothing, r.Variants.OrderBy(Function(x) x.Size).First(), r.Variants.First(Function(x) x.Label = label))
                          Await MediaStudio.DownloadAsync(r, v, Sub(p, t) Return, CancellationToken.None)
                          req.Recipe = r : req.Variant = v
                          If req.Steps = 0 Then req.Steps = r.Steps
                          If req.Cfg = 0 Then req.Cfg = r.Cfg
                          If req.Width = 0 Then req.Width = 384 : req.Height = 384
                          req.Seed = 7
                          Dim sw = Diagnostics.Stopwatch.StartNew()
                          Dim last = ""
                          Dim out = Await MediaStudio.GenerateAsync(req, Sub(p, t) last = t, CancellationToken.None)
                          Console.WriteLine($"     {rid}: {sw.Elapsed.TotalSeconds:0}s, last: {last}")
                          Return out
                      End Function
            Dim want = If(Environment.GetEnvironmentVariable("LM_EDIT"), "upscale,inpaint,edit,combine").Split(","c)

            If want.Contains("upscale") Then
                Dim up = Await Run("upscale-realesrgan", Nothing, New MediaStudio.GenerateRequest With {.InputImages = {src}.ToList()})
                Dim hdr = File.ReadAllBytes(up).Skip(16).Take(8).ToArray()
                Dim w = (CInt(hdr(0)) << 24) Or (CInt(hdr(1)) << 16) Or (CInt(hdr(2)) << 8) Or hdr(3)
                Dim h = (CInt(hdr(4)) << 24) Or (CInt(hdr(5)) << 16) Or (CInt(hdr(6)) << 8) Or hdr(7)
                Check(w = 1536 AndAlso h = 1536, "upscale 4×", $"{up} → {w}×{h}")
                File.Copy(up, "/tmp/edit-upscale.png", True)
            End If
            If want.Contains("inpaint") Then
                Dim mask = "/tmp/mask.png"
                Dim ffm = Diagnostics.Process.Start("ffmpeg", "-y -loglevel error -f lavfi -i color=black:s=384x384 -vf ""drawbox=x=96:y=60:w=200:h=270:color=white:t=fill"" -frames:v 1 " & mask)
                ffm.WaitForExit()
                Dim inp = Await Run("anima", "Q3_K_L", New MediaStudio.GenerateRequest With {.Task = "inpaint", .InputImages = {src}.ToList(), .MaskImage = mask,
                    .Strength = 1.0, .Prompt = "a green pear on a wooden table, illustration", .Steps = 8})
                Check(File.Exists(inp), "inpaint (brush area)", inp)
                File.Copy(inp, "/tmp/edit-inpaint.png", True)
            End If
            If want.Contains("edit") Then
                Dim ed = Await Run("flux2-klein-4b", "Q4_0", New MediaStudio.GenerateRequest With {.Task = "edit", .InputImages = {src}.ToList(),
                    .Prompt = "make the apple blue"})
                Check(File.Exists(ed), "edit with a reference picture (FLUX.2 klein)", ed)
                File.Copy(ed, "/tmp/edit-edit.png", True)
            End If
            If want.Contains("combine") Then
                Dim cb = Await Run("flux2-klein-4b", "Q4_0", New MediaStudio.GenerateRequest With {.Task = "combine", .InputImages = {src, "/tmp/edit-inpaint.png"}.ToList(),
                    .Prompt = "the apple from image 1 and the pear from image 2 side by side on a table"})
                Check(File.Exists(cb), "combine two pictures (FLUX.2 klein)", cb)
                File.Copy(cb, "/tmp/edit-combine.png", True)
            End If
            If want.Contains("frames") Then
                Dim vid = "/tmp/src-video.mp4"
                Diagnostics.Process.Start("ffmpeg", "-y -loglevel error -f lavfi -i testsrc2=s=320x240:d=3:r=25 -c:v libx264 -pix_fmt yuv420p " & vid).WaitForExit()
                Dim dir = Await VideoTools.ExtractFramesAsync(vid, 16, 256, 256, 33, Nothing, CancellationToken.None)
                Dim n = Directory.GetFiles(dir, "*.png").Length
                Check(n = 33, "video read into frames for the video model", $"{n} frames at 16 fps, 256×256")
                Directory.Delete(dir, True)
            End If
            If want.Contains("video") Then
                Dim vid = "/tmp/src-video.mp4"
                Diagnostics.Process.Start("ffmpeg", "-y -loglevel error -f lavfi -i testsrc2=s=320x240:d=2:r=16 -c:v libx264 -pix_fmt yuv420p " & vid).WaitForExit()
                Dim ve = Await Run("wan2.1-vace-1.3b", Nothing, New MediaStudio.GenerateRequest With {.Task = "video-edit", .InputVideo = vid,
                    .Prompt = "colorful stained glass window, animated", .Negative = "", .Width = 256, .Height = 256, .Frames = 9, .Steps = 4, .Strength = 1.0})
                Check(File.Exists(ve) AndAlso New FileInfo(ve).Length > 5000, "video edit (Wan VACE)", ve)
                Dim mp4 = Await VideoTools.ToMp4Async(ve, Nothing, CancellationToken.None)
                Check(File.Exists(mp4), "converted to MP4", mp4)
                File.Copy(mp4, "/tmp/edit-video.mp4", True)
            End If
        End If

        If only = "audio" Then
            Console.WriteLine("== Voice & music (llama-tts)")
            AppCore.Settings.Backend = BackendKind.BuiltIn
            Check(AudioStudio.Models().Count >= 7, "audio catalog", String.Join(", ", AudioStudio.Models().Select(Function(m) m.Id)))
            Check(AudioStudio.TtsExe() IsNot Nothing, "llama-tts found next to the engine", AudioStudio.TtsExe())
            Dim want = If(Environment.GetEnvironmentVariable("LM_AUDIO"), "speech,clone").Split(","c)
            Dim cb = AudioStudio.Models().First(Function(m) m.Id = "chatterbox-ml")
            Dim sw = Diagnostics.Stopwatch.StartNew()
            Dim first As String = Nothing
            If want.Contains("speech") OrElse want.Contains("clone") Then
                first = Await AudioStudio.GenerateAsync(New AudioStudio.AudioRequest With {.Model = cb, .Language = "el", .Seed = 1,
                    .Text = "Καλημέρα! Αυτή είναι μια δοκιμή της ελληνικής φωνής του LocalMind."}, Sub(p, t) Return, CancellationToken.None)
                Check(File.Exists(first) AndAlso New FileInfo(first).Length > 20000, "Greek speech (Chatterbox Multilingual)", $"{first} ({New FileInfo(first).Length \ 1024} KB, {sw.Elapsed.TotalSeconds:0}s)")
                File.Copy(first, "/tmp/tts-greek.wav", True)
            End If
            If want.Contains("clone") Then
                sw.Restart()
                Dim cl = Await AudioStudio.GenerateAsync(New AudioStudio.AudioRequest With {.Model = cb, .Language = "en", .Seed = 2, .SpeakerFile = first,
                    .Text = "Hello, this sentence is spoken in a cloned voice."}, Sub(p, t) Return, CancellationToken.None)
                Check(File.Exists(cl) AndAlso New FileInfo(cl).Length > 20000, "voice cloning from a recording", $"{cl} ({sw.Elapsed.TotalSeconds:0}s)")
                File.Copy(cl, "/tmp/tts-clone.wav", True)
            End If
            If want.Contains("phone") Then
                AppCore.Settings.ReadAloudModel = "chatterbox-ml"
                Dim wavP = Await Voice.SpeakToFileAsync("Hello there. This answer is read for the phone. It has three sentences.", CancellationToken.None)
                Dim lenP = New FileInfo(wavP).Length
                Check(lenP > 40000, "answer spoken into one WAV for the phone (AI voice)", $"{lenP \ 1024} KB")
                AppCore.Settings.ReadAloudModel = ""
            End If
            If want.Contains("music") Then
                sw.Restart()
                Dim yue = AudioStudio.Models().First(Function(m) m.Id = "yue2-3b")
                Dim song = Await AudioStudio.GenerateAsync(New AudioStudio.AudioRequest With {.Model = yue, .Seed = 3, .Seconds = 8,
                    .Text = "acoustic pop, happy, guitar, female vocals", .Lyrics = "[verse]" & vbLf & "Sun is shining over the sea"}, Sub(p, t) Return, CancellationToken.None)
                Check(File.Exists(song), "song (YuE2)", $"{song} ({sw.Elapsed.TotalSeconds:0}s)")
                File.Copy(song, "/tmp/song.wav", True)
            End If
        End If

        If only = "lora" Then
            Console.WriteLine("== LoRAs & Civitai")
            ' Metadata reading from a hand-made safetensors header (kohya style).
            Dim fake = Path.Combine(Path.GetTempPath(), "my_style_sdxl.safetensors")
            Dim hdr = "{""__metadata__"":{""ss_base_model_version"":""sdxl_base_v1-0"",""ss_tag_frequency"":""{\""10_mystyle\"":{\""mystyle\"":40,\""1girl\"":12,\""outdoors\"":5}}""},""w"":{""dtype"":""F32"",""shape"":[1],""data_offsets"":[0,4]}}"
            Dim hb = Text.Encoding.UTF8.GetBytes(hdr)
            Using fs = File.Create(fake)
                fs.Write(BitConverter.GetBytes(CLng(hb.Length)))
                fs.Write(hb)
                fs.Write(New Byte(3) {})
            End Using
            Dim meta = LoraLibrary.ReadMetadata(fake)
            Check(meta.Family = "SDXL" AndAlso meta.Triggers.StartsWith("mystyle"), "trigger words + family from LoRA metadata", $"{meta.Family}: {meta.Triggers}")

            Dim res = Await Civitai.SearchAsync("", True, {"Anima"}, False, "Most Downloaded", Nothing, CancellationToken.None)
            Check(res.Items.Count > 0 AndAlso res.Items.All(Function(m) m.Versions(0).BaseModel = "Anima"), "Civitai search (LoRAs for Anima)",
                  $"{res.Items.Count} results, e.g. {res.Items(0).Name}")
            Dim ck = Await Civitai.SearchAsync("", False, {"SDXL 1.0"}, False, "Most Downloaded", Nothing, CancellationToken.None)
            Check(ck.Items.Count > 0 AndAlso ck.Items.All(Function(m) Not m.IsLora), "Civitai search (SDXL checkpoints)", $"{ck.Items.Count} results, e.g. {ck.Items(0).Name}")
            Dim pick = res.Items.First(Function(m) m.Name.Contains("Turbo"))
            Dim authMsg = ""
            Try
                Dim needsLogin = res.Items.First(Function(m) m.Versions(0).Files.Any(Function(f) f.DownloadUrl.Contains("3078972")))
                Await Civitai.InstallLoraAsync(needsLogin, needsLogin.Versions(0), Sub(p, t) Return, CancellationToken.None)
            Catch ex As Exception
                authMsg = ex.Message
            End Try
            Check(authMsg.Contains("API key"), "download that needs a Civitai account asks for the API key", authMsg)
            Dim l = Await Civitai.InstallLoraAsync(pick, pick.Versions(0), Sub(p, t) Return, CancellationToken.None)
            Check(l IsNot Nothing AndAlso File.Exists(l.FullPath) AndAlso l.Family = "Anima" AndAlso l.Enabled, "LoRA installed from Civitai",
                  $"{l?.Name} ({New FileInfo(l.FullPath).Length \ 1024} KB), triggers: '{l?.Triggers}'")
            If ExternalTools.FindExe(New ExternalTools.ToolPackage With {.Name = "sd", .Flavor = "cpu", .ExeName = "sd-cli.exe"}) IsNot Nothing Then
                Dim anima = MediaStudio.Recipes().First(Function(x) x.Id = "anima")
                Dim v = anima.Variants.First(Function(x) x.Label = "Q3_K_L")
                Dim log As New List(Of String)
                Dim out = Await MediaStudio.GenerateAsync(New MediaStudio.GenerateRequest With {.Recipe = anima, .Variant = v, .Prompt = "a cat in a garden",
                    .Width = 384, .Height = 384, .Steps = 8, .Cfg = anima.Cfg, .Seed = 5, .Loras = {l}.ToList()}, Sub(p, t) log.Add(t), CancellationToken.None)
                Check(File.Exists(out), "generated with the Civitai LoRA", out)
                File.Copy(out, "/tmp/lora-test.png", True)
            End If
        End If

        If only = "v26" Then
            Console.WriteLine("== 2.6 helpers")
            ' Files from renamed Hugging Face repos are found instead of downloaded again.
            Dim anima = MediaStudio.Recipes().First(Function(x) x.Id = "anima")
            Dim vae = anima.Parts.First(Function(p) p.Role = "vae")
            Dim target = MediaStudio.LocalPath(vae)
            If File.Exists(target) Then
                Dim oldDir = Path.Combine(MediaStudio.Folder, "Comfy-Org__Old_Name_Repack")
                Directory.CreateDirectory(oldDir)
                File.Move(target, Path.Combine(oldDir, Path.GetFileName(target)), True)
                Check(MediaStudio.IsPresent(vae) AndAlso File.Exists(target), "file in an old repo folder is reused, not downloaded again", target)
            End If
            ' Several pictures at once + saved settings for "Reuse".
            Dim v = anima.Variants.First(Function(x) x.Label = "Q3_K_L")
            If MediaStudio.IsInstalled(anima, v) AndAlso ExternalTools.FindExe(New ExternalTools.ToolPackage With {.Name = "sd", .Flavor = "cpu", .ExeName = "sd-cli.exe"}) IsNot Nothing Then
                Dim req As New MediaStudio.GenerateRequest With {.Recipe = anima, .Variant = v, .Prompt = "a blue bird", .Width = 256, .Height = 256, .Steps = 4, .Cfg = 6, .Count = 2}
                Await MediaStudio.GenerateAsync(req, Sub(p, t) Return, CancellationToken.None)
                Dim s0 = MediaStudio.LoadSettingsFor(req.Outputs(0))
                Check(req.Outputs.Count = 2 AndAlso req.Outputs.All(AddressOf File.Exists), "2 variations in one run", String.Join(", ", req.Outputs.Select(AddressOf Path.GetFileName)))
                Check(s0 IsNot Nothing AndAlso s0.Prompt = "a blue bird" AndAlso s0.Seed > 0 AndAlso MediaStudio.LoadSettingsFor(req.Outputs(1)).Seed = s0.Seed + 1,
                      "settings saved per picture (seed, prompt, model)", $"seed {s0?.Seed}, {s0?.Recipe} {s0?.Variant}")
            End If
            ' Memory estimate shown before download.
            Dim w22 = MediaStudio.Recipes().First(Function(x) x.Id = "wan2.2-t2v-a14b")
            Dim need = MediaStudio.Requirement(w22, MediaStudio.PickVariant(w22, Hw(8, 16)), Hw(8, 16))
            Check(need.RamGB > 10 AndAlso MediaStudio.Fit(w22, w22.Variants.Last(), Hw(8, 16)) = FitLevel.TooBig, "memory needs shown before downloading big models",
                  $"Wan 2.2 A14B on 8 GB GPU + 16 GB RAM: needs ~{need.VramGB} GB GPU + {need.RamGB} GB RAM")
            ' Joining speech pieces for the phone.
            Dim tts = Directory.GetFiles(MediaStudio.OutputFolder, "*chatterbox*.wav").Take(2).ToList()
            If tts.Count = 2 Then
                Dim joined = Path.Combine(Path.GetTempPath(), "joined.wav")
                Voice.JoinWavs(tts, joined)
                Dim expect = tts.Sum(Function(f) New FileInfo(f).Length - 44)
                Check(Math.Abs(New FileInfo(joined).Length - 44 - expect) < 200, "speech pieces joined into one WAV", $"{New FileInfo(joined).Length \ 1024} KB")
            End If
            Check(Voice.Chunks("First sentence. Second one! " & New String("x"c, 300) & ". Last.").Count >= 2, "long answers are read sentence by sentence")
        End If

        If only = "v27" Then
            Console.WriteLine("== 2.6.1: uncensored pictures & video, videos from the chat")
            Dim unc = MediaStudio.Recipes().Where(Function(r) r.Uncensored).ToList()
            Check(unc.Where(Function(r) Not r.IsVideo).Count() >= 5 AndAlso unc.Where(Function(r) r.IsVideo).Count() >= 3, "uncensored picture and video models in the catalog",
                  String.Join(", ", unc.Select(Function(r) r.Id)))
            Dim h16 = Hw(16, 32)
            Dim normal = MediaStudio.BestForGpu(h16)
            Dim uncFit = MediaStudio.BestForGpu(h16, uncensored:=True)
            Check(Not normal.Any(Function(r) r.Uncensored) AndAlso uncFit.Count >= 4 AndAlso uncFit.All(Function(r) r.Uncensored OrElse r.IsUpscaler OrElse r.Kind = "tool"),
                  "16 GB GPU: uncensored list has its own best picks", String.Join(", ", uncFit.Where(Function(r) r.Uncensored).Select(Function(r) r.Id)))
            Dim wn = unc.First(Function(r) r.Id = "wan2.2-i2v-a14b-nsfw")
            Dim files = MediaStudio.FilesFor(wn, wn.Variants.First())
            Check(files.OfType(Of MediaLora)().Count() = 2 AndAlso files.OfType(Of MediaLora)().All(Function(l) l.Name.StartsWith(LoraLibrary.BuiltInPrefix)),
                  "uncensored Wan 2.2 downloads its two built-in LoRAs (hidden from My LoRAs)", String.Join(", ", files.OfType(Of MediaLora)().Select(Function(l) l.Name)))
            Dim baseI2v = MediaStudio.Recipes().First(Function(r) r.Id = "wan2.2-i2v-a14b")
            Check(wn.Variants.First().Path = baseI2v.Variants.First().Path AndAlso wn.Variants.First().Repo = baseI2v.Variants.First().Repo,
                  "it reuses the normal Wan 2.2 I2V files (no second download)")
            Dim pony = unc.First(Function(r) r.Id = "pony-v6-xl")
            Check(pony.Prefix.StartsWith("score_9") AndAlso pony.Extra.Contains("--clip-skip 2"), "Pony gets its quality tags and clip skip")

            AppCore.Settings.AgentTools = True
            AppCore.Settings.EnableImages = True
            Dim tl = ChatAgent.Tools("any-model", False)
            Dim names = tl.Select(Function(t) t("function").Value(Of String)("name")).ToList()
            Check(names.Contains("generate_video") AndAlso names.Contains("generate_image"), "chat offers picture and video tools", String.Join(", ", names))
            For Each c In {("generate me a video", "generate_video"), ("Generate me an image", "generate_image"),
                           ("make a short video of a cat surfing", "generate_video"), ("draw me a dragon", "generate_image"),
                           ("can you create a picture of a sunset over Santorini?", "generate_image"),
                           ("animate this photo into a video", "generate_video"),
                           ("φτιάξε μου ένα βίντεο με μια γάτα", "generate_video"), ("φτιάξε μου μια εικόνα με ένα σκύλο", "generate_image"),
                           ("how do I make a video in Premiere?", CStr(Nothing)), ("πώς φτιάχνω βίντεο στο κινητό;", CStr(Nothing)),
                           ("what is a good video card for gaming?", CStr(Nothing)), ("tell me a joke", CStr(Nothing))}
                Dim got = ChatAgent.RequestedTool(c.Item1, tl)
                Check(got = c.Item2, $"'{c.Item1}' → {If(c.Item2, "normal answer")}", If(got, "(none)"))
            Next
            ' Bigger model list, Ollama-style names
            Dim emb2 = ModelCatalog.LoadEmbedded()
            Check(emb2.Count >= 6000, "model list is about 10x bigger", emb2.Count & " models")
            For Each c In {("Qwen3.8-27B-Uncensored:iq4_xs", "Qwen3.8-27B-Uncensored", "IQ4_XS"),
                           ("hf.co/bartowski/Some-Model-GGUF:Q4_K_M", "bartowski/Some-Model-GGUF", "Q4_K_M"),
                           ("ollama run gemma-4-12b-it:q8_0", "gemma-4-12b-it", "Q8_0"),
                           ("qwen coder", "qwen coder", CStr(Nothing))}
                Dim sq = ModelCatalog.SplitQuery(c.Item1)
                Check(sq.Name = c.Item2 AndAlso sq.Quant = c.Item3, $"'{c.Item1}' → {sq.Name} + {If(sq.Quant, "Auto")}")
            Next
            Check(emb2.Any(Function(e) e.Repo.Contains("Qwen3.8-27B-Uncensored")), "Qwen3.8-27B-Uncensored is in the list")
            For Each c In {("mradermacher/Foo-7B-i1-GGUF", "Foo-7B"), ("RichardErkhov/org_-_Bar-8B-gguf", "Bar-8B"),
                           ("DevQuasar/Qwen.Qwen3-8B-GGUF", "Qwen3-8B"), ("Lewdiculous/L3-8B-Stheno-v3.2-GGUF-IQ-Imatrix", "L3-8B-Stheno-v3.2")}
                Check(ModelCatalog.NormalizeName(c.Item1) = c.Item2, $"name of {c.Item1}", ModelCatalog.NormalizeName(c.Item1))
            Next
            Dim h16b = Hw(16, 32)
            Dim best16 = ModelCatalog.BestThatFit(emb2, h16b, 16384)
            Check(best16.Count >= 150, "16 GB GPU: many more best picks", best16.Count & " models")
            Dim sw = Diagnostics.Stopwatch.StartNew()
            Dim live = Await ModelCatalog.FetchLiveAsync(CancellationToken.None)
            Check(live.Count >= 6000, "live list from Hugging Face", $"{live.Count} models in {sw.Elapsed.TotalSeconds:0} s: " &
                  String.Join(", ", live.GroupBy(Function(x) x.Author).OrderByDescending(Function(g) g.Count()).Select(Function(g) $"{g.Key} {g.Count()}")))
            ' Personas: built-ins are added once, user personas are kept
            Dim ps As New PersonaService()
            If IO.File.Exists(ps.FilePath) Then IO.File.Delete(ps.FilePath)
            Dim seenFile = IO.Path.Combine(IO.Path.GetDirectoryName(ps.FilePath), "personas-builtin.json")
            If IO.File.Exists(seenFile) Then IO.File.Delete(seenFile)
            IO.File.WriteAllText(ps.FilePath, "[{""Name"":""Helpful Assistant"",""SystemPrompt"":""x""},{""Name"":""My own"",""SystemPrompt"":""y""}]")
            Dim pl = ps.Load()
            Check(pl.Count = PersonaService.BuiltIns().Count + 1 AndAlso pl.Any(Function(x) x.Name = "My own"), "built-in personas added, own ones kept, no duplicate assistant", pl.Count & " personas")
            pl.RemoveAll(Function(x) x.Name.Contains("Chef"))
            ps.Save(pl)
            Check(Not ps.Load().Any(Function(x) x.Name.Contains("Chef")), "a deleted built-in persona does not come back")
            ' Many more picture and video models
            Dim sw2 = Diagnostics.Stopwatch.StartNew()
            Dim allMedia = MediaStudio.Recipes()
            Dim installedCount = allMedia.Where(Function(r) MediaStudio.InstalledVariant(r) IsNot Nothing).Count()
            Dim t1 = sw2.Elapsed.TotalSeconds
            Dim bestMedia = MediaStudio.BestForGpu(Hw(16, 32))
            Check(allMedia.Count >= 700, "picture & video models: about 20x more", $"{allMedia.Count} models ({allMedia.Where(Function(r) r.IsVideo).Count()} video, {allMedia.Where(Function(r) r.Uncensored).Count()} uncensored), {installedCount} installed, checked in {t1:0.0} s")
            Check(t1 < 5, "checking what is installed stays fast", $"{t1:0.00} s")
            Check(allMedia.Where(Function(r) r.Auto).All(Function(r) r.Variants.Count > 0 AndAlso Not String.IsNullOrEmpty(r.Family)), "every community model has files and a family")
            Check(allMedia.Any(Function(r) r.Variants.Any(Function(v) v.Path.Contains("qwen_image_edit_2511_int8_convrot"))) AndAlso
                  allMedia.Any(Function(r) r.Variants.Any(Function(v) v.Path.ToLowerInvariant().Contains("krea2-turbo-int8"))), "ConvRot models like qwen_image_edit_2511 and Krea2-Turbo are listed")
            Check(bestMedia.Count >= 20 AndAlso bestMedia.Count < 400, "Studio 'best for my GPU' stays a short list", bestMedia.Count & " models")
            ' Model pages: description, sample pictures, settings
            For Each id In {"realvisxl-v5", "flux1-dev", "hf-rundiffusion-juggernaut-xl-v9", "wan2.2-i2v-a14b"}
                Dim rr = MediaStudio.Recipes().FirstOrDefault(Function(x) x.Id = id)
                If rr Is Nothing Then Continue For
                Dim inf = Await ModelDetails.GetAsync(rr, False, CancellationToken.None)
                Dim firstImg = False
                If inf.Samples.Count > 0 Then
                    Try
                        firstImg = (Await Downloader.Http.GetByteArrayAsync(inf.Samples(0).Url)).Length > 1000
                    Catch
                    End Try
                End If
                Check(inf.Description.Length > 50 AndAlso (firstImg OrElse rr.IsVideo OrElse rr.Id = "flux1-dev"), $"model page for {rr.Name}",
                      $"{inf.Samples.Count} pictures (first loads: {firstImg}), {inf.Description.Length} chars, likes {inf.Likes}, " &
                      $"civitai: {If(inf.CivitaiUrl, "")} {inf.CivitaiSteps} | author: {inf.AuthorSettings} | {String.Join(" / ", ModelDetails.SettingsLines(rr).Take(2))}")
            Next
            Dim msg = Await ChatAgent.MakeVideoAsync("a cat", Nothing, Sub(t) Return, CancellationToken.None)
            Check(msg.Contains("video model"), "no video model yet: a helpful note instead of an error", msg)
        End If

        If only = "v211" Then
            Console.WriteLine("== 2.11: storyboard, first → last, talking characters, extend, enhance, cast in chat")
            Check(VideoMaker.FramesFor(5, 16, 81) = 81 AndAlso VideoMaker.FramesFor(1.2, 16, 81) = 21 AndAlso VideoMaker.FramesFor(0.05, 16, 81) = 5 AndAlso
                  VideoMaker.FramesFor(9, 16, 81) = 81, "frame counts are 4n+1 and capped",
                  $"{VideoMaker.FramesFor(5, 16, 81)} {VideoMaker.FramesFor(1.2, 16, 81)} {VideoMaker.FramesFor(0.05, 16, 81)}")
            Dim shots = VideoMaker.SplitShots("1. a cat wakes up" & vbCrLf & "- it stretches" & vbLf & "Shot 3: it jumps" & vbCrLf & vbCrLf & "  2) it runs away  " & vbLf & "Πλάνο 5: τέλος")
            Check(shots.SequenceEqual({"a cat wakes up", "it stretches", "it jumps", "it runs away", "τέλος"}), "storyboard shots: one per line, numbers and bullets removed", String.Join(" | ", shots))
            Dim s2v = MediaStudio.Recipes().FirstOrDefault(Function(r) r.Id = "wan2.2-s2v-14b")
            Check(s2v IsNot Nothing AndAlso s2v.IsVideo AndAlso s2v.Can("talk") AndAlso s2v.Parts.Any(Function(p) p.Role = "audio-encoder") AndAlso s2v.Variants.Count >= 5,
                  "talking-video model (Wan 2.2 S2V) with its voice encoder", If(s2v Is Nothing, "missing", String.Join(", ", s2v.Variants.Select(Function(v) v.Label))))
            Dim flf = MediaStudio.Recipes().FirstOrDefault(Function(r) r.Id = "wan2.1-flf2v-14b-720p")
            Check(flf IsNot Nothing AndAlso flf.Can("first-last") AndAlso flf.Parts.Any(Function(p) p.Role = "clip_vision") AndAlso
                  MediaStudio.Recipes().First(Function(r) r.Id = "wan2.2-i2v-a14b").Can("first-last"), "first → last frame models (Wan 2.1 FLF2V, Wan 2.2 I2V)")
            Check(Not MediaStudio.Recipes().Any(Function(r) r.Can("talk") AndAlso (r.Can("create") OrElse r.Can("animate"))), "the talking model is only offered for talking")
            Check(ChatAgent.PickVideoRecipe(False) Is Nothing OrElse Not ChatAgent.PickVideoRecipe(False).Can("talk"), "the chat never picks the talking model for a plain video")

            ' Video helpers on real files (ffmpeg)
            Dim tmp = Path.Combine(Path.GetTempPath(), "lm-v211")
            If Directory.Exists(tmp) Then Directory.Delete(tmp, True)
            Directory.CreateDirectory(tmp)
            Dim ff = Await VideoTools.EnsureFfmpegAsync(Nothing, CancellationToken.None)
            Dim mk = Sub(cmd As String)
                         Using p = Diagnostics.Process.Start(New Diagnostics.ProcessStartInfo(ff, "-hide_banner -loglevel error -y " & cmd) With {.UseShellExecute = False, .RedirectStandardError = True})
                             p.StandardError.ReadToEnd()
                             p.WaitForExit()
                         End Using
                     End Sub
            Dim a = Path.Combine(tmp, "a.webm"), b = Path.Combine(tmp, "b.webm"), snd = Path.Combine(tmp, "voice.wav")
            mk($"-f lavfi -i testsrc=size=64x48:rate=16:duration=2 -c:v libvpx-vp9 -b:v 200k ""{a}""")
            mk($"-f lavfi -i testsrc2=size=96x64:rate=16:duration=1 -c:v libvpx-vp9 -b:v 200k ""{b}""")
            mk($"-f lavfi -i sine=frequency=440:duration=7 -ar 44100 ""{snd}""")
            Dim ia = Await VideoTools.InfoAsync(a, CancellationToken.None)
            Check(ia.Width = 64 AndAlso ia.Height = 48 AndAlso Math.Abs(ia.Fps - 16) < 0.01 AndAlso Math.Abs(ia.Seconds - 2) < 0.2 AndAlso Not ia.HasAudio,
                  "video size, frame rate and length are read", $"{ia.Width}x{ia.Height} {ia.Fps} fps {ia.Seconds:0.00}s audio={ia.HasAudio}")
            Dim lastPng = Await VideoTools.LastFrameAsync(a, CancellationToken.None)
            Check(File.Exists(lastPng) AndAlso New FileInfo(lastPng).Length > 100, "last frame saved (start of the next shot)", lastPng)
            Dim joined = Path.Combine(tmp, "joined.mp4")
            Await VideoTools.JoinAsync({a, b}, joined, True, Nothing, CancellationToken.None)
            Dim ij = Await VideoTools.InfoAsync(joined, CancellationToken.None)
            Check(ij.Width = 64 AndAlso ij.Height = 48 AndAlso Math.Abs(ij.Seconds - 47 / 16.0) < 0.15, "clips of different sizes joined (repeated first frame dropped)",
                  $"{ij.Width}x{ij.Height} {ij.Seconds:0.000}s (expected {47 / 16.0:0.000}s)")
            Dim piece = Path.Combine(tmp, "piece.wav")
            Await VideoTools.CutAudioAsync(snd, 5, 5, piece, CancellationToken.None)
            Dim ip = Await VideoTools.InfoAsync(piece, CancellationToken.None)
            Check(Math.Abs(ip.Seconds - 2) < 0.1, "last 2 s of a 7 s recording cut for the talking model", $"{ip.Seconds:0.00}s")
            Dim enh = Path.Combine(tmp, "enh.mp4")
            Await VideoTools.EnhanceAsync(a, Nothing, True, True, enh, Nothing, CancellationToken.None)
            Dim ie = Await VideoTools.InfoAsync(enh, CancellationToken.None)
            Check(ie.Width = 128 AndAlso ie.Height = 96 AndAlso Math.Abs(ie.Fps - 32) < 0.01, "enhance: twice the size and twice the frame rate", $"{ie.Width}x{ie.Height} {ie.Fps} fps {ie.Seconds:0.00}s")
            ' with sound: the sound is kept
            Dim withSound = Path.Combine(tmp, "withsound.mp4")
            Await VideoTools.AddAudioAsync(joined, snd, False, 1.0, withSound, Nothing, CancellationToken.None)
            Dim enh2 = Path.Combine(tmp, "enh2.mp4")
            Await VideoTools.EnhanceAsync(withSound, Nothing, False, True, enh2, Nothing, CancellationToken.None)
            Dim ie2 = Await VideoTools.InfoAsync(enh2, CancellationToken.None)
            Check(ie2.HasAudio AndAlso ie2.Width = 64 AndAlso Math.Abs(ie2.Fps - 32) < 0.01, "smoother only: same size, sound kept", $"{ie2.Width}x{ie2.Height} {ie2.Fps} fps audio={ie2.HasAudio}")

            ' AI enlarger frame by frame (Real-ESRGAN with sd-cli)
            Dim up = MediaStudio.Recipes().FirstOrDefault(Function(r) r.Id = "upscale-realesrgan")
            If up IsNot Nothing Then
              Try
                Await MediaStudio.DownloadAsync(up, up.Variants(0), Sub(p, t) Return, CancellationToken.None)
                Dim tiny = Path.Combine(tmp, "tiny.webm")
                mk($"-f lavfi -i testsrc=size=64x48:rate=8:duration=0.5 -c:v libvpx-vp9 -b:v 200k ""{tiny}""")
                Dim outAi = Await VideoMaker.EnhanceAsync(tiny, up, True, False, Sub(p, t) Return, CancellationToken.None)
                Dim iai = Await VideoTools.InfoAsync(outAi, CancellationToken.None)
                Check(iai.Width = 128 AndAlso iai.Height = 96 AndAlso iai.Seconds > 0.3, "enhance with the AI enlarger, frame by frame", $"{outAi} {iai.Width}x{iai.Height} {iai.Seconds:0.00}s")
                Check(Not Directory.GetFiles(MediaStudio.OutputFolder, "up_*.png").Any(), "no frame files left in the outputs folder")
              Catch ex As Exception
                Console.WriteLine("  SKIP AI enlarger (engine not available here): " & ex.Message)
              End Try
            End If

            ' Cast in the chat: @Name gets the description; no picture model → a note, not an error
            Dim castList = CastLibrary.Load()
            castList.RemoveAll(Function(m) m.Name = "Zoe")
            Dim zoe As New CastLibrary.CastMember With {.Name = "Zoe", .Description = "a girl with curly black hair and a yellow raincoat"}
            castList.Add(zoe)
            CastLibrary.Save(castList)
            CastLibrary.AddImage(zoe, lastPng)
            CastLibrary.Save(castList)
            Dim inv = CastLibrary.Involved("draw @Zoe in the rain", New List(Of CastLibrary.CastMember)())
            Check(inv.Count = 1 AndAlso CastLibrary.ComposePrompt("@Zoe jumps in a puddle", inv).Contains("yellow raincoat"), "@Name in a chat request brings the character's look",
                  CastLibrary.ComposePrompt("@Zoe jumps in a puddle", inv))
            Check(CastLibrary.ComposePrompt("Zoe jumps in a puddle", inv).Contains("Character: Zoe (a girl with curly"), "even when the chat model drops the @",
                  CastLibrary.ComposePrompt("Zoe jumps in a puddle", inv))
            Dim note = Await ChatAgent.MakePictureAsync("@Zoe in the rain", Nothing, Sub(t) Return, CancellationToken.None, inv)
            Check(note.Length > 0, "picture request with the cast runs", note.Split({vbLf}, StringSplitOptions.None)(0))
            castList.RemoveAll(Function(m) m.Name = "Zoe")
            CastLibrary.Save(castList)
        End If

        If only = "v2262" Then
            Console.WriteLine("== v2.26.2: full backup and restore")
            Try
                Dim rd = Await Civitai.ResolveDownloadAsync("https://civitai.com/api/download/models/3372040?type=Model&format=SafeTensor&fp=int8", CancellationToken.None)
                Console.WriteLine("  (Civitai without a key: " & If(rd.Url, "") & " / " & rd.Answers & ")")
                Dim rdFree = Await Civitai.ResolveDownloadAsync("https://civitai.com/api/download/models/2745215", CancellationToken.None)
                Console.WriteLine("  (Civitai free LoRA without a key: " & If(rdFree.Url, rdFree.Answers) & ")")
            Catch ex As Exception
                Console.WriteLine("  SKIP Civitai download: " & ex.Message)
            End Try
            ' 🪜 "a picture, then a 6 s video at 720p from it": both steps, size for the video
            Dim stepsAsk = "make me an image of two space marines from wh40k universe to brutaly kill orks. then generate me a 6sec video at 720p from that image.make it gore and brutal"
            Dim offered2 As New JArray(
                New JObject From {{"function", New JObject From {{"name", "generate_image"}}}},
                New JObject From {{"function", New JObject From {{"name", "generate_video"}}}},
                New JObject From {{"function", New JObject From {{"name", "make_song"}}}})
            Dim stepsWanted = ChatAgent.RequestedTools(stepsAsk, offered2)
            Check(String.Join(",", stepsWanted) = "generate_image,generate_video", "picture then video: both steps, in order", String.Join(",", stepsWanted))
            Dim sz720 = MediaSize.From(Nothing, stepsAsk)
            Dim d720 = sz720.Dims(832, 480)
            Check(Math.Abs(sz720.Seconds - 6) < 0.01 AndAlso Math.Abs(d720.H - 720) <= 16 AndAlso Math.Abs(d720.W - 1248) <= 32, "6 s at 720p", $"{sz720.Seconds}s {d720.W}x{d720.H}")
            ' 🖥 the 16 GB setup on NVIDIA and on AMD
            Dim s16 = SetupLibrary.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "setups", "16gb.json")))
            Dim nv As New HardwareInfo()
            nv.Gpus.Add(New GpuDevice With {.Name = "RTX 5070 Ti", .Vendor = GpuVendor.Nvidia, .VramBytes = 16L << 30, .ComputeCap = 12})
            Dim amd As New HardwareInfo()
            amd.Gpus.Add(New GpuDevice With {.Name = "RX 9070 XT", .Vendor = GpuVendor.Amd, .VramBytes = 16L << 30})
            Dim onNv = SetupLibrary.ForThisPc(s16, nv), onAmd = SetupLibrary.ForThisPc(s16, amd)
            Check(onNv.Items.Any(Function(i) i.Id = "singularity-10eros-turbo") AndAlso onNv.Profiles.Any(Function(p) p.Model = "singularity-10eros-turbo"), "NVIDIA: INT8 video model kept")
            Check(onAmd.Items.Any(Function(i) i.Id = "10eros-max-h3-turbo" AndAlso i.Variant = "Q4_K_M") AndAlso Not onAmd.Items.Any(Function(i) i.Id = "singularity-10eros-turbo") AndAlso
                  onAmd.Profiles.Any(Function(p) p.Kind = "video" AndAlso p.Model = "10eros-max-h3-turbo"), "AMD: GGUF video model, profile follows")
            Check(Not s16.Items.Any(Function(i) i.Kind = "civitai") AndAlso s16.Profiles.Any(Function(p) p.Kind = "edit" AndAlso p.Model = "qwen-image-edit-2511") AndAlso s16.Items.Any(Function(i) i.Id = "qwen-image-edit-2511") AndAlso s16.Items.Where(Function(i) i.Kind = "lora").Count() = 4, "16 GB setup: no Civitai models, edit = Qwen-Image Edit 2511, 4 LoRAs")
            Check(onAmd.Profiles.Any(Function(p) p.Kind = "picture" AndAlso p.Model.EndsWith("v15")) AndAlso onAmd.Items.Any(Function(i) i.Id.EndsWith("v15") AndAlso i.Variant = "Q6_K") AndAlso
                  onNv.Items.Any(Function(i) i.Id.EndsWith("v16") AndAlso i.Variant = "INT8 ConvRot"), "picture: SNOFS v16 INT8 on NVIDIA, v15 Q6_K on AMD")
            Dim hw12 As New HardwareInfo() With {.RamBytes = 32L << 30}
            hw12.Gpus.Add(New GpuDevice With {.Name = "RTX 4070", .Vendor = GpuVendor.Nvidia, .VramBytes = 12L << 30})
            Dim hw12low As New HardwareInfo() With {.RamBytes = 16L << 30}
            hw12low.Gpus.Add(New GpuDevice With {.Name = "RTX 4070", .Vendor = GpuVendor.Nvidia, .VramBytes = 12L << 30})
            nv.RamBytes = 32L << 30
            Check(SetupLibrary.TierFor(hw12) = "12gb" AndAlso SetupLibrary.TierFor(hw12low) = "8gb" AndAlso SetupLibrary.TierFor(nv) = "16gb", "tiers: 12 GB card → 12gb, low RAM → 8gb, 16 GB → 16gb")
            Dim b50 As New HardwareInfo()
            b50.Gpus.Add(New GpuDevice With {.Name = "NVIDIA GeForce RTX 5070 Ti", .Vendor = GpuVendor.Nvidia, .VramBytes = 16L << 30, .ComputeCap = 12})
            Dim b50old As New HardwareInfo() With {.CudaDriverVersion = 12.8}
            b50old.Gpus.Add(New GpuDevice With {.Name = "NVIDIA GeForce RTX 5070 Ti", .Vendor = GpuVendor.Nvidia, .VramBytes = 16L << 30, .ComputeCap = 12})
            Dim a40 As New HardwareInfo() With {.CudaDriverVersion = 12.8}
            a40.Gpus.Add(New GpuDevice With {.Name = "NVIDIA GeForce RTX 4070", .Vendor = GpuVendor.Nvidia, .VramBytes = 12L << 30, .ComputeCap = 8.9})
            Check(LlamaEngine.AutoVariant(b50) = "cuda13" AndAlso LlamaEngine.AutoVariant(b50old) = "cuda12" AndAlso LlamaEngine.AutoVariant(a40) = "cuda12",
                  "RTX 50 → CUDA 13 (CUDA 12 only with a driver too old for 13)", $"{LlamaEngine.AutoVariant(b50)} {LlamaEngine.AutoVariant(b50old)} {LlamaEngine.AutoVariant(a40)}")
            ' 🛡 Standard content: official models, profiles follow; Uncensored: as made
            For Each tierFile In {"16gb", "12gb", "8gb"}
                Dim stX = SetupLibrary.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "setups", tierFile & ".json")))
                For Each hwX In {nv, amd}
                    Dim std = SetupLibrary.ForThisPc(stX, hwX, False)
                    Dim unc = SetupLibrary.ForThisPc(stX, hwX, True)
                    Dim stdOk = Not std.Items.Any(Function(i) i.Kind = "media" AndAlso MediaStudio.Recipes().FirstOrDefault(Function(r) r.Id = i.Id)?.Uncensored = True) AndAlso
                                std.Items.All(Function(i) i.Kind <> "media" OrElse MediaStudio.Recipes().Any(Function(r) r.Id = i.Id)) AndAlso
                                std.Profiles.All(Function(p) std.Items.Any(Function(i) i.Id = p.Model)) AndAlso
                                std.Items.Any(Function(i) i.Kind = "llm" AndAlso i.MainChat AndAlso Not i.Repo.ToLowerInvariant().Contains("heretic") AndAlso Not i.Repo.ToLowerInvariant().Contains("abliterated"))
                    Dim uncOk = unc.Profiles.All(Function(p) unc.Items.Any(Function(i) i.Id = p.Model)) AndAlso
                                std.Profiles.All(Function(p) p.Id.StartsWith("std-")) AndAlso Not unc.Profiles.Any(Function(p) p.Id.StartsWith("std-")) AndAlso
                                std.Defaults.Values.All(Function(v) v.StartsWith("std-"))
                    Check(stdOk AndAlso uncOk, $"{tierFile} {If(hwX Is nv, "NVIDIA", "AMD")}: Standard has only official models, profiles follow",
                          String.Join(", ", std.Items.Select(Function(i) If(i.Id <> "", i.Id & " " & i.Variant, i.Repo))))
                Next
            Next
            Dim s8 = SetupLibrary.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "setups", "8gb.json")))
            Check(s8.Items.All(Function(i) i.NotNvidia Is Nothing AndAlso (i.Kind <> "media" OrElse MediaStudio.Recipes().Any(Function(r) r.Id = i.Id))) AndAlso
                  s8.Profiles.All(Function(p) s8.Items.Any(Function(i) i.Id = p.Model)), "8 GB setup: GGUF only, every profile has its model")
            Check(MediaStudio.Recipes().Any(Function(r) r.Id = "10eros-max-h3-turbo") AndAlso MediaStudio.Recipes().Any(Function(r) r.Id = "hf-fronyax-krea2-edit-snofs-merge-krea2editsnofsmerge-v15") AndAlso
                  AudioStudio.Models().Any(Function(m) m.Id = "yue2-3b-bf16"), "16 GB setup models are all in the lists")
            Try
                Dim found = Await Civitai.GetVersionAsync(3372040, CancellationToken.None)
                Check(found.Version IsNot Nothing AndAlso found.Version.Files.Any(Function(f) f.Name = "NoctQ_V4_int8_convrot.safetensors") AndAlso Civitai.GroupFor(found.Version.BaseModel).Template IsNot Nothing,
                      "Noct Q V4 found on Civitai, file and family known", found.Version?.BaseModel)
            Catch ex As Exception
                Console.WriteLine("  SKIP Civitai: " & ex.Message)
            End Try
            ' 🧩 LoRAs the engine can't map: renamed when they are transformer layers, else left out
            Dim mkSt = Function(name As String, keys As String()) As String
                           Dim f = Path.Combine(Path.GetTempPath(), name & ".safetensors")
                           Dim h As New JObject()
                           Dim off = 0
                           For Each k In keys
                               h(k) = New JObject From {{"dtype", "F32"}, {"shape", New JArray(1)}, {"data_offsets", New JArray(off, off + 4)}}
                               off += 4
                           Next
                           Dim hb = Encoding.UTF8.GetBytes(h.ToString(Newtonsoft.Json.Formatting.None))
                           Using fs = File.Create(f)
                               fs.Write(BitConverter.GetBytes(CLng(hb.Length)), 0, 8)
                               fs.Write(hb, 0, hb.Length)
                               fs.Write(New Byte(off - 1) {}, 0, off)
                           End Using
                           Return f
                       End Function
            Dim okLora = mkSt("lm-ok", {"diffusion_model.blocks.0.attn.q.lora_A.weight", "diffusion_model.blocks.0.attn.q.lora_B.weight"})
            Dim before = File.ReadAllBytes(okLora)
            Check(LoraKeyFix.Prepare(okLora) AndAlso File.ReadAllBytes(okLora).SequenceEqual(before), "LoRA with engine names: untouched")
            Dim peft = mkSt("lm-peft", {"base_model.model.blocks.0.attn.q.lora_A.weight", "base_model.model.blocks.0.attn.q.lora_B.weight"})
            Check(LoraKeyFix.Prepare(peft) AndAlso File.ReadAllText(peft).Contains("diffusion_model.blocks.0.attn.q.lora_A.weight") AndAlso
                  File.Exists(Path.Combine(Path.GetTempPath(), "_original", "lm-peft.safetensors")), "PEFT-named LoRA renamed, original kept")
            Dim foreign = mkSt("lm-foreign", {"something.else.weight"})
            Check(Not LoraKeyFix.Prepare(foreign), "LoRA with nothing the engine can use: left out")
            Check(LoraKeyFix.Prepare(mkSt("lm-kohya", {"lora_unet_blocks_0_attn_q.lora_down.weight"})), "kohya LoRA: fine")
            For Each f In {okLora, peft, foreign, Path.Combine(Path.GetTempPath(), "_original", "lm-peft.safetensors")}
                Try : File.Delete(f) : Catch : End Try
            Next
            ' 🎵 music editions, and models added from Hugging Face
            Check({"minimax-music3", "minimax-music3-q4", "minimax-music3-q6", "minimax-music3-bf16", "yue2-3b", "yue2-3b-bf16"}.All(Function(id) AudioStudio.Models().Any(Function(m) m.Id = id)),
                  "all music editions listed")
            Dim um = AudioStudio.AddUserModel(New AudioModel With {.Id = "hf:test/x.gguf", .Name = "Test", .Kind = "music",
                     .Model = New MediaFile With {.Repo = "test/x", .Path = "x.gguf", .Size = 1}, .Mmproj = New MediaFile With {.Repo = "test/x", .Path = "mmproj.gguf", .Size = 1}})
            Check(um.IsUser AndAlso AudioStudio.Models().Where(Function(m) m.Id = "hf:test/x.gguf").Count() = 1, "user music model added")
            AudioStudio.RemoveUserModel(um)
            Check(Not AudioStudio.Models().Any(Function(m) m.Id = "hf:test/x.gguf"), "user music model removed")
            ' 🔎 LoRAs added from a file are looked up on Civitai by their hash (an unknown file: looked up once, no link)
            Dim fakeLora = Path.Combine(LoraLibrary.Folder, "lm-test-unknown.safetensors")
            File.WriteAllBytes(fakeLora, Encoding.UTF8.GetBytes("not a real lora " & Guid.NewGuid().ToString()))
            Try
                Await Civitai.IdentifyLorasAsync(CancellationToken.None)
                Dim fl = LoraLibrary.All().First(Function(x) x.Name = "lm-test-unknown")
                Check(fl.LookedUp AndAlso String.IsNullOrEmpty(fl.Url), "unknown LoRA: looked up once, no link")
            Catch ex As Exception
                Console.WriteLine("  SKIP Civitai lookup: " & ex.Message)
            End Try
            File.Delete(fakeLora)
            ' 🎵 "generate music … by cloning this voice" is a song, sung with that voice
            Dim offeredTools As New JArray(
                New JObject From {{"function", New JObject From {{"name", "make_song"}}}},
                New JObject From {{"function", New JObject From {{"name", "clone_voice"}}}},
                New JObject From {{"function", New JObject From {{"name", "generate_video"}}}})
            Dim ask = "generate music about Warhammer 40k Space marines with Greek Lyrics. do not convert to greek names and factions of Space Marines by cloning this voice i attach here"
            Check(ChatAgent.RequestedTool(ask, offeredTools) = "make_song", "music with a cloned voice → make_song", ChatAgent.RequestedTool(ask, offeredTools))
            Check(ChatAgent.RequestedTool("clone this voice and say: good morning", offeredTools) = "clone_voice", "a spoken clip stays clone_voice")
            Check(ChatAgent.RequestedTool("φτιάξε ένα τραγούδι για τη θάλασσα", offeredTools) = "make_song", "Greek song request")
            Dim secs = ChatAgent.SongSections("[verse]" & vbLf & "line one" & vbLf & "line two" & vbLf & vbLf & "[chorus]" & vbLf & "For the Emperor" & vbLf & "[verse]" & vbLf & "three")
            Check(secs.Count = 3 AndAlso secs(1) = "For the Emperor" AndAlso Not secs.Any(Function(x) x.Contains("[")), "lyrics split at their tags", String.Join(" | ", secs))
            Dim root = AppPaths.Roaming
            AppCore.Settings.CivitaiApiKey = "test-key-123"
            AppCore.SaveSettings()
            Directory.CreateDirectory(Path.Combine(root, "Voices"))
            File.WriteAllText(Path.Combine(root, "Voices", "bk-test.txt"), "voice")
            Directory.CreateDirectory(Path.Combine(root, "LibraryThumbs"))
            File.WriteAllText(Path.Combine(root, "LibraryThumbs", "skip.jpg"), "x")
            File.WriteAllText(Path.Combine(root, "Voices", "model.safetensors"), "big")
            Dim zip = Path.Combine(Path.GetTempPath(), "lm-test" & BackupService.Extension)
            Dim st As New SetupFile With {.Name = "test"}
            Dim n = BackupService.Export(zip, st)
            Dim names As List(Of String)
            Using z = System.IO.Compression.ZipFile.OpenRead(zip)
                names = z.Entries.Select(Function(e) e.FullName).ToList()
            End Using
            Check(n > 0 AndAlso names.Contains("settings.json") AndAlso names.Contains("Voices/bk-test.txt") AndAlso names.Contains("_setup/setup.json") AndAlso
                  Not names.Any(Function(x) x.StartsWith("LibraryThumbs") OrElse x.EndsWith(".safetensors")), "backup has settings, voices and the model list, no thumbnails or model files", String.Join(",", names.Take(12)))
            Check(BackupService.Inspect(zip).Value(Of String)("app") = "LocalMind", "backup is recognised")
            ' change things, then restore
            File.WriteAllText(Path.Combine(root, "Voices", "bk-test.txt"), "changed")
            Dim js = File.ReadAllText(Path.Combine(root, "settings.json")).Replace("test-key-123", "other")
            File.WriteAllText(Path.Combine(root, "settings.json"), js)
            BackupService.ScheduleRestore(zip)
            Check(BackupService.ApplyPendingRestore(), "restore runs")
            Check(File.ReadAllText(Path.Combine(root, "settings.json")).Contains("test-key-123"), "API key is back")
            Check(File.ReadAllText(Path.Combine(root, "Voices", "bk-test.txt")) = "voice", "files are back")
            Check(File.ReadAllText(Path.Combine(root.TrimEnd(Path.DirectorySeparatorChar) & "-before-restore", "Voices", "bk-test.txt")) = "changed", "old data kept")
            Dim ps = BackupService.TakePendingSetup()
            Check(ps IsNot Nothing AndAlso ps.Name = "test" AndAlso BackupService.TakePendingSetup() Is Nothing, "model list offered once")
            Dim bad = Path.Combine(Path.GetTempPath(), "lm-bad.zip")
            If File.Exists(bad) Then File.Delete(bad)
            Using z = System.IO.Compression.ZipFile.Open(bad, System.IO.Compression.ZipArchiveMode.Create)
                z.CreateEntry("x.txt")
            End Using
            Dim refused = False
            Try : BackupService.ScheduleRestore(bad) : Catch ex As InvalidDataException : refused = True : End Try
            Check(refused, "a zip that isn't a backup is refused")
            Return
        End If

        If only = "v226" Then
            Console.WriteLine("== v2.26: recommended setups, pictures of every type")
            For Each tier In {"8gb", "12gb", "16gb"}
                Dim f = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "setups", tier & ".json")
                Dim st = SetupLibrary.Parse(File.ReadAllText(f))
                Dim missing = st.Items.Where(Function(i) (i.Kind = "media" AndAlso Not MediaStudio.Recipes().Any(Function(r) r.Id = i.Id)) OrElse
                                                         (i.Kind = "audio" AndAlso Not AudioStudio.Models().Any(Function(m) m.Id = i.Id))).Select(Function(i) i.Id).ToList()
                Check(missing.Count = 0 AndAlso st.Profiles.Count = 5 AndAlso st.Defaults.Count = 5 AndAlso st.Items.Any(Function(i) i.Kind = "llm" AndAlso i.MainChat),
                      tier & " setup: every model is in the lists, 5 profiles with defaults", String.Join(",", missing))
                Dim hw8 As New HardwareInfo()
                For Each it In st.Items.Where(Function(i) i.Kind = "media")
                    Dim r = MediaStudio.Recipes().First(Function(x) x.Id = it.Id)
                    Check(SetupLibrary.VariantFor(r, it.Variant, hw8) IsNot Nothing, "  edition chosen for " & it.Id)
                Next
                Dim back = SetupLibrary.Parse(SetupLibrary.ToJson(st))
                Check(back.Items.Count = st.Items.Count AndAlso back.Profiles(0).Kind = st.Profiles(0).Kind, tier & " setup writes and reads back")
            Next
            Dim exported = SetupLibrary.ExportSettings()
            Check(exported("ContextSize") IsNot Nothing AndAlso exported("CivitaiApiKey") Is Nothing AndAlso exported("LanPin") Is Nothing AndAlso exported("ModelsFolder") Is Nothing,
                  "settings export leaves keys, PINs and folders out")
            Check(Civitai.StillUrl("https://image.civitai.com/xG1nkqKTMzGDvpLrqFT7WA/7c97a036-3dde/original=true/150160064.mp4") =
                  "https://image.civitai.com/xG1nkqKTMzGDvpLrqFT7WA/7c97a036-3dde/anim=false,transcode=true,width=450,optimized=true/150160064.jpeg", "video preview → still picture URL")
            ' WebP → PNG for pictures (needs ffmpeg; skipped where it is blocked)
            Try
                Dim webp = Path.Combine(Path.GetTempPath(), "lm-pic.webp")
                Await VideoTools.FfmpegAsync($"-hide_banner -loglevel error -y -f lavfi -i color=c=red:size=64x48 -frames:v 1 ""{webp}""", CancellationToken.None)
                Dim png = ImageTools.AsPng(webp)
                Check(png.EndsWith(".png") AndAlso File.Exists(png) AndAlso ImageTools.IsPicture(webp) AndAlso ImageTools.IsPictureOrClip("a.webm"), "WebP turned into PNG", png)
            Catch ex As Exception
                Console.WriteLine("  SKIP WebP (ffmpeg not available here): " & ex.Message)
            End Try
            Return
        End If

        If only = "v224" Then
            Console.WriteLine("== v2.24: sizes from the chat, profiles")
            Dim sz = MediaSize.From(Nothing, "generate me a video of 3 secons at 0.2 mp of a bird flying")
            Check(Math.Abs(sz.Seconds - 3) < 0.01 AndAlso Math.Abs(sz.Megapixels - 0.2) < 0.001, "3 seconds, 0.2 MP read from the message", $"{sz.Seconds} s {sz.Megapixels} MP")
            Dim wh = sz.Dims(832, 480)
            Check(wh.W Mod 32 = 0 AndAlso wh.H Mod 32 = 0 AndAlso Math.Abs(wh.W * wh.H / 1_000_000.0 - 0.2) < 0.03 AndAlso wh.W > wh.H, "0.2 MP keeps the shape", $"{wh.W}x{wh.H}")
            Dim r As New MediaRecipe With {.Frames = 121, .Fps = 24}
            Dim fr = sz.FramesFor(r)
            Check(fr Mod 4 = 1 AndAlso Math.Abs(fr / 24.0 - 3) < 0.2, "3 s at 24 fps", fr.ToString())
            Dim gr = MediaSize.From(Nothing, "φτιάξε βίντεο 5 δευτερόλεπτα")
            Check(Math.Abs(gr.Seconds - 5) < 0.01, "Greek seconds", gr.Seconds.ToString())
            Dim none = MediaSize.From(Nothing, "make a video of a cat")
            Check(none.Seconds = 0 AndAlso none.Dims(832, 480).W = 832 AndAlso none.FramesFor(r) = 121, "defaults kept")
            Dim toolArgs As New JObject From {{"seconds", 2}, {"megapixels", 1}}
            Dim fromArgs = MediaSize.From(toolArgs, "10 seconds")
            Check(fromArgs.Seconds = 2 AndAlso fromArgs.Megapixels = 1, "tool arguments win")
            Dim prof As New MediaProfile With {.Triggers = "ohwx style", .Positive = "cinematic, 35mm", .DefaultPrompt = "a quiet lake", .Negative = "blurry"}
            Dim c1 = ProfileLibrary.Compose(prof, "a red fox", "low quality")
            Check(c1.Prompt = "a red fox, ohwx style, cinematic, 35mm" AndAlso c1.Negative = "blurry", "profile adds triggers and positive", c1.Prompt)
            Dim c2 = ProfileLibrary.Compose(prof, "", "low quality")
            Check(c2.Prompt.StartsWith("a quiet lake"), "default prompt when none given", c2.Prompt)
            prof.Negative = ""
            Check(ProfileLibrary.Compose(prof, "x", "low quality").Negative = "low quality", "model's negative when the profile has none")
            Check(ProfileLibrary.Compose(Nothing, "x", "n").Prompt = "x", "no profile: unchanged")
            ' INT8 settings only in the file's metadata → per-layer .comfy_quant tensors (in place and by copy)
            For Each roomy In {True, False}
                Dim qf = Path.Combine(Path.GetTempPath(), $"lm-quant-{roomy}.safetensors")
                Dim layersJson = "{""format_version"": ""1.0"", ""layers"": {""blocks.0.fc"": {""format"": ""int8_tensorwise"", ""convrot"": true, ""convrot_groupsize"": 256}, ""blocks.1.fc"": {""format"": ""int8_tensorwise"", ""convrot"": true, ""convrot_groupsize"": 256}}}"
                Dim hdrObj As New JObject From {
                    {"__metadata__", New JObject From {{"format", "pt"}, {"_quantization_metadata", If(roomy, layersJson, "{""layers"": {""blocks.0.fc"": {""format"": ""int8_tensorwise""}}}")}}},
                    {"blocks.0.fc.weight", New JObject From {{"dtype", "I8"}, {"shape", New JArray(2, 4)}, {"data_offsets", New JArray(0, 8)}}},
                    {"blocks.0.fc.weight_scale", New JObject From {{"dtype", "F32"}, {"shape", New JArray(2, 1)}, {"data_offsets", New JArray(8, 16)}}},
                    {"blocks.1.fc.weight", New JObject From {{"dtype", "I8"}, {"shape", New JArray(2, 4)}, {"data_offsets", New JArray(16, 24)}}}}
                Dim hb = Text.Encoding.UTF8.GetBytes(hdrObj.ToString(If(roomy, Newtonsoft.Json.Formatting.Indented, Newtonsoft.Json.Formatting.None)))
                Using fsw As New FileStream(qf, FileMode.Create)
                    fsw.Write(BitConverter.GetBytes(CLng(hb.Length)), 0, 8)
                    fsw.Write(hb, 0, hb.Length)
                    For i = 0 To 23
                        fsw.WriteByte(CByte(i))
                    Next
                End Using
                Dim origLen = New FileInfo(qf).Length
                Check(QuantMetaFix.EnsureComfyQuantTensors(qf), "metadata settings turned into tensors (" & If(roomy, "in place", "copy") & ")")
                Dim bytes = File.ReadAllBytes(qf)
                Dim hl = BitConverter.ToInt64(bytes, 0)
                Dim nh = JObject.Parse(Text.Encoding.UTF8.GetString(bytes, 8, CInt(hl)))
                Dim cq = nh("blocks.0.fc.comfy_quant")
                Dim ds = 8 + hl
                Dim cfgText = If(cq Is Nothing, "", Text.Encoding.UTF8.GetString(bytes, CInt(ds + cq("data_offsets")(0).Value(Of Long)()), CInt(cq("data_offsets")(1).Value(Of Long)() - cq("data_offsets")(0).Value(Of Long)())))
                Check(cq IsNot Nothing AndAlso JObject.Parse(cfgText).Value(Of String)("format") = "int8_tensorwise" AndAlso
                      bytes(CInt(ds + 9)) = 9 AndAlso ConvRotFix.OriginalLength(qf) = origLen AndAlso nh("__metadata__")?("_quantization_metadata") Is Nothing,
                      "tensor reads back, data unchanged, original size kept", cfgText)
                Check(Not QuantMetaFix.EnsureComfyQuantTensors(qf), "second time: nothing to do")
                File.Delete(qf)
                File.Delete(ConvRotFix.MarkerPath(qf))
            Next
            Dim tl2 As New JArray()
            For Each n In {"generate_image", "generate_video", "extend_video"}
                tl2.Add(New JObject From {{"type", "function"}, {"function", New JObject From {{"name", n}}}})
            Next
            Check(ChatAgent.RequestedTool("extend generated video by 6 seconds.this bird now fly to the moon", tl2) = "extend_video", "extend request", ChatAgent.RequestedTool("extend generated video by 6 seconds.this bird now fly to the moon", tl2))
            Check(ChatAgent.RequestedTool("generate a 6 sec video of a bird flying", tl2) = "generate_video", "new video request")
            Check(ChatAgent.RequestedTool("change the sky in that picture to orange", tl2) = "generate_image", "edit request goes to the picture tool")
            Dim six = MediaSize.From(Nothing, "generate a 6 sec video of a bird flying")
            Check(Math.Abs(six.Seconds - 6) < 0.01, "6 sec", six.Seconds.ToString())
            Return
        End If

        If only = "v223" Then
            Console.WriteLine("== v2.23: personas from chat, step order, descriptions")
            Dim ask = "your persona is image prompt writer and you will generate me an image of a tree on a mountain.after you do that your persona is video prompt writer and by using that image create an earthquake that will destroy the mountain"
            Dim names = ChatAgent.PersonasNamed(ask)
            Check(names.Count = 2 AndAlso names(0) = "image prompt writer" AndAlso names(1) = "video prompt writer", "two personas found in order", String.Join(" | ", names))
            Dim tl As New Newtonsoft.Json.Linq.JArray()
            For Each n In {"generate_image", "generate_video"}
                tl.Add(New Newtonsoft.Json.Linq.JObject From {{"type", "function"}, {"function", New Newtonsoft.Json.Linq.JObject From {{"name", n}}}})
            Next
            Check(ChatAgent.RequestedTool(ask, tl) = "generate_image", "first step is the picture", ChatAgent.RequestedTool(ask, tl))
            Check(ChatAgent.RequestedTool("draw me a cat and then make a video of it", tl) = "generate_image", "picture before video")
            Check(ChatAgent.RequestedTool("make a video of this picture", tl) = "generate_video", "tie keeps video first")
            Dim g = ChatAgent.PersonasNamed("η περσόνα σου είναι σεναριογράφος και γράψε μου κάτι")
            Check(g.Count = 1 AndAlso g(0) = "σεναριογράφος", "greek persona", String.Join("|", g))
            Dim isNew As Boolean
            Dim p1 = ChatAgent.FindOrMakePersona("simple teacher", isNew)
            Check(p1 IsNot Nothing AndAlso Not isNew AndAlso p1.Name.Contains("Simple Teacher"), "finds saved persona", p1?.Name)
            Dim p2 = ChatAgent.FindOrMakePersona("an image prompt writer", isNew)
            Check(p2 IsNot Nothing AndAlso isNew AndAlso p2.Name = "🎭 Image prompt writer", "makes new role", p2?.Name)
            Dim d = ModelDetails.PlainText("<p>Method</p><video controls autoplay><source src=""a.mp4"" type=""video/mp4"">Your browser does not support the video tag.</video>" & vbLf & "    <video src=x>Your browser does not support the video tag.</video><p>End</p>")
            Check(Not d.Contains("browser") AndAlso d.Contains("Method") AndAlso d.Contains("End"), "video tags removed", d.Replace(vbCrLf, "/"))
            Dim d2 = ModelDetails.PlainText("Text &lt;video&gt; Your browser does not support the video tag. more")
            Check(Not d2.Contains("browser"), "fallback text removed", d2)
            ' int8 scales stored as [N, 1]: the engine wants [N]
            Dim sf = Path.Combine(Path.GetTempPath(), "lm-shape-test.safetensors")
            Dim hdr = "{""blocks.9.mlp.fc1.weight_scale"":{""dtype"":""F32"",""shape"":[4,1],""data_offsets"":[0,16]},""blocks.9.mlp.fc1.weight"":{""dtype"":""I8"",""shape"":[4,2],""data_offsets"":[16,24]}}"
            Dim hbytes = Text.Encoding.UTF8.GetBytes(hdr & "        ")
            Using fsw As New FileStream(sf, FileMode.Create)
                fsw.Write(BitConverter.GetBytes(CLng(hbytes.Length)), 0, 8)
                fsw.Write(hbytes, 0, hbytes.Length)
                fsw.Write(New Byte(23) {}, 0, 24)
            End Using
            Dim before = New FileInfo(sf).Length
            Dim elog = "[E] Diffusion model tensor 'model.diffusion_model.blocks.9.mlp.fc1.weight_scale' has wrong shape in model metadata: got [1, 4, 1, 1], expected [4, 1, 1, 1] --- model_manager.cpp:1120" & vbLf &
                       "[E] generate failed: line 61, column 18: cannot load component from '" & sf & "' --- main.cpp:815"
            Check(ShapeFix.TryFixFromLog(elog), "shape fixed from the log")
            Dim txt = File.ReadAllText(sf)
            Check(txt.Contains("""shape"":[4]") AndAlso New FileInfo(sf).Length = before, "header now [4], same size", txt.Substring(8, 90))
            Check(Not ShapeFix.TryFixFromLog(elog), "second time: nothing to do")
            Check(String.Join(",", ShapeFix.TorchShape({5376, 1, 1, 1})) = "5376", "torch shape")
            Return
        End If

        If only = "llmlist" Then
            Console.WriteLine("== LLM list from the live catalog")
            Dim live As List(Of CatalogEntry) = Nothing
            Try
                live = Await ModelCatalog.FetchLiveAsync(CancellationToken.None)
            Catch ex As Exception
                Console.WriteLine("FETCH ERROR " & ex.ToString())
            End Try
            If live IsNot Nothing Then
                Console.WriteLine($"live {live.Count}")
                Dim kept = ModelFamilies.KeepChat(live)
                Console.WriteLine($"kept {kept.Count}: qwen3.8 {kept.AsEnumerable().Count(Function(x) x.Repo.ToLower().Contains("qwen3.8"))} gemma-3 {kept.AsEnumerable().Count(Function(x) x.Repo.ToLower().Contains("gemma-3"))} gemma-4 {kept.AsEnumerable().Count(Function(x) x.Repo.ToLower().Contains("gemma-4"))}")
                For Each x In live.Where(Function(y) y.Repo.ToLower().Contains("gemma-4") OrElse y.Repo.ToLower().Contains("qwen3.8")).Take(8)
                    Console.WriteLine($"  {x.Repo} arch={x.Arch} allowed={ModelFamilies.ChatAllowed(x)}")
                Next
                Dim hw As New HardwareInfo With {.RamBytes = 32L * 1024 * 1024 * 1024}
                hw.Gpus.Add(New GpuDevice With {.Name = "RTX 5070 Ti", .Vendor = GpuVendor.Nvidia, .VramBytes = 16L * 1024 * 1024 * 1024})
                Try
                    Dim best = ModelCatalog.BestThatFit(kept, hw, 16384)
                    Console.WriteLine($"best {best.Count}: " & String.Join(", ", best.Take(20)))
                Catch ex As Exception
                    Console.WriteLine("BEST ERROR " & ex.ToString())
                End Try
            End If
        End If

        If only = "civitai" Then
            Console.WriteLine("== Civitai video checkpoints (MiniMax H3, LTX-2.5)")
            For Each g In Civitai.Groups.Where(Function(x) Civitai.IsVideoGroup(x))
                Dim res = Await Civitai.SearchAsync("", False, g.BaseModels, False, "Most Downloaded", Nothing, CancellationToken.None)
                Check(res.Items.Count > 0, g.Label & ": checkpoints found", res.Items.Count.ToString())
                For Each m In res.Items.Take(6)
                    Dim v = m.Versions.First()
                    Dim f = v.BestFile()
                    Console.WriteLine($"    {m.Name} · {v.BaseModel} → {If(f?.Name, "(no usable file)")}")
                Next
                Check(Civitai.GroupFor(g.BaseModels(0)).Template IsNot Nothing AndAlso MediaStudio.Recipes().Any(Function(r) r.Id = g.Template), g.Label & ": installable (template exists)")
            Next
            Check(Not Civitai.IsUsableFile(New Civitai.CivFile With {.Name = "h3_nvfp4.safetensors"}) AndAlso Civitai.IsUsableFile(New Civitai.CivFile With {.Name = "h3_int8_convrot.safetensors"}) AndAlso
                  Civitai.IsUsableFile(New Civitai.CivFile With {.Name = "h3-Q4_K_M.gguf"}) AndAlso Not Civitai.IsUsableFile(New Civitai.CivFile With {.Name = "x_w4a8.safetensors"}), "only formats the engine runs")
        End If

        If only = "downloads" Then
            Console.WriteLine("== One download list for every kind of model")
            Dim gate As New TaskCompletionSource(Of Boolean)()
            Dim runs = 0
            Dim work = Function(p As Action(Of Integer, String), c As CancellationToken) As Task
                           Return Task.Run(Async Function()
                                               Interlocked.Increment(runs)
                                               p(40, "file.gguf  4 GB / 10 GB")
                                               Await gate.Task.WaitAsync(c)
                                               p(100, "done")
                                           End Function)
                       End Function
            Dim t1 = AppCore.Downloads.RunAsync("10Eros Max · Q4_K_M", "Video", "test:a", work, CancellationToken.None)
            Dim t2 = AppCore.Downloads.RunAsync("10Eros Max · Q4_K_M", "Video", "test:a", work, CancellationToken.None)
            Await Task.Delay(500)
            Dim job = AppCore.Downloads.Jobs().FirstOrDefault(Function(j) j.Key = "test:a")
            Check(job IsNot Nothing AndAlso job.Kind = "Video" AndAlso job.Title.Contains("10Eros"), "a video download shows in the list", job?.Title)
            Check(job IsNot Nothing AndAlso job.Percent = 40 AndAlso job.StatusText.Contains("4 GB"), "with its progress", job?.StatusText)
            gate.SetResult(True)
            Await Task.WhenAll(t1, t2)
            Check(runs = 1, "asking twice runs it once", runs.ToString())
            Check(job.Status = DownloadStatus.Completed, "finished", job.StatusText)
            Dim failing = Function(p As Action(Of Integer, String), c As CancellationToken) As Task
                              Return Task.FromException(New Exception("disk full"))
                          End Function
            Dim err As String = Nothing
            Try
                Await AppCore.Downloads.RunAsync("Krea 2", "Picture", "test:b", failing, CancellationToken.None)
            Catch ex As Exception
                err = ex.Message
            End Try
            Check(err = "disk full" AndAlso AppCore.Downloads.Jobs().Any(Function(j) j.Key = "test:b" AndAlso j.Status = DownloadStatus.Failed), "a failure shows in the list and reaches the caller", err)
            Dim cts As New CancellationTokenSource()
            Dim slow = Function(p As Action(Of Integer, String), c As CancellationToken) As Task
                           Return Task.Delay(-1, c)
                       End Function
            Dim t3 = AppCore.Downloads.RunAsync("Qwen3-TTS", "Voice", "test:c", slow, cts.Token)
            Await Task.Delay(300)
            cts.Cancel()
            Dim cancelled = False
            Try
                Await t3
            Catch ex As OperationCanceledException
                cancelled = True
            End Try
            Check(cancelled AndAlso AppCore.Downloads.Jobs().Any(Function(j) j.Key = "test:c" AndAlso j.Status = DownloadStatus.Cancelled), "cancelling works")
        End If

        If only = "delete" Then
            Console.WriteLine("== Deleting a model removes every file it used that nothing else needs")
            Dim a = MediaStudio.Recipes().First(Function(x) x.Id = "minimax-h3")
            Dim b = MediaStudio.Recipes().First(Function(x) x.Id = "hyperflow-h3-flash")
            Dim va = a.Variants.First(), vb = b.Variants.First()
            Dim make = Sub(f As MediaFile)
                           Dim p = MediaStudio.LocalPath(f)
                           Directory.CreateDirectory(Path.GetDirectoryName(p))
                           Using fs As New FileStream(p, FileMode.Create)
                               fs.SetLength(f.Size)          ' (sparse: no real disk space)
                           End Using
                       End Sub
            For Each f In MediaStudio.FilesFor(a, va).Concat(MediaStudio.FilesFor(b, vb))
                make(f)
            Next
            Check(MediaStudio.IsInstalled(a, va) AndAlso MediaStudio.IsInstalled(b, vb), "two MiniMax H3 models installed (sharedVae VAE / encoder)")
            Dim sharedVae = MediaStudio.LocalPath(a.Parts.First(Function(p) p.Role = "vae"))
            MediaStudio.DeleteVariant(a, va)
            Check(Not File.Exists(MediaStudio.LocalPath(va)), "its own model file is gone")
            Check(File.Exists(sharedVae) AndAlso MediaStudio.IsInstalled(b, vb), "the parts the other model needs stay")
            MediaStudio.DeleteVariant(b, vb)
            Check(Not File.Exists(sharedVae) AndAlso Not MediaStudio.FilesFor(b, vb).Any(Function(f) File.Exists(MediaStudio.LocalPath(f))),
                  "deleting the last one removes the sharedVae parts too")
            Check(Not Directory.Exists(Path.GetDirectoryName(MediaStudio.LocalPath(vb))), "and its empty folder")
        End If

        If only = "gguf" Then
            Console.WriteLine("== GGUF repair (ComfyUI-made files with flattened tensors)")
            ' a small ComfyUI-style file: one 2-D tensor stored flat, its real shape in a comfy.gguf.orig_shape note
            Dim f = Path.Combine(Path.GetTempPath(), "lm-comfy.gguf")
            Using ms As New MemoryStream(), w As New BinaryWriter(ms)
                Dim wstr = Sub(t As String)
                               Dim b = Text.Encoding.UTF8.GetBytes(t)
                               w.Write(CULng(b.Length)) : w.Write(b)
                           End Sub
                w.Write(Text.Encoding.ASCII.GetBytes("GGUF")) : w.Write(3UI) : w.Write(2UL) : w.Write(3UL)
                wstr("general.architecture") : w.Write(8UI) : wstr("wan")
                wstr("comfy.gguf.orig_shape.adaln_t_table") : w.Write(9UI) : w.Write(5UI) : w.Write(2UL) : w.Write(3I) : w.Write(4I)
                wstr("general.file_type") : w.Write(4UI) : w.Write(12UI)
                wstr("adaln_t_table") : w.Write(1UI) : w.Write(12UL) : w.Write(0UI) : w.Write(0UL)
                wstr("blocks.0.norm1.weight") : w.Write(1UI) : w.Write(4UL) : w.Write(0UI) : w.Write(64UL)
                While ms.Length Mod 32 <> 0 : w.Write(CByte(0)) : End While
                Dim dataStart = ms.Length
                For i = 0 To 15 : w.Write(CSng(i)) : Next
                For i = 0 To 3 : w.Write(1.0F) : Next
                File.WriteAllBytes(f, ms.ToArray())
                Dim before = New FileInfo(f).Length
                Check(GgufFix.EnsurePatched(f), "flattened tensor repaired")
                Check(New FileInfo(f).Length = before, "the file keeps its size (header rewritten in place)")
                Dim bytes = File.ReadAllBytes(f)
                Check(BitConverter.ToSingle(bytes, CInt(dataStart) + 4 * 5) = 5.0F, "the weights are untouched")
                Dim txt = Text.Encoding.ASCII.GetString(bytes, 0, CInt(dataStart))
                Check(Not txt.Contains("comfy.gguf") AndAlso txt.Contains("general.architecture") AndAlso txt.Contains("blocks.0.norm1.weight"), "shape notes removed, other settings kept")
                ' adaln_t_table: torch shape [3,4] → GGUF dims [4,3]
                Dim p = txt.IndexOf("adaln_t_table", txt.IndexOf("localmind.pad")) + "adaln_t_table".Length
                Check(BitConverter.ToUInt32(bytes, p) = 2UI AndAlso BitConverter.ToUInt64(bytes, p + 4) = 4UL AndAlso BitConverter.ToUInt64(bytes, p + 12) = 3UL,
                      "real shape back (4 × 3)", $"{BitConverter.ToUInt32(bytes, p)} dims: {BitConverter.ToUInt64(bytes, p + 4)} x {BitConverter.ToUInt64(bytes, p + 12)}")
                Check(Not GgufFix.EnsurePatched(f), "a repaired file is left alone the next time")
            End Using
            Dim real = Environment.GetEnvironmentVariable("LM_GGUF")
            If Not String.IsNullOrEmpty(real) AndAlso File.Exists(real) Then Check(GgufFix.EnsurePatched(real), "real file repaired", real)
        End If

        If only = "v215" Then
            Console.WriteLine("== 2.15: voice cloning from the chat")
            Dim tools As New Newtonsoft.Json.Linq.JArray(
                New Newtonsoft.Json.Linq.JObject From {{"type", "function"}, {"function", New Newtonsoft.Json.Linq.JObject From {{"name", "clone_voice"}}}},
                New Newtonsoft.Json.Linq.JObject From {{"type", "function"}, {"function", New Newtonsoft.Json.Linq.JObject From {{"name", "generate_video"}}}})
            For Each q In {"clone this voice and say: hello there", "Use this voice to say good morning", "say it in her voice",
                           "κλωνοποίησε τη φωνή και πες: καλημέρα", "πες το με αυτή τη φωνή", "voice clone: welcome to the show"}
                Check(ChatAgent.RequestedTool(q, tools) = "clone_voice", "asks to clone a voice", q)
            Next
            For Each q In {"make a video of a cat", "what is a voice actor?", "how do I clone a voice?"}
                Check(ChatAgent.RequestedTool(q, tools) <> "clone_voice", "not a cloning request", q)
            Next
            Check(ChatAgent.WordsToSay("clone this voice and say: Good morning, everyone!" & vbCrLf & vbCrLf & "[Attached voice recording: a.mp3]") = "Good morning, everyone!",
                  "words after the colon", ChatAgent.WordsToSay("clone this voice and say: Good morning, everyone!"))
            Check(ChatAgent.WordsToSay("use this voice to say ""I'll be back""") = "I'll be back", "words in quotes")
            Check(ChatAgent.WordsToSay("use this voice and say hello world") = "hello world", "words after say")
            Check(ChatAgent.WordsToSay("με αυτή τη φωνή πες καλημέρα σε όλους") = "καλημέρα σε όλους", "Greek: words after πες")
            Check(ChatAgent.IsAudioFile("C:\x\Voice.MP3") AndAlso ChatAgent.IsAudioFile("a.wav") AndAlso ChatAgent.IsAudioFile("b.m4a") AndAlso Not ChatAgent.IsAudioFile("c.png"),
                  "sound files are recognized")
            Dim rec = Path.Combine(Path.GetTempPath(), "lm-v215.wav")
            File.WriteAllBytes(rec, {0, 1, 2})
            Dim kept = ChatAgent.KeepChatAudio(rec)
            Check(File.Exists(kept) AndAlso Path.GetFileName(kept).Substring(23) = "lm-v215.wav", "the attached recording is kept with the chat", kept)
            Dim payload As New List(Of ChatMessage) From {
                New ChatMessage With {.Role = "user", .Content = "hi", .AudioFiles = New List(Of String) From {kept}},
                New ChatMessage With {.Role = "assistant", .Content = "hello"},
                New ChatMessage With {.Role = "user", .Content = "now say it in this voice"}}
            Check(ChatAgent.LastRecording(payload) = kept, "an earlier recording in the conversation is used")
            Dim s As New ChatSession()
            s.Messages.AddRange(payload)
            Dim built = AppCore.BuildPayload(s, Nothing)
            Check(ChatAgent.LastRecording(built) = kept, "the recording reaches the chat agent")
            Dim json = Newtonsoft.Json.JsonConvert.SerializeObject(New ChatMessage With {.Role = "user", .Content = "x"})
            Check(Not json.Contains("AudioFiles"), "messages without sound save as before", json)
            Dim msg = Await ChatAgent.CloneVoiceAsync("hello", kept, Nothing, Nothing, Nothing, CancellationToken.None)
            Check(msg.StartsWith("(") OrElse msg.Contains("🗣"), "without a voice model: a clear note, no crash", msg)
            File.Delete(kept)
            Dim fams = MediaStudio.Recipes().Select(Function(x) x.Family).Distinct().ToList()
            Check(fams.All(Function(x) ModelFamilies.MediaAllowed(New MediaRecipe With {.Family = x}) OrElse MediaStudio.Recipes().Any(Function(y) y.Family = x AndAlso MediaStudio.InstalledVariant(y) IsNot Nothing)),
                  "only FLUX, Krea, Qwen-Image, LTX-2.5, MiniMax H3 (+ tools) listed", String.Join(", ", fams))
            Check(MediaStudio.Recipes().Any(Function(x) x.Id = "10eros-max-h3-turbo") AndAlso Not MediaStudio.Recipes().Any(Function(x) x.Id = "wan2.2-t2v-a14b"),
                  "10Eros (MiniMax H3) kept, Wan removed")
            Check(ModelFamilies.IsQwenOrGemma(New CatalogEntry With {.Arch = "qwen35"}) AndAlso ModelFamilies.IsQwenOrGemma(New CatalogEntry With {.Arch = "gemma4"}) AndAlso
                  ModelFamilies.IsQwenOrGemma(New CatalogEntry With {.Arch = "gemma3"}) AndAlso Not ModelFamilies.IsQwenOrGemma(New CatalogEntry With {.Arch = "llama"}) AndAlso
                  Not ModelFamilies.IsQwenOrGemma(New CatalogEntry With {.Arch = "gemma2"}), "chat: Qwen and Gemma 3/4 only")
            Dim chat = ModelFamilies.KeepChat(ModelCatalog.LoadEmbedded())
            Check(chat.Count > 300 AndAlso chat.All(AddressOf ModelFamilies.ChatAllowed), "LLM list: Qwen 3.8 + Gemma 3/4", chat.Count.ToString())
            Check(chat.Any(Function(x) x.Repo = "unsloth/Qwen3.8-27B-GGUF") AndAlso chat.Any(Function(x) x.Repo = "huihui-ai/Huihui-Qwen3.8-27B-abliterated-GGUF") AndAlso
                  chat.Any(Function(x) x.Repo.StartsWith("google/gemma-4")) AndAlso chat.Any(Function(x) x.Repo = "unsloth/gemma-3-27b-it-GGUF") AndAlso
                  Not chat.Any(Function(x) x.Repo.Contains("Qwen3-8B") OrElse x.Repo.Contains("Qwen2.5")),
                  "all Qwen 3.8 / Gemma 3 / Gemma 4 kept, older Qwen gone")
        End If

        If only = "v212" Then
            Console.WriteLine("== 2.12: film editor, conversations, cast voices/LoRAs, history, subtitles, notes")
            Dim tmp = Path.Combine(Path.GetTempPath(), "lm-v212")
            If Directory.Exists(tmp) Then Directory.Delete(tmp, True)
            Directory.CreateDirectory(tmp)
            Dim ff = Await VideoTools.EnsureFfmpegAsync(Nothing, CancellationToken.None)
            Dim mk = Sub(cmd As String)
                         Using p = Diagnostics.Process.Start(New Diagnostics.ProcessStartInfo(ff, "-hide_banner -loglevel error -y " & cmd) With {.UseShellExecute = False, .RedirectStandardError = True})
                             p.StandardError.ReadToEnd()
                             p.WaitForExit()
                         End Using
                     End Sub
            Dim v1 = Path.Combine(tmp, "v1.webm"), v2 = Path.Combine(tmp, "v2.mp4"), pic = Path.Combine(tmp, "pic.png")
            Dim music = Path.Combine(tmp, "music.wav"), vo = Path.Combine(tmp, "vo.wav")
            mk($"-f lavfi -i testsrc=size=320x240:rate=16:duration=2 -c:v libvpx-vp9 -b:v 300k ""{v1}""")
            mk($"-f lavfi -i testsrc2=size=480x270:rate=30:duration=1.5 -f lavfi -i sine=frequency=300:duration=1.5 -shortest -c:v libx264 -c:a aac ""{v2}""")
            mk($"-f lavfi -i color=c=orange:size=400x400 -frames:v 1 ""{pic}""")
            mk($"-f lavfi -i sine=frequency=500:duration=2 ""{music}""")
            mk($"-f lavfi -i sine=frequency=800:duration=1 ""{vo}""")

            ' Talking pieces joined with their sound
            Dim t1 = Path.Combine(tmp, "t1.mp4"), t2 = Path.Combine(tmp, "t2.mp4")
            mk($"-f lavfi -i testsrc=size=320x240:rate=16:duration=1 -f lavfi -i sine=frequency=400:duration=1:sample_rate=24000 -shortest -c:v libx264 -c:a aac ""{t1}""")
            mk($"-f lavfi -i testsrc2=size=320x240:rate=16:duration=1.5 -f lavfi -i sine=frequency=600:duration=1.5:sample_rate=44100 -shortest -c:v libx264 -c:a aac ""{t2}""")
            Dim conv = Path.Combine(tmp, "conv.mp4")
            Await VideoTools.JoinWithSoundAsync({t1, t2}, conv, CancellationToken.None)
            Dim ci = Await VideoTools.InfoAsync(conv, CancellationToken.None)
            Check(ci.HasAudio AndAlso Math.Abs(ci.Seconds - 2.5) < 0.2, "conversation pieces (different sound rates) joined with their voices", $"{ci.Seconds:0.00}s audio={ci.HasAudio}")

            ' Subtitles from an SRT: burned and as a track
            Dim srt = Path.Combine(tmp, "subs.srt")
            File.WriteAllText(srt, "1" & vbLf & "00:00:00,000 --> 00:00:01,000" & vbLf & "Hello there" & vbLf & vbLf & "2" & vbLf & "00:00:01,000 --> 00:00:02,400" & vbLf & "Γεια σου" & vbLf)
            Dim burned = Path.Combine(tmp, "burned.mp4"), track = Path.Combine(tmp, "track.mp4")
            Await VideoTools.AddSubtitlesAsync(conv, srt, True, "eng", burned, CancellationToken.None)
            Await VideoTools.AddSubtitlesAsync(conv, srt, False, "eng", track, CancellationToken.None)
            Dim probe = Function(f As String) As String
                            Using p = Diagnostics.Process.Start(New Diagnostics.ProcessStartInfo(ff, $"-hide_banner -i ""{f}""") With {.UseShellExecute = False, .RedirectStandardError = True})
                                Dim e = p.StandardError.ReadToEnd()
                                p.WaitForExit()
                                Return e
                            End Using
                        End Function
            Check(File.Exists(burned) AndAlso New FileInfo(burned).Length > 1000 AndAlso Not probe(burned).Contains("Subtitle:"), "subtitles burned into the picture")
            Check(probe(track).Contains("Subtitle: mov_text") AndAlso probe(track).Contains("(eng)"), "subtitles as a track players can switch")

            ' Dialogue lines, cast voice / LoRA, training set
            Dim castList = CastLibrary.Load()
            castList.RemoveAll(Function(m) m.Name = "Nina" OrElse m.Name = "Leo")
            Dim nina As New CastLibrary.CastMember With {.Name = "Nina", .Description = "young woman, braids", .Voice = "NinaVoice", .Lora = "nina_lora"}
            Dim leo As New CastLibrary.CastMember With {.Name = "Leo", .Description = "old fisherman"}
            castList.Add(nina) : castList.Add(leo)
            CastLibrary.AddImage(nina, pic)
            CastLibrary.AddImage(nina, pic)
            CastLibrary.Save(castList)
            Dim dlg = CastLibrary.ParseDialogue("@Nina: Hello, Leo!" & vbCrLf & "How are you?" & vbCrLf & "Leo: Fine, thanks." & vbCrLf & "Narrator: (not in the cast)")
            Check(dlg.Count = 2 AndAlso dlg(0).Member.Name = "Nina" AndAlso dlg(0).Words = "Hello, Leo! How are you?" AndAlso dlg(1).Member.Name = "Leo" AndAlso
                  dlg(1).Words.StartsWith("Fine, thanks.") AndAlso dlg(1).Words.Contains("Narrator"), "conversation lines: who says what",
                  String.Join(" | ", dlg.Select(Function(d) $"{d.Member?.Name}: {d.Words}")))
            Check(CastLibrary.Load().First(Function(m) m.Name = "Nina").Voice = "NinaVoice", "a cast member keeps their voice")
            Dim set1 = CastLibrary.ExportTrainingSet(nina, tmp, "nina_lm")
            Check(Directory.GetFiles(set1, "*.png").Length = 2 AndAlso Directory.GetFiles(set1, "*.txt").Length = 3 AndAlso
                  File.ReadAllText(Directory.GetFiles(set1, "Nina_001.txt")(0)) = "nina_lm, young woman, braids", "LoRA training set: pictures + captions + README")
            ' a LoRA for the member, used only with its family
            Directory.CreateDirectory(LoraLibrary.Folder)
            File.WriteAllBytes(Path.Combine(LoraLibrary.Folder, "nina_lora.safetensors"), New Byte(100) {})
            Dim lib0 = LoraLibrary.All()
            If Not lib0.Any(Function(l) l.Name = "nina_lora") Then
                Dim imp = LoraLibrary.Import(Path.Combine(LoraLibrary.Folder, "nina_lora.safetensors"))
            End If
            Dim nl = LoraLibrary.All().FirstOrDefault(Function(l) l.Name = "nina_lora")
            If nl IsNot Nothing Then
                nl.Family = "SDXL"
                LoraLibrary.Save()
                Check(CastLibrary.LorasFor({nina}, "SDXL").Count = 1 AndAlso CastLibrary.LorasFor({nina}, "Wan").Count = 0, "the member's LoRA is used with its model family only")
            Else
                Check(False, "LoRA registered")
            End If

            ' Notes for the phone
            Dim before = Notifier.LastId
            Notifier.Notify("LocalMind studio", "3 done")
            Check(Notifier.Since(before).Count = 1 AndAlso Notifier.Since(before)(0).Text = "3 done", "job messages reach the phone page")

            ' Whisper subtitles (needs the engine download; skipped where it is blocked)
            Try
                Dim speech = Path.Combine(tmp, "speech.mp4")
                mk($"-f lavfi -i testsrc=size=320x240:rate=16:duration=2 -f lavfi -i sine=frequency=300:duration=2 -shortest -c:v libx264 -c:a aac ""{speech}""")
                Dim r = Await VideoMaker.SubtitlesAsync(speech, "en", "", True, Sub(p, t) Return, CancellationToken.None)
                Check(File.Exists(r.Video) AndAlso File.Exists(r.Srt), "subtitles with Whisper", r.Video)
            Catch ex As Exception
                Console.WriteLine("  SKIP Whisper subtitles (engine not available here): " & ex.Message)
            End Try
            castList = CastLibrary.Load()
            castList.RemoveAll(Function(m) m.Name = "Nina" OrElse m.Name = "Leo")
            CastLibrary.Save(castList)
        End If

        If only = "agent" Then
            Console.WriteLine("== Chat: plain requests for a picture / video use the tool")
            AppCore.Settings.AgentTools = True
            AppCore.Settings.EnableImages = True
            Dim seen As New List(Of String)
            For Each ask In {"make me a picture of a red apple", "generate a video of the sea", "φτιάξε μου μια εικόνα με γάτα", "how do I make a video?"}
                Dim payload As New List(Of ChatMessage) From {New ChatMessage With {.Role = "user", .Content = ask}}
                Dim opts As New ChatRequestOptions With {.Model = "test"}
                Dim sent As String = Nothing
                Dim streamOnce = Function(o As ChatRequestOptions) As Task(Of ChatResult)
                                     sent = If(o.Tools Is Nothing, "-", String.Join(",", o.Tools.Select(Function(t) t("function")?.Value(Of String)("name"))) & "|" & o.ToolChoice)
                                     Return Task.FromResult(New ChatResult With {.Content = "ok"})
                                 End Function
                Dim err As String = Nothing
                Try
                    Dim r = Await ChatAgent.AnswerAsync(streamOnce, payload, opts, False, Sub(t) Return, Sub() Return, CancellationToken.None)
                Catch ex As Exception
                    err = ex.Message
                End Try
                Check(err Is Nothing, "no error: " & ask, If(err, sent))
                seen.Add(sent)
            Next
            Check(seen(0) = "generate_image|required" AndAlso seen(1) = "generate_video|required" AndAlso seen(2) = "generate_image|required" AndAlso Not seen(3).Contains("required"),
                  "the asked-for tool is required (and only offered tool)", String.Join(" ; ", seen))
            ' a thinking model is not forced from the first word (that cut its reasoning off); it is told to call the tool
            Dim tp As New List(Of ChatMessage) From {New ChatMessage With {.Role = "user", .Content = "make me a picture of a red apple"}}
            Dim topts As New ChatRequestOptions With {.Model = "test", .EnableThinking = True}
            Dim tsent As String = Nothing
            Dim tres = Await ChatAgent.AnswerAsync(Function(o As ChatRequestOptions)
                                                       tsent = String.Join(",", o.Tools.Select(Function(t) t("function")?.Value(Of String)("name"))) & "|" & o.ToolChoice
                                                       Return Task.FromResult(New ChatResult With {.Content = "thinking…"})
                                                   End Function, tp, topts, False, Sub(t) Return, Sub() Return, CancellationToken.None)
            Check(tsent = "generate_image|auto" AndAlso tp.Any(Function(m) m.Role = "system" AndAlso m.Content.Contains("Think it through")),
                  "thinking on: the model may finish thinking, then calls the tool", tsent)
            Check(tres.Result.ToolCalls.Any(Function(c) c.Name = "generate_image"), "and the picture is still made if it answers in words")
            ' one system message, at the start (chat templates reject others)
            Dim msgs As New List(Of ChatMessage) From {
                New ChatMessage With {.Role = "system", .Content = "You are a pirate."},
                New ChatMessage With {.Role = "system", .Content = "Answer briefly."},
                New ChatMessage With {.Role = "user", .Content = "hi"},
                New ChatMessage With {.Role = "assistant", .Content = "Arr!"},
                New ChatMessage With {.Role = "system", .Content = "Web results: sunny, 24°C"},
                New ChatMessage With {.Role = "user", .Content = "weather in Athens?"}}
            Dim arr = OpenAiCompatService.BuildMessages(msgs)
            Dim roles = String.Join(",", arr.Select(Function(m) m.Value(Of String)("role")))
            Check(roles = "system,user,assistant,user" AndAlso arr(0).Value(Of String)("content").Contains("Answer briefly") AndAlso
                  arr(3).Value(Of String)("content").StartsWith("Web results") AndAlso arr(3).Value(Of String)("content").EndsWith("weather in Athens?"),
                  "one system message at the start; later notes go with the next question", roles)
            Dim only1 = OpenAiCompatService.BuildMessages(New List(Of ChatMessage) From {New ChatMessage With {.Role = "user", .Content = "x"}, New ChatMessage With {.Role = "system", .Content = "Search query: y"}})
            Check(String.Join(",", only1.Select(Function(m) m.Value(Of String)("role"))) = "system,user", "a note after the last question becomes the first message")
        End If

        If only = "community" Then
            Console.WriteLine("== A community model (downloaded and used like the hand-made ones)")
            Dim r = MediaStudio.Recipes().First(Function(x) x.Id = "hf-gsdf-counterfeit-v2-5")
            Dim v = r.Variants(0)
            Await MediaStudio.DownloadAsync(r, v, Sub(p, t) Return, CancellationToken.None)
            Check(MediaStudio.InstalledVariant(r) IsNot Nothing, "downloaded", MediaStudio.LocalPath(v))
            Dim req As New MediaStudio.GenerateRequest With {.Recipe = r, .Variant = v, .Prompt = "a red apple on a wooden table", .Negative = r.Negative,
                .Width = 256, .Height = 256, .Steps = 6, .Cfg = r.Cfg, .Seed = 3}
            Dim out = Await MediaStudio.GenerateAsync(req, Sub(p, t) Return, CancellationToken.None)
            Check(IO.File.Exists(out) AndAlso New IO.FileInfo(out).Length > 10000, "picture made with a community SD 1.5 model", out)
            If IO.File.Exists(out) Then IO.File.Copy(out, "/tmp/community-test.png", True)
        End If

        If only = "docs" Then
            Console.WriteLine("== Chat with documents (real embedding model)")
            Dim dir = Path.Combine(Path.GetTempPath(), "lm-docs")
            Directory.CreateDirectory(dir)
            File.WriteAllText(Path.Combine(dir, "pets.md"), "# Our cat Milo" & vbLf & "Milo is an orange cat. He eats salmon pate twice a day and sleeps on the blue sofa. His vet is Dr. Papadopoulos in Kifisia.")
            File.WriteAllText(Path.Combine(dir, "car.txt"), "The car is a 2019 Toyota Yaris hybrid. Next service is due in March at 60,000 km. Tyre pressure: 2.3 bar front, 2.2 bar rear.")
            File.WriteAllText(Path.Combine(dir, "trip.html"), "<html><head><script>var x=1;</script></head><body><nav>menu</nav><article><h1>Crete trip</h1><p>We fly to Chania on 14 June and stay in Rethymno for six nights. Ferry back from Heraklion.</p></article></body></html>")
            Knowledge.AddSource(dir)
            Dim summary = Await Knowledge.IndexAsync(Sub(t) Return, CancellationToken.None)
            Check(Knowledge.Stats().Docs = 3, "indexed folder", summary)
            For Each q In {("What food does Milo eat?", "pets.md"), ("When is the car service?", "car.txt"), ("Where do we stay in Crete?", "trip.html"), ("Ποιος είναι ο κτηνίατρος της γάτας;", "pets.md")}
                Dim hits = Await Knowledge.SearchAsync(q.Item1, 3, CancellationToken.None)
                Check(hits.Count > 0 AndAlso hits(0).Title = q.Item2, "search: " & q.Item1, $"top = {hits(0).Title} ({hits(0).Score:0.00})")
            Next
            Dim payload As New List(Of ChatMessage) From {New ChatMessage With {.Role = "user", .Content = "What is the tyre pressure?"}}
            Dim srcs = Await AppCore.AugmentAsync(payload, True, False, Nothing, CancellationToken.None)
            Check(payload.Count = 2 AndAlso payload(0).Role = "system" AndAlso payload(0).Content.Contains("2.3 bar") AndAlso payload(1).Role = "user", "prompt augmented before the question", $"{srcs.Count} sources")
            Check(AppCore.SourcesMarkdown(srcs).Contains("car.txt"), "sources list")
            Knowledge.StopEmbedder()

            Console.WriteLine("== Web search")
            Check(WebSearch.HtmlToText("<html><script>bad()</script><nav>x</nav><main><p>Hello &amp; welcome</p><p>Line two</p></main></html>").StartsWith("Hello & welcome"), "HTML to text")
            Dim sample = "<div class=""result results_links web-result""><div class=""links_main result__body""><h2 class=""result__title""><a rel=""nofollow"" class=""result__a"" href=""//duckduckgo.com/l/?uddg=https%3A%2F%2Fgithub.com%2Fggml-org%2Fllama.cpp&amp;rut=abc"">ggml-org/<b>llama.cpp</b>: LLM inference</a></h2>" &
                         "<a class=""result__snippet"" href=""//duckduckgo.com/l/?uddg=x"">LLM inference in <b>C/C++</b> &amp; more</a></div></div>" &
                         "<div class=""result""><h2><a rel=""nofollow"" class=""result__a"" href=""https://duckduckgo.com/y.js?ad=1"">Ad</a></h2></div>" &
                         "<div class=""result""><h2><a rel=""nofollow"" class=""result__a"" href=""//duckduckgo.com/l/?uddg=https%3A%2F%2Fen.wikipedia.org%2Fwiki%2FLlama&amp;rut=z"">Llama - Wikipedia</a></h2><a class=""result__snippet"" href=""#"">The llama is a South American camelid</a></div>"
            Dim parsed = WebSearch.ParseDuckDuckGo(sample)
            Check(parsed.Count = 2 AndAlso parsed(0).Url = "https://github.com/ggml-org/llama.cpp" AndAlso parsed(0).Title = "ggml-org/llama.cpp: LLM inference" AndAlso parsed(0).Snippet = "LLM inference in C/C++ & more" AndAlso parsed(1).Url.Contains("wikipedia"),
                  "DuckDuckGo result parsing (ads skipped, redirect links decoded)", String.Join(" | ", parsed.Select(Function(p) p.Title & " → " & p.Url)))
            Try
                Dim web = Await WebSearch.SearchAndReadAsync("llama.cpp github", CancellationToken.None)
                Check(web.Count > 0, "DuckDuckGo search + page reading", $"{web.Count} results, first: {web(0).Title} — {web(0).Location} ({web(0).Text.Length} chars)")
            Catch ex As Exception
                Console.WriteLine("  SKIP web search from this sandbox: " & ex.Message)
            End Try
        End If

        If only = "all" OrElse only = "engine" Then
            Console.WriteLine("== Built-in engine (real llama-server)")
            AppCore.Settings.Backend = BackendKind.BuiltIn
            AppCore.ResetBackend()
            AppCore.Settings.ModelsFolder = "/tmp/oc-models"
            AppCore.Settings.ContextSize = 4096
            AppCore.Settings.ParallelSlots = 2
            AppCore.Settings.KvCacheType = "q8_0"
            AppCore.Library.Refresh()
            Check(AppCore.Engine.IsInstalled(), "engine found", AppCore.Engine.ServerExe())
            Dim smol = AppCore.Library.All().First(Function(x) x.DisplayName.StartsWith("SmolLM2"))
            Dim backend As New BuiltInBackend()
            Dim tokens As New StringBuilder()
            Dim res = Await backend.StreamChatAsync(
                New List(Of ChatMessage) From {New ChatMessage With {.Role = "user", .Content = "Say hello in five words."}},
                New ChatRequestOptions With {.Model = smol.DisplayName, .Temperature = 0.2, .MaxTokens = 40},
                Sub(t) Return, Sub(t) tokens.Append(t), CancellationToken.None)
            Check(res.Content.Length > 0 AndAlso res.Content = tokens.ToString(), "streamed answer", res.Content.Replace(vbLf, " ") & $"  [{res.Tokens} tok, {res.EngineTokensPerSecond:0} tok/s]")
            Check(AppCore.Engine.State = EngineState.Ready, "engine ready", AppCore.Engine.StateMessage)

            Dim qwen = AppCore.Library.All().First(Function(x) x.DisplayName.StartsWith("Qwen3-0.6B"))
            Dim thinkBuf As New StringBuilder()
            Dim r2 = Await backend.StreamChatAsync(
                New List(Of ChatMessage) From {New ChatMessage With {.Role = "user", .Content = "What is 17+25? Answer briefly."}},
                New ChatRequestOptions With {.Model = qwen.DisplayName, .Temperature = 0.6, .MaxTokens = 3000, .EnableThinking = True},
                Sub(t) thinkBuf.Append(t), Sub(t) Return, CancellationToken.None)
            Check(AppCore.Engine.CurrentModel.DisplayName = qwen.DisplayName, "switched model", AppCore.Engine.StateMessage)
            Check(r2.Thinking.Length > 0 AndAlso Not r2.Content.Contains("<think>"), "thinking separated", $"thinking {r2.Thinking.Length} chars; answer: {r2.Content.Trim().Replace(vbLf, " ")}")
            Dim r3 = Await backend.StreamChatAsync(
                New List(Of ChatMessage) From {New ChatMessage With {.Role = "user", .Content = "What is 17+25? Answer briefly."}},
                New ChatRequestOptions With {.Model = qwen.DisplayName, .Temperature = 0.6, .MaxTokens = 200, .EnableThinking = False},
                Sub(t) Return, Sub(t) Return, CancellationToken.None)
            Check(r3.Thinking.Trim().Length = 0, "thinking off honoured", $"thinking {r3.Thinking.Length} chars; answer: {r3.Content.Trim().Replace(vbLf, " ")}")

            Check(AppCore.Engine.LoadedContext > 0, "auto context read from engine", AppCore.Engine.LoadedContext & " tokens")

            Console.WriteLine("== Sharing the GPU with image generation")
            AppCore.Settings.ImageGpuSharing = 2
            Using lease = Await AppCore.Engine.ReserveGpuAsync(4L << 30, Nothing, CancellationToken.None)
                Check(AppCore.Engine.CurrentModel IsNot Nothing, "keep-loaded mode leaves the chat model", AppCore.Engine.CurrentModel?.DisplayName)
            End Using
            AppCore.Settings.ImageGpuSharing = 1
            Dim msgs As New List(Of String)
            Dim leaseG = Await AppCore.Engine.ReserveGpuAsync(4L << 30, Sub(t) msgs.Add(t), CancellationToken.None)
            Check(AppCore.Engine.CurrentModel Is Nothing AndAlso msgs.Any(Function(m) m.StartsWith("Unloading")), "chat model unloaded for the image", String.Join(" | ", msgs))
            Dim waiting = backend.StreamChatAsync(
                New List(Of ChatMessage) From {New ChatMessage With {.Role = "user", .Content = "Say hi."}},
                New ChatRequestOptions With {.Model = qwen.DisplayName, .MaxTokens = 20, .EnableThinking = False},
                Sub(t) Return, Sub(t) Return, CancellationToken.None)
            Await Task.Delay(1500)
            Check(Not waiting.IsCompleted, "chat waits while the image is drawn", "")
            leaseG.Dispose()
            Dim after = Await waiting
            Check(after.Content.Length > 0 AndAlso AppCore.Engine.CurrentModel IsNot Nothing, "chat model reloads afterwards", after.Content.Trim().Replace(vbLf, " "))
            AppCore.Settings.ImageGpuSharing = 0
            Console.WriteLine("== Speed test")
            Dim sp = Await SpeedTest.RunAsync(smol, CancellationToken.None)
            Check(sp.GenTokensPerSecond > 0 AndAlso sp.PromptTokensPerSecond > 0 AndAlso SpeedTest.GetResult(smol) IsNot Nothing,
                  "benchmark stored", $"{sp.GenTokensPerSecond} tok/s gen, {sp.PromptTokensPerSecond} tok/s prompt, load {sp.LoadSeconds}s, ctx {sp.ContextTokens}")

            Console.WriteLine("== Concurrent requests on different models")
            Dim aText As New StringBuilder()
            Dim tA = backend.StreamChatAsync(New List(Of ChatMessage) From {New ChatMessage With {.Role = "user", .Content = "Count from 1 to 400, comma separated, no other text."}},
                New ChatRequestOptions With {.Model = smol.DisplayName, .MaxTokens = 1500, .Temperature = 0.1}, Sub(t) Return, Sub(t) aText.Append(t), CancellationToken.None)
            Await Task.Delay(1500)
            Dim stateDuringA = AppCore.Engine.CurrentModel?.DisplayName
            Dim tB = backend.StreamChatAsync(New List(Of ChatMessage) From {New ChatMessage With {.Role = "user", .Content = "Say hi."}},
                New ChatRequestOptions With {.Model = qwen.DisplayName, .MaxTokens = 50, .EnableThinking = False}, Sub(t) Return, Sub(t) Return, CancellationToken.None)
            Await Task.Delay(800)
            Check(AppCore.Engine.CurrentModel?.DisplayName = smol.DisplayName AndAlso Not tA.IsCompleted, "B waits while A is answering", AppCore.Engine.StateMessage)
            Dim rA = Await tA
            Dim rB = Await tB
            Check(rA.Content.Length > 20 AndAlso rB.Content.Length > 0, "both answers complete, no model swapped mid-answer", $"A: {rA.Content.Length} chars, B: '{rB.Content.Trim()}'")
            Check(AppCore.Engine.CurrentModel?.DisplayName = qwen.DisplayName AndAlso AppCore.Engine.ActiveRequests = 0, "engine on B's model afterwards, no leaked request count")

            Console.WriteLine("== LAN server")
            AppCore.Settings.LastModel = smol.DisplayName
            AppCore.Settings.LanPin = "424242"
            AppCore.Settings.LanRequirePin = True
            AppCore.Lan = New LanServer()
            Await AppCore.Lan.StartAsync(18484)
            Dim http As New HttpClient() With {.BaseAddress = New Uri("http://127.0.0.1:18484")}
            Dim page = Await http.GetStringAsync("/")
            Check(page.Contains("LocalMind") AndAlso page.Contains("/api/chat"), "web UI served")
            Dim js = Await http.GetAsync("/assets/hljs.js")
            Check(js.IsSuccessStatusCode AndAlso (Await js.Content.ReadAsByteArrayAsync()).Length > 100000, "highlight.js served")
            Dim noPin = Await http.GetAsync("/api/info")
            Check(CInt(noPin.StatusCode) = 401, "API rejects missing PIN")
            http.DefaultRequestHeaders.Add("X-Pin", "424242")
            Dim info = JObject.Parse(Await http.GetStringAsync("/api/info"))
            Check(CType(info("models"), JArray).Count >= 2, "API info with PIN", info("models").ToString(Newtonsoft.Json.Formatting.None))

            ' SSE chat as the phone page does it
            Dim req As New HttpRequestMessage(HttpMethod.Post, "/api/chat") With {
                .Content = New StringContent(New JObject From {{"model", smol.DisplayName}, {"message", "Name three colors."}, {"think", False}}.ToString(), Encoding.UTF8, "application/json")}
            Dim resp = Await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead)
            Dim body = Await resp.Content.ReadAsStringAsync()
            Dim evs = body.Split({vbLf & vbLf}, StringSplitOptions.RemoveEmptyEntries).Where(Function(l) l.StartsWith("data: ")).Select(Function(l) JObject.Parse(l.Substring(6))).ToList()
            Dim types = evs.Select(Function(e) e("type").ToString()).Distinct().ToList()
            Dim done = evs.LastOrDefault()
            Check(types.Contains("start") AndAlso types.Contains("token") AndAlso done?("type")?.ToString() = "done", "SSE stream start/token/done", String.Join(",", types) & $" ({evs.Count} events, {done?("tps")} tok/s)")
            Dim chatId = done("chatId").ToString()
            Dim saved = AppCore.History.Load(chatId)
            Check(saved IsNot Nothing AndAlso saved.Messages.Count = 2, "LAN chat saved to shared history", saved?.Title)

            ' continue same chat
            Dim req2 As New HttpRequestMessage(HttpMethod.Post, "/api/chat") With {
                .Content = New StringContent(New JObject From {{"chatId", chatId}, {"model", smol.DisplayName}, {"message", "And one more?"}}.ToString(), Encoding.UTF8, "application/json")}
            Dim b2 = Await (Await http.SendAsync(req2)).Content.ReadAsStringAsync()
            Check(AppCore.History.Load(chatId).Messages.Count = 4, "follow-up appended to same chat")
            Dim chat = JObject.Parse(Await http.GetStringAsync("/api/chats/" & chatId))
            Check(CType(chat("messages"), JArray).Count = 4 AndAlso chat("messages")(1)("html") IsNot Nothing, "chat fetch renders HTML")

            ' OpenAI-compatible proxy
            Dim models = JObject.Parse(Await http.GetStringAsync("/v1/models"))
            Check(CType(models("data"), JArray).Count >= 2, "/v1/models", String.Join(", ", models("data").Select(Function(x) x("id").ToString())))
            Dim oai As New OpenAiCompatService("http://127.0.0.1:18484", "424242")
            Dim r4 = Await oai.StreamChatAsync(New List(Of ChatMessage) From {New ChatMessage With {.Role = "user", .Content = "Say OK."}},
                                              New ChatRequestOptions With {.Model = smol.DisplayName, .MaxTokens = 10}, Sub(t) Return, Sub(t) Return, CancellationToken.None)
            Check(r4.Content.Length > 0, "/v1/chat/completions streamed through proxy (= another PC using this one)", r4.Content.Trim())

            Console.WriteLine("== Phone extras")
            Dim fi = JObject.Parse(Await http.GetStringAsync("/api/info"))
            Check(fi("features") IsNot Nothing, "info lists phone features", fi("features").ToString(Newtonsoft.Json.Formatting.None))
            Dim someOut = Directory.GetFiles(MediaStudio.OutputFolder, "*.png").FirstOrDefault()
            If someOut IsNot Nothing Then
                Dim ob = Await http.GetByteArrayAsync("/api/outputs/" & Uri.EscapeDataString(Path.GetFileName(someOut)))
                Check(ob.Length = New FileInfo(someOut).Length, "phone can load pictures made on the PC", Path.GetFileName(someOut))
                Dim badOut = Await http.GetAsync("/api/outputs/..%2F..%2Fsecret.txt")
                Check(CInt(badOut.StatusCode) = 404, "outputs: no path tricks")
            End If
            If AudioStudio.Models().Any(Function(m) m.Id = "chatterbox-ml" AndAlso AudioStudio.IsInstalled(m)) Then
                AppCore.Settings.ReadAloudModel = "chatterbox-ml"
                Dim spk = Await http.PostAsync("/api/speak", New StringContent("{""text"":""Hello there. This is the phone speaking. Two sentences.""}", Encoding.UTF8, "application/json"))
                Dim wavBytes = Await spk.Content.ReadAsByteArrayAsync()
                Check(spk.IsSuccessStatusCode AndAlso wavBytes.Length > 20000 AndAlso Encoding.ASCII.GetString(wavBytes, 0, 4) = "RIFF", "phone read-aloud with the AI voice", $"{wavBytes.Length \ 1024} KB WAV")
                AppCore.Settings.ReadAloudModel = ""
            End If

            Console.WriteLine("== AI uses tools by itself")
            AppCore.Settings.AgentTools = True
            Dim toolOpts As New ChatRequestOptions With {.Model = qwen.DisplayName, .MaxTokens = 400, .EnableThinking = False,
                .Tools = ChatAgent.Tools(qwen.DisplayName, True)}
            Dim tr = Await backend.StreamChatAsync(New List(Of ChatMessage) From {
                New ChatMessage With {.Role = "user", .Content = "Search the web: who won the most recent Eurovision Song Contest?"}},
                toolOpts, Sub(t) Return, Sub(t) Return, CancellationToken.None)
            Check(tr.ToolCalls.Count > 0 AndAlso tr.ToolCalls(0).Name = "web_search", "model calls the web_search tool",
                  String.Join("; ", tr.ToolCalls.Select(Function(c) c.Name & " " & c.Arguments)))

            ' brute-force lockout
            Dim bad As New HttpClient() With {.BaseAddress = New Uri("http://127.0.0.1:18484")}
            bad.DefaultRequestHeaders.Add("X-Pin", "000000")
            Dim last = 0
            For i = 1 To 9
                last = CInt((Await bad.GetAsync("/api/info")).StatusCode)
            Next
            Check(last = 429, "PIN brute-force lockout", "status " & last)

            ' client disconnect cancels generation
            Dim cts As New CancellationTokenSource()
            ' Behave like a browser closing the tab: drop the socket, don't drain the response for reuse.
            Dim phone As New HttpClient(New SocketsHttpHandler With {.MaxResponseDrainSize = 0}) With {.BaseAddress = New Uri("http://127.0.0.1:18484")}
            phone.DefaultRequestHeaders.Add("X-Pin", "424242")
            Dim req5 As New HttpRequestMessage(HttpMethod.Post, "/api/chat") With {
                .Content = New StringContent(New JObject From {{"model", smol.DisplayName}, {"message", "Write a very long story about the sea."}}.ToString(), Encoding.UTF8, "application/json")}
            Dim resp5 = Await http.SendAsync(req5, HttpCompletionOption.ResponseHeadersRead, cts.Token)
            Dim st = Await resp5.Content.ReadAsStreamAsync()
            Dim buf(255) As Byte
            Await st.ReadAsync(buf, 0, buf.Length)
            cts.Cancel()
            resp5.Dispose()
            Await Task.Delay(1500)
            Check(AppCore.Lan.ActiveClients = 0, "disconnect stops generation", "active=" & AppCore.Lan.ActiveClients)

            Await AppCore.Lan.StopAsync()
            Await AppCore.Engine.StopAsync()
            Check(AppCore.Engine.State = EngineState.Stopped, "engine stopped")
        End If
    End Function
End Module
