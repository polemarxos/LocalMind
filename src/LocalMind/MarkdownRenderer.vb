Imports System.IO
Imports System.Reflection
Imports System.Text
Imports System.Text.RegularExpressions
Imports Markdig

Public Module MarkdownRenderer

    ' DisableHtml: model output is untrusted — raw <script>/<img onerror> must never run in the chat view.
    Private ReadOnly Pipeline As MarkdownPipeline =
        New MarkdownPipelineBuilder() _
            .UseAdvancedExtensions() _
            .UseEmphasisExtras() _
            .UseAutoLinks() _
            .UsePipeTables() _
            .UseTaskLists() _
            .UseEmojiAndSmiley() _
            .DisableHtml() _
            .Build()

    Public Function ToHtml(md As String) As String
        If md Is Nothing Then Return ""
        Return MediaLinks(Markdown.ToHtml(NormalizeMath(md), Pipeline))
    End Function

    ' Links to LocalMind's own outputs (songs, speech, videos) become players.
    Private ReadOnly MediaLink As New Regex("<a href=""(https://outputs\.localmind/([^""]+?\.(wav|mp3|mp4|webm)))""[^>]*>([^<]*)</a>", RegexOptions.Compiled Or RegexOptions.IgnoreCase)
    ' Pictures made by LocalMind
    Private ReadOnly OutputPicture As New Regex("<img src=""https://outputs\.localmind/([^""]+)""[^>]*>", RegexOptions.Compiled Or RegexOptions.IgnoreCase)
    ' (older answers have a separate "💾 Export…" link: the buttons under the result replace it)
    Private ReadOnly OldExportLink As New Regex("<p>\s*<a href=""https://action\.localmind/export\?f=[^""]+""[^>]*>[^<]*</a>\s*</p>\s*", RegexOptions.Compiled Or RegexOptions.IgnoreCase)

    ' 🖼🖼 Many results in one paragraph (one picture per line, as many pictures at once are answered): side by side
    Private ReadOnly GalleryPara As New Regex("<p>((?:\s*<img src=""https://outputs\.localmind/[^""]+""[^>]*>\s*){2,})</p>", RegexOptions.Compiled Or RegexOptions.IgnoreCase)
    Private ReadOnly GalleryImg As New Regex("<img src=""https://outputs\.localmind/([^""]+)""([^>]*)>", RegexOptions.Compiled Or RegexOptions.IgnoreCase)
    Private ReadOnly AltText As New Regex("alt=""([^""]*)""", RegexOptions.Compiled Or RegexOptions.IgnoreCase)

    ''' <summary>Pictures side by side, each with its name and small ⬇ 💾 📝 buttons.</summary>
    Private Function Gallery(html As String) As String
        Return GalleryPara.Replace(html,
            Function(m)
                Dim cells = GalleryImg.Matches(m.Groups(1).Value).Cast(Of Match)().Select(
                    Function(g)
                        Dim f = g.Groups(1).Value
                        Dim attrs = g.Groups(2).Value.TrimEnd("/"c, " "c)
                        Dim alt = AltText.Match(attrs)
                        Dim a = Function(path As String, label As String, tip As String) _
                                    $"<a href=""https://action.localmind/{path}"" title=""{Net.WebUtility.HtmlEncode(tip)}"">{label}</a>"
                        Return $"<span class=""cell""><img class=""g"" src=""https://outputs.localmind/{f}""{attrs} onclick=""zoom(this.src)"">" &
                               If(alt.Success AndAlso alt.Groups(1).Value <> "", $"<span class=""cell-name"" title=""{alt.Groups(1).Value}"">{alt.Groups(1).Value}</span>", "") &
                               "<span class=""media-bar cell-bar"">" &
                               a($"download?f={f}", "⬇", Localizer.T("Save in your Downloads folder")) &
                               a($"export?f={f}", "💾", Localizer.T("Choose the folder, name and format")) &
                               a($"prompt?f={f}", "📝", Localizer.T("See the prompt and settings this was made with; copy it or use it again")) &
                               "</span></span>"
                    End Function)
                ' (two or three pictures, e.g. a zoom next to its photo: larger, filling the answer's width)
                Dim list = cells.ToList()
                Return "<div class=""gallery" & If(list.Count <= 3, " big", "") & """>" & String.Concat(list) & "</div>"
            End Function)
    End Function

    Private Function MediaLinks(html As String) As String
        html = OldExportLink.Replace(html, "")
        html = Gallery(html)
        ' (📦 the ZIP of many pictures: a button)
        html = html.Replace("<a href=""https://action.localmind/savezip?", "<a class=""zip-btn"" href=""https://action.localmind/savezip?")
        html = MediaLink.Replace(html, Function(m)
                                           Dim ext = m.Groups(3).Value.ToLowerInvariant()
                                           Dim isVideo = ext = "mp4" OrElse ext = "webm"
                                           Return $"<span class=""media""><span class=""media-title"">{m.Groups(4).Value}</span><br>" &
                                                  If(isVideo, $"<video src=""{m.Groups(1).Value}"" controls preload=""metadata"" style=""max-width:100%""></video>",
                                                              $"<audio src=""{m.Groups(1).Value}"" controls preload=""metadata"" style=""width:100%""></audio>") &
                                                  SaveBar(m.Groups(2).Value, Not isVideo, isVideo:=isVideo) & "</span>"
                                       End Function)
        Return OutputPicture.Replace(html, Function(m) m.Value & SaveBar(m.Groups(1).Value, False, isPicture:=True))
    End Function

    ''' <summary>⬇ The buttons under a result: straight to Downloads (sound as MP3, MP4 or WAV), or 💾 Save as….</summary>
    Private Function SaveBar(escapedName As String, isSound As Boolean, Optional isPicture As Boolean = False, Optional isVideo As Boolean = False) As String
        Dim f = escapedName   ' (already escaped in the link)
        Dim a = Function(path As String, label As String, tip As String) _
                    $"<a href=""https://action.localmind/{path}"" title=""{Net.WebUtility.HtmlEncode(tip)}"">{Net.WebUtility.HtmlEncode(label)}</a>"
        Dim sb As New StringBuilder("<span class=""media-bar"">")
        If isSound Then
            sb.Append(a($"download?f={f}&as=mp3", "⬇ MP3", Localizer.T("Save as MP3 in your Downloads folder")))
            sb.Append(a($"download?f={f}&as=mp4", "⬇ MP4", Localizer.T("Save as an MP4 video (with a waveform) in your Downloads folder")))
            sb.Append(a($"download?f={f}&as=wav", "⬇ WAV", Localizer.T("Save the original WAV in your Downloads folder")))
        Else
            sb.Append(a($"download?f={f}", "⬇ " & Localizer.T("Download"), Localizer.T("Save in your Downloads folder")))
        End If
        sb.Append(a($"export?f={f}", "💾 " & Localizer.T("Save as…"), Localizer.T("Choose the folder, name and format")))
        sb.Append(a($"prompt?f={f}", "📝 " & Localizer.T("Prompt"), Localizer.T("See the prompt and settings this was made with; copy it or use it again")))
        If isPicture Then
            ' 🔁 the same picture again with other seeds · 📌 this seed for the next pictures (same composition)
            sb.Append(a($"variations?f={f}", "🔁 " & Localizer.T("More like this"), Localizer.T("4 more pictures with the same prompt, model and size, each with a different seed")))
            sb.Append(a($"pinseed?f={f}", "📌 " & Localizer.T("Keep seed"), Localizer.T("The next pictures use this picture's seed, so changing a few words keeps the same composition. Press again to release.")))
        End If
        If isVideo Then
            ' 🔁 the same video again with another seed · 📌 this seed for the next videos
            sb.Append(a($"variations?f={f}", "🔁 " & Localizer.T("Again, new seed"), Localizer.T("The same video again (same prompt, model, size, length, pictures and voices) with a different seed")))
            sb.Append(a($"pinseed?f={f}", "📌 " & Localizer.T("Keep seed"), Localizer.T("The next videos use this video's seed: change a few words and send to keep the same motion and framing. Press again to release.")))
        End If
        sb.Append("</span>")
        Return sb.ToString()
    End Function

    ' (for a PDF: players and the buttons under them don't print)
    Private ReadOnly PrintBar As New Regex("<span class=""media-bar( cell-bar)?"">(?:(?!</span>).)*</span>", RegexOptions.Compiled Or RegexOptions.Singleline)
    Private ReadOnly PrintPlayer As New Regex("<(audio|video) src=""https://outputs\.localmind/([^""]+)""[^>]*></\1>", RegexOptions.Compiled Or RegexOptions.IgnoreCase)

    ''' <summary>
    ''' 📄 An answer as a page to print to PDF: light, plain and readable on paper, with its pictures and formulas.
    ''' Songs and videos are named (a PDF can't play them).
    ''' </summary>
    Public Function PrintHtml(md As String, title As String) As String
        Dim body = ToHtml(md)
        body = PrintBar.Replace(body, "")
        body = PrintPlayer.Replace(body, "")   ' (the song or video keeps its title line)
        Dim sb As New StringBuilder()
        sb.AppendLine("<!DOCTYPE html><html><head><meta charset=""utf-8"">")
        sb.AppendLine("<title>" & Net.WebUtility.HtmlEncode(If(title, "LocalMind")) & "</title>")
        sb.AppendLine("<style>" & ReadResource("katex.min.css") & "</style>")
        sb.AppendLine("<style>
  @page { margin: 18mm 16mm; }
  body { font-family: 'Segoe UI', Arial, sans-serif; font-size: 11pt; line-height: 1.5; color: #111; background: #fff; margin: 0; }
  h1.doc-title { font-size: 17pt; margin: 0 0 4px; }
  .doc-date { color: #666; font-size: 9pt; margin-bottom: 16px; border-bottom: 1px solid #ddd; padding-bottom: 8px; }
  h1 { font-size: 16pt; } h2 { font-size: 14pt; } h3 { font-size: 12pt; }
  h1, h2, h3 { page-break-after: avoid; margin: 16px 0 6px; }
  p, li { orphans: 3; widows: 3; }
  img { max-width: 100%; page-break-inside: avoid; border-radius: 4px; margin: 6px 0; }
  pre { background: #f5f5f7; border: 1px solid #e2e2e6; padding: 8px 10px; border-radius: 4px; white-space: pre-wrap; word-wrap: break-word; font-size: 9.5pt; page-break-inside: avoid; }
  code { font-family: Consolas, monospace; background: #f2f2f4; padding: 0 3px; border-radius: 3px; font-size: 9.5pt; }
  pre code { background: none; padding: 0; }
  table { border-collapse: collapse; width: 100%; margin: 8px 0; font-size: 10pt; page-break-inside: avoid; }
  th, td { border: 1px solid #ccc; padding: 5px 8px; text-align: left; }
  th { background: #f0f0f2; }
  blockquote { border-left: 3px solid #ccc; margin: 8px 0; padding: 2px 12px; color: #444; }
  a { color: #1a56db; text-decoration: none; }
  .media-title { font-weight: 600; } .file { color: #555; font-style: italic; }
</style>")
        sb.AppendLine("<script>" & ReadResource("katex.min.js") & "</script>")
        sb.AppendLine("</head><body>")
        If Not String.IsNullOrWhiteSpace(title) Then sb.AppendLine("<h1 class=""doc-title"">" & Net.WebUtility.HtmlEncode(title) & "</h1>")
        sb.AppendLine("<div class=""doc-date"">" & Net.WebUtility.HtmlEncode(DateTime.Now.ToString("d MMMM yyyy, HH:mm")) & " · LocalMind</div>")
        sb.AppendLine(body)
        sb.AppendLine("<script>
  document.querySelectorAll('.math').forEach(function (el) {
    var tex = el.textContent.trim(), display = el.tagName === 'DIV';
    tex = tex.replace(/^\\\(|\\\)$/g, '').replace(/^\\\[|\\\]$/g, '').trim();
    try { katex.render(tex, el, { displayMode: display, throwOnError: false, output: 'html' }); } catch (e) {}
  });
</script>")
        sb.AppendLine("</body></html>")
        Return sb.ToString()
    End Function

    Private ReadOnly CodeSplit As New Regex("(```[\s\S]*?(?:```|$)|`[^`\n]+`)", RegexOptions.Compiled)
    Private ReadOnly DisplayMath As New Regex("\\\[([\s\S]+?)\\\]", RegexOptions.Compiled)
    Private ReadOnly InlineMath As New Regex("\\\(([\s\S]+?)\\\)", RegexOptions.Compiled)

    ''' <summary>
    ''' Models usually write LaTeX as \( … \) and \[ … \]. In Markdown "\(" is just an escaped
    ''' bracket, so convert them to $…$ / $$…$$ (outside code) for the math extension + KaTeX.
    ''' </summary>
    Public Function NormalizeMath(md As String) As String
        If md.IndexOf("\(", StringComparison.Ordinal) < 0 AndAlso md.IndexOf("\[", StringComparison.Ordinal) < 0 Then Return md
        Dim parts = CodeSplit.Split(md)
        Dim sb As New StringBuilder(md.Length + 32)
        For Each part In parts
            If part.StartsWith("`") Then
                sb.Append(part)
            Else
                Dim t = DisplayMath.Replace(part, Function(m) vbLf & "$$" & vbLf & m.Groups(1).Value.Trim() & vbLf & "$$" & vbLf)
                t = InlineMath.Replace(t, Function(m) "$" & m.Groups(1).Value.Trim() & "$")
                sb.Append(t)
            End If
        Next
        Return sb.ToString()
    End Function

    Public Function BalanceFences(md As String) As String
        If String.IsNullOrEmpty(md) Then Return md
        Dim count = 0
        Dim i = 0
        While True
            i = md.IndexOf("```", i, StringComparison.Ordinal)
            If i < 0 Then Exit While
            count += 1
            i += 3
        End While
        If count Mod 2 = 1 Then Return md & vbLf & "```"
        Return md
    End Function

    Friend Function ReadResource(name As String) As String
        Using s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            If s Is Nothing Then Return ""
            Using r As New StreamReader(s)
                Return r.ReadToEnd()
            End Using
        End Using
    End Function

    Private _shell As String

    Public Function ShellHtml() As String
        If _shell IsNot Nothing Then Return _shell
        Dim sb As New StringBuilder()

        sb.AppendLine("<!DOCTYPE html>")
        sb.AppendLine("<html>")
        sb.AppendLine("<head>")
        sb.AppendLine("<meta charset=""utf-8"">")
        sb.AppendLine("<meta name=""viewport"" content=""width=device-width, initial-scale=1"">")
        ' highlight.js is embedded in the exe → syntax highlighting works offline.
        sb.AppendLine("<style>" & ReadResource("hljs-dark.min.css") & "</style>")
        sb.AppendLine("<script>" & ReadResource("hljs.min.js") & "</script>")
        ' KaTeX (fonts inlined) → formulas render offline.
        sb.AppendLine("<style>" & ReadResource("katex.min.css") & "</style>")
        sb.AppendLine("<script>" & ReadResource("katex.min.js") & "</script>")
        Dim cssStart = sb.Length
        sb.AppendLine("<style>")
        sb.AppendLine("  * { box-sizing: border-box; }")
        sb.AppendLine("  :root { color-scheme: dark; }")
        sb.AppendLine("  ::-webkit-scrollbar { width: 10px; height: 10px; } ::-webkit-scrollbar-track { background: transparent; }")
        sb.AppendLine("  ::-webkit-scrollbar-thumb { background: #3a3c42; border-radius: 5px; border: 2px solid #18181b; } ::-webkit-scrollbar-thumb:hover { background: #4a4c54; }")
        sb.AppendLine("  html, body { margin: 0; padding: 0; height: 100%; }")
        sb.AppendLine("  body {")
        sb.AppendLine("    font-family: 'Segoe UI', 'Inter', system-ui, sans-serif;")
        sb.AppendLine("    background: #18181b; color: #e4e4e7;")
        sb.AppendLine("    font-size: 14.5px; line-height: 1.65;")
        sb.AppendLine("    -webkit-font-smoothing: antialiased;")
        sb.AppendLine("  }")
        sb.AppendLine("  #chatBody { padding: 20px 28px 40px 28px; max-width: 980px; margin: 0 auto; }")
        sb.AppendLine("  #empty { color:#a1a1aa; text-align:center; margin-top:10vh; font-size:15px; }")
        sb.AppendLine("  #empty b { color:#fafafa; font-size:20px; display:block; margin-bottom:8px; }")
        sb.AppendLine("  #empty .logo { width:56px; height:56px; border-radius:16px; margin:0 auto 14px auto; background:linear-gradient(135deg,#7c3aed,#2563eb 55%,#06b6d4); display:flex; align-items:center; justify-content:center; font-size:28px; color:#fff; }")
        sb.AppendLine("  #empty h1 { color:#fafafa; font-size:26px; font-weight:600; margin:0 0 6px 0; }")
        sb.AppendLine("  #empty .sub { color:#a1a1aa; margin-bottom:26px; }")
        sb.AppendLine("  #empty .steps { display:flex; gap:12px; justify-content:center; flex-wrap:wrap; margin:0 auto; max-width:760px; }")
        sb.AppendLine("  #empty .step { flex:1 1 200px; background:#222327; border:1px solid #34363b; border-radius:12px; padding:14px 16px; text-align:left; }")
        sb.AppendLine("  #empty .step .n { display:inline-block; width:22px; height:22px; border-radius:11px; background:#2563eb; color:#fff; text-align:center; font-size:12px; line-height:22px; margin-right:8px; font-weight:600; }")
        sb.AppendLine("  #empty .step .t { color:#fafafa; font-weight:600; }")
        sb.AppendLine("  #empty .step .d { color:#a1a1aa; font-size:13px; margin-top:6px; }")
        sb.AppendLine("  #empty .cards { display:grid; grid-template-columns:repeat(auto-fit,minmax(200px,1fr)); gap:10px; max-width:760px; margin:0 auto; }")
        sb.AppendLine("  #empty .card { background:#222327; border:1px solid #34363b; border-radius:12px; padding:12px 14px; text-align:left; cursor:pointer; transition:background .12s,border-color .12s; }")
        sb.AppendLine("  #empty .card:hover { background:#2a2b31; border-color:#2563eb; }")
        sb.AppendLine("  #empty .card .t { color:#fafafa; font-weight:600; font-size:14px; }")
        sb.AppendLine("  #empty .card .d { color:#a1a1aa; font-size:12.5px; margin-top:3px; }")
        sb.AppendLine("  #empty .hint { color:#71717a; font-size:12.5px; margin-top:22px; }")
        sb.AppendLine("  .msg { margin-bottom: 20px; }")
        sb.AppendLine("  .msg.user { display: flex; justify-content: flex-end; }")
        sb.AppendLine("  .msg.user > div { max-width: 78%; }")
        sb.AppendLine("  .msg.user .bubble {")
        sb.AppendLine("    background: #2563eb; color: #fff; padding: 10px 15px;")
        sb.AppendLine("    border-radius: 16px 16px 4px 16px;")
        sb.AppendLine("    white-space: pre-wrap; word-wrap: break-word;")
        sb.AppendLine("  }")
        sb.AppendLine("  .thumbs { display:flex; flex-wrap:wrap; gap:6px; justify-content:flex-end; margin-bottom:6px; }")
        sb.AppendLine("  .thumbs img { max-height: 140px; max-width: 220px; border-radius: 8px; border:1px solid #333; margin:0; cursor:zoom-in; }")
        sb.AppendLine("  .msg.assistant .bubble {")
        sb.AppendLine("    background: #222327; padding: 14px 18px;")
        sb.AppendLine("    border-radius: 16px 16px 16px 4px; border: 1px solid #34363b;")
        sb.AppendLine("    max-width: 96%; overflow-wrap: break-word;")
        sb.AppendLine("  }")
        sb.AppendLine("  .msg .role { font-size: 11px; color: #888; margin-bottom: 6px; letter-spacing: .3px; text-transform: uppercase; }")
        sb.AppendLine("  .msg.user .role { text-align: right; }")
        sb.AppendLine("  .work { display:none; align-items:center; gap:8px; margin:8px 2px 0; color:#a1a1aa; font-size:12.5px; }")
        sb.AppendLine("  .wbar { display:none; height:3px; margin:8px 2px 0; max-width:260px; background:#2a2b30; border-radius:2px; overflow:hidden; }")
        sb.AppendLine("  .wbar i { display:block; height:100%; width:0; background:#3b82f6; border-radius:2px; transition:width .4s ease; }")
        sb.AppendLine("  .work .spin { width:12px; height:12px; border:2px solid #3f3f46; border-top-color:#3b82f6; border-radius:50%; animation: lmspin .8s linear infinite; flex:none; }")
        sb.AppendLine("  @keyframes lmspin { to { transform: rotate(360deg); } }")
        sb.AppendLine("  body.busy .meta .mdel { display:none; }")
        sb.AppendLine("  .uactions { display:flex; gap:4px; justify-content:flex-end; margin-top:4px; opacity:0; transition:opacity .15s; }")
        sb.AppendLine("  .msg.user:hover .uactions { opacity:1; }")
        sb.AppendLine("  body.busy .uactions .ua:first-child, body.busy .uactions .ua:last-child { display:none; }")
        sb.AppendLine("  .ua { background:transparent; color:#a1a1aa; border:1px solid transparent; border-radius:6px; padding:2px 8px; font-size:11.5px; cursor:pointer; font-family:inherit; }")
        sb.AppendLine("  .ua:hover { background:#2a2b30; color:#e4e4e7; border-color:#3a3b41; }")
        sb.AppendLine("  .msg.user.editing > .editbox { width:78%; }")
        sb.AppendLine("  .editbox { background:#1c1d21; border:1px solid #2563eb; border-radius:14px; padding:10px 12px; box-shadow:0 0 0 3px rgba(37,99,235,.18); }")
        sb.AppendLine("  .editbox textarea { width:100%; box-sizing:border-box; background:transparent; color:#f4f4f5; border:none; outline:none; resize:none; font:inherit; line-height:1.5; }")
        sb.AppendLine("  .editbar { display:flex; gap:8px; align-items:center; justify-content:flex-end; margin-top:8px; }")
        sb.AppendLine("  .ehint { color:#71717a; font-size:11px; margin-right:auto; }")
        sb.AppendLine("  .editbar button { border-radius:8px; padding:5px 14px; font-size:12.5px; cursor:pointer; font-family:inherit; }")
        sb.AppendLine("  .ecancel { background:transparent; color:#d4d4d8; border:1px solid #3f3f46; }")
        sb.AppendLine("  .ecancel:hover { background:#27272a; }")
        sb.AppendLine("  .esend { background:#2563eb; color:#fff; border:1px solid #2563eb; }")
        sb.AppendLine("  .esend:hover { background:#1d4ed8; }")
        sb.AppendLine("  .meta { font-size: 11px; color: #777; margin-top: 6px; display:flex; gap:10px; align-items:center; }")
        sb.AppendLine("  .meta button { background:#333; color:#ccc; border:1px solid #444; border-radius:4px; padding:1px 8px; font-size:11px; cursor:pointer; }")
        sb.AppendLine("  .meta button:hover { background:#444; }")
        sb.AppendLine("  @keyframes pulse { 50% { opacity: .7; } }")
        sb.AppendLine("  .bubble p { margin: 0 0 12px 0; }")
        sb.AppendLine("  .bubble p:last-child { margin-bottom: 0; }")
        sb.AppendLine("  .bubble strong, .bubble b { color: #ffffff; font-weight: 700; }")
        sb.AppendLine("  .bubble em, .bubble i { color: #e0c98b; font-style: italic; }")
        sb.AppendLine("  .bubble del { color: #777; }")
        sb.AppendLine("  .bubble mark { background: #4a3f17; color: #ffe98a; padding: 0 3px; border-radius: 2px; }")
        sb.AppendLine("  .bubble h1, .bubble h2, .bubble h3, .bubble h4, .bubble h5, .bubble h6 {")
        sb.AppendLine("    color: #ffffff; margin: 20px 0 10px 0; line-height: 1.3; font-weight: 600;")
        sb.AppendLine("  }")
        sb.AppendLine("  .bubble h1:first-child, .bubble h2:first-child, .bubble h3:first-child { margin-top: 0; }")
        sb.AppendLine("  .bubble h1 { font-size: 1.6em; border-bottom: 1px solid #3a3a3a; padding-bottom: 6px; }")
        sb.AppendLine("  .bubble h2 { font-size: 1.35em; border-bottom: 1px solid #333; padding-bottom: 4px; }")
        sb.AppendLine("  .bubble h3 { font-size: 1.15em; color: #4ea1ff; }")
        sb.AppendLine("  .bubble h4 { font-size: 1.05em; color: #9cdcfe; }")
        sb.AppendLine("  .bubble h5 { font-size: 1em; color: #9cdcfe; }")
        sb.AppendLine("  .bubble h6 { font-size: 0.9em; color: #888; text-transform: uppercase; letter-spacing: .5px; }")
        sb.AppendLine("  .bubble ul, .bubble ol { margin: 0 0 12px 0; padding-left: 24px; }")
        sb.AppendLine("  .bubble li { margin: 4px 0; }")
        sb.AppendLine("  .bubble li > p { margin: 0; }")
        sb.AppendLine("  .bubble li::marker { color: #4ea1ff; }")
        sb.AppendLine("  pre {")
        sb.AppendLine("    background: #1a1a1a !important; border: 1px solid #333;")
        sb.AppendLine("    border-radius: 8px; padding: 14px 16px; overflow-x: auto;")
        sb.AppendLine("    position: relative; margin: 12px 0; font-size: 13px; line-height: 1.5;")
        sb.AppendLine("  }")
        sb.AppendLine("  pre code.hljs { background: transparent; padding: 0; }")
        sb.AppendLine("  code { font-family: 'Cascadia Code', 'Consolas', 'Courier New', monospace; font-size: 13px; }")
        sb.AppendLine("  :not(pre) > code { background: #2d2d30; color: #ce9178; padding: 2px 6px; border-radius: 4px; font-size: 0.92em; }")
        sb.AppendLine("  .copy-btn {")
        sb.AppendLine("    position: absolute; top: 8px; right: 8px;")
        sb.AppendLine("    background: #3c3c3c; color: #ddd;")
        sb.AppendLine("    border: 1px solid #555; border-radius: 4px;")
        sb.AppendLine("    padding: 3px 10px; cursor: pointer; font-size: 11px;")
        sb.AppendLine("    opacity: 0; transition: opacity .15s;")
        sb.AppendLine("  }")
        sb.AppendLine("  pre:hover .copy-btn { opacity: 1; }")
        sb.AppendLine("  .copy-btn:hover { background: #4a4a4a; }")
        sb.AppendLine("  a { color: #4ea1ff; text-decoration: none; border-bottom: 1px dotted #4ea1ff; }")
        sb.AppendLine("  a:hover { color: #79b8ff; border-bottom-style: solid; }")
        sb.AppendLine("  blockquote {")
        sb.AppendLine("    border-left: 3px solid #4ea1ff; margin: 12px 0; padding: 6px 14px;")
        sb.AppendLine("    background: #2a2a2b; border-radius: 0 6px 6px 0; color: #bbb; font-style: italic;")
        sb.AppendLine("  }")
        sb.AppendLine("  blockquote p { margin: 4px 0; }")
        sb.AppendLine("  table { border-collapse: collapse; margin: 12px 0; width: 100%; font-size: 0.95em; }")
        sb.AppendLine("  th, td { border: 1px solid #3a3a3a; padding: 8px 12px; text-align: left; }")
        sb.AppendLine("  th { background: #2d2d30; color: #e4e4e7; font-weight: 600; }")
        sb.AppendLine("  tr:nth-child(even) td { background: #232324; }")
        sb.AppendLine("  hr { border: none; border-top: 1px solid #3a3a3a; margin: 20px 0; }")
        sb.AppendLine("  img { max-width: 100%; border-radius: 6px; margin: 8px 0; }")
        sb.AppendLine("  .media-bar { display:flex; flex-wrap:wrap; gap:6px; margin:2px 0 12px; font-size:12px; }")
        sb.AppendLine("  .media-bar a { padding:3px 10px; border:1px solid #3a3d48; border-radius:12px; color:#cfd3dc; background:#24262d; text-decoration:none; }")
        sb.AppendLine("  .media-bar a:hover { background:#2f3240; border-color:#4ea1ff; color:#fff; }")
        sb.AppendLine("  .media .media-bar { margin-top:6px; }")
        sb.AppendLine("  .gallery { display:grid; grid-template-columns:repeat(auto-fill,minmax(170px,1fr)); gap:10px; margin:10px 0; }")
        sb.AppendLine("  .gallery .cell { display:flex; flex-direction:column; min-width:0; background:#1d1e22; border:1px solid #33353d; border-radius:8px; padding:6px; }")
        sb.AppendLine("  .gallery img.g { width:100%; height:170px; object-fit:contain; margin:0; border-radius:6px; cursor:zoom-in; background:repeating-conic-gradient(#3a3a3f 0 25%, #2c2c31 0 50%) 0 0/16px 16px; }")
        sb.AppendLine("  .gallery.big { grid-template-columns:repeat(auto-fit,minmax(240px,1fr)); }")
        sb.AppendLine("  .gallery.big img.g { height:min(380px,48vh); }")
        sb.AppendLine("  .gallery .cell-name { font-size:11.5px; color:#9a9aa2; margin-top:4px; white-space:nowrap; overflow:hidden; text-overflow:ellipsis; text-align:center; }")
        sb.AppendLine("  .gallery .cell-bar { justify-content:center; gap:4px; margin:4px 0 0; }")
        sb.AppendLine("  .gallery .cell-bar a { padding:1px 9px; }")
        sb.AppendLine("  a.zip-btn { display:inline-block; padding:6px 16px; border:1px solid #2f6b47; border-radius:16px; background:#1f3a2a; color:#d1fae5; text-decoration:none; font-weight:600; }")
        sb.AppendLine("  a.zip-btn:hover { background:#28503a; border-color:#4caf7a; color:#fff; border-bottom-style:solid; }")
        sb.AppendLine("  #toast { position:fixed; left:50%; bottom:18px; transform:translateX(-50%); background:#1f3a2a; color:#d1fae5; border:1px solid #2f6b47; padding:8px 14px; border-radius:10px; font-size:13px; display:none; z-index:10; max-width:80%; }")
        sb.AppendLine("  #toast.warn { background:#3a2a1f; color:#fde7d1; border-color:#6b4a2f; }")
        sb.AppendLine("  #updbar { position:fixed; top:12px; right:14px; width:340px; max-width:calc(100% - 28px); background:#1d2433; color:#e5e7eb; border:1px solid #33456b; border-radius:12px; padding:12px 14px 12px; box-shadow:0 8px 24px rgba(0,0,0,.45); display:none; z-index:12; font-size:13px; }")
        sb.AppendLine("  #updbar .t { font-weight:600; margin-bottom:6px; }")
        sb.AppendLine("  #updbar .l { color:#b9c3d6; font-size:12.5px; line-height:1.55; margin-bottom:10px; word-break:break-word; }")
        sb.AppendLine("  #updbar .b { display:flex; gap:8px; justify-content:flex-end; }")
        sb.AppendLine("  #updbar button { font:inherit; font-size:12.5px; padding:5px 12px; border-radius:8px; border:1px solid #3a3d48; background:#24262d; color:#e5e7eb; cursor:pointer; }")
        sb.AppendLine("  #updbar button.p { background:#2563eb; border-color:#2563eb; color:#fff; font-weight:600; }")
        sb.AppendLine("  #updbar button:hover { filter:brightness(1.15); }")
        sb.AppendLine("  .cursor-inline::after { content: '\25CA'; animation: blink 1s steps(2) infinite; color: #4ea1ff; margin-left: 2px; }")
        sb.AppendLine("  @keyframes blink { 50% { opacity: 0; } }")
        sb.AppendLine("  .waiting { color:#888; font-style:italic; }
  .katex { font-size: 1.08em; } div.math { overflow-x: auto; overflow-y: hidden; margin: 10px 0; }")
        sb.AppendLine("  #lightbox { position:fixed; inset:0; background:rgba(0,0,0,.85); display:none; align-items:center; justify-content:center; z-index:9; cursor:zoom-out; }")
        sb.AppendLine("  #lightbox img { max-width:95%; max-height:95%; }")
        ' ---- thinking panel ----
        sb.AppendLine("  .thinking { background: #17171a; border-left: 3px solid #7c6cd4; border-radius: 6px; padding: 8px 12px; margin-bottom: 10px; font-size: 13px; color: #a0a0a8; }")
        sb.AppendLine("  .thinking summary { cursor: pointer; font-weight: 600; color: #9d8ee8; user-select: none; padding: 2px 0; outline: none; }")
        sb.AppendLine("  .thinking summary:hover { color: #b8aaf5; }")
        sb.AppendLine("  .thinking[open] summary { margin-bottom: 8px; }")
        sb.AppendLine("  .thinking-content { max-height: 320px; overflow-y: auto; padding-right: 8px; font-size: 12.5px; line-height: 1.55; color: #9a9aa2; border-top: 1px solid #2a2a2e; padding-top: 8px; }")
        sb.AppendLine("  .thinking-content p { margin: 0 0 8px 0; }")
        sb.AppendLine("  .thinking-content p:last-child { margin-bottom: 0; }")
        sb.AppendLine("  .thinking-content code { background: #26262b; color: #b8aaf5; padding: 1px 5px; border-radius: 3px; font-size: 11.5px; }")
        sb.AppendLine("  .thinking-content pre { background: #121216 !important; border: 1px solid #2a2a2e; padding: 8px 10px; font-size: 11.5px; margin: 6px 0; }")
        sb.AppendLine("  .thinking-content h1, .thinking-content h2, .thinking-content h3, .thinking-content h4, .thinking-content h5, .thinking-content h6 { color: #b8aaf5; font-size: 13px; margin: 8px 0 4px 0; }")
        sb.AppendLine("  .thinking-content ul, .thinking-content ol { padding-left: 20px; margin: 4px 0; }")
        sb.AppendLine("</style>")
        Dim themed = Theme.MapCss(sb.ToString(cssStart, sb.Length - cssStart))
        sb.Length = cssStart
        sb.Append(themed)
        sb.AppendLine("</head>")
        sb.AppendLine("<body>")
        sb.AppendLine("<div id='chatBody'></div>")
        sb.AppendLine("<div id='lightbox' onclick='this.style.display=""none""'><img id='lightboxImg'></div>")
        sb.AppendLine("<div id='toast'></div>")
        sb.AppendLine("<div id='updbar'></div>")
        sb.AppendLine("<script>")
        sb.AppendLine(Js)
        sb.AppendLine("</script>")
        sb.AppendLine("</body>")
        sb.AppendLine("</html>")

        _shell = sb.ToString()
        Return _shell
    End Function

    Private Const Js As String = "
  var L = {};
  function tr(s) { return L[s] || s; }
  function esc(s) { return (s || '').replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;'); }
  // Only auto-scroll when the user is already at the bottom, so they can read back while a reply streams.
  function nearBottom() { return (window.innerHeight + window.scrollY) >= document.body.scrollHeight - 120; }
  var stick = true;
  window.addEventListener('scroll', function () { stick = nearBottom(); });
  function scroll(force) { if (force || stick) window.scrollTo(0, document.body.scrollHeight); }
  function body() { return document.getElementById('chatBody'); }
  function clearAll() { body().innerHTML = ''; stick = true; }
  function showEmpty(html) { body().innerHTML = '<div id=""empty"">' + html + '</div>'; }
  function usePrompt(el) { try { window.chrome.webview.postMessage({ type: 'prompt', text: el.getAttribute('data-p') }); } catch (e) {} }
  function removeEmpty() { var e = document.getElementById('empty'); if (e) e.remove(); }
  // (right-click on a result: LocalMind is told, so a Save-as from this menu saves only where the browser's window says)
  document.addEventListener('contextmenu', function (e) {
    var t = e.target && e.target.closest ? e.target.closest('img,video,audio,a') : null;
    var u = t ? (t.currentSrc || t.src || t.href || '') : '';
    if (u.indexOf('outputs.localmind') >= 0) { try { window.chrome.webview.postMessage({ type: 'mediamenu' }); } catch (x) {} }
  }, true);
  // 🔄 engines with a new version: a card at the top right with Update now / Later
  function showUpdates(n) {
    var d = document.getElementById('updbar');
    d.innerHTML = '';
    var t = document.createElement('div'); t.className = 't'; t.textContent = n.title; d.appendChild(t);
    var l = document.createElement('div'); l.className = 'l';
    (n.lines || []).forEach(function (x) { var r = document.createElement('div'); r.textContent = x; l.appendChild(r); });
    d.appendChild(l);
    var b = document.createElement('div'); b.className = 'b';
    var later = document.createElement('button'); later.textContent = n.later; later.onclick = hideUpdates;
    var now = document.createElement('button'); now.className = 'p'; now.textContent = n.now;
    now.onclick = function () { hideUpdates(); try { window.chrome.webview.postMessage({ type: 'updates-now' }); } catch (x) {} };
    b.appendChild(later); b.appendChild(now); d.appendChild(b);
    d.style.display = 'block';
  }
  function hideUpdates() { var d = document.getElementById('updbar'); if (d) d.style.display = 'none'; }
  function zoom(src) { document.getElementById('lightboxImg').src = src; document.getElementById('lightbox').style.display = 'flex'; }
  // ⬇ a short note (saved to Downloads…) for a few seconds
  var toastTimer = null;
  function toast(text, warn, ms) {
    var t = document.getElementById('toast');
    t.textContent = text; t.className = warn ? 'warn' : ''; t.style.display = 'block';
    clearTimeout(toastTimer);
    // (ms = 0: stays until the next note, for work in progress)
    if (ms !== 0) toastTimer = setTimeout(function () { t.style.display = 'none'; }, ms || (warn ? 7000 : 4000));
  }

  function userNode(text, imgs, ui) {
    var d = document.createElement('div');
    d.className = 'msg user';
    d.setAttribute('data-u', ui);
    var thumbs = '';
    if (imgs && imgs.length) {
      thumbs = '<div class=""thumbs"">' + imgs.map(function (s) { return '<img src=""' + s + '"" onclick=""zoom(this.src)"">'; }).join('') + '</div>';
    }
    d.innerHTML = '<div><div class=""role"">' + tr('You') + '</div>' + thumbs + (text ? '<div class=""bubble"">' + esc(text) + '</div>' : '') +
      '<div class=""uactions""><button class=""ua"" title=""' + tr('Edit message') + '"">✏ ' + tr('Edit') + '</button><button class=""ua"">⧉ ' + tr('Copy') + '</button><button class=""ua"" title=""' + tr('Delete this message and its answer') + '"">🗑 ' + tr('Delete') + '</button></div></div>';
    d.setAttribute('data-text', text || '');
    var bs = d.querySelectorAll('.ua');
    bs[0].onclick = function () { startEdit(d); };
    bs[1].onclick = function () { copyToClipboard(d.getAttribute('data-text'), bs[1]); };
    bs[2].onclick = function () { deleteMsg(d); };
    return d;
  }
  function appendUser(text, imgs) { removeEmpty(); body().appendChild(userNode(text, imgs, document.querySelectorAll('.msg.user').length)); scroll(true); }
  function setBusy(b) { if (b) document.body.classList.add('busy'); else document.body.classList.remove('busy'); }
  function startEdit(d) {
    if (document.body.classList.contains('busy') || d.classList.contains('editing')) return;
    var open = document.querySelector('.msg.user.editing'); if (open) open._cancel();
    var inner = d.firstChild, old = d.getAttribute('data-text');
    var box = document.createElement('div'); box.className = 'editbox';
    box.innerHTML = '<textarea rows=""3""></textarea><div class=""editbar""><span class=""ehint"">' + tr('Enter sends · Shift+Enter new line · Esc cancels') + '</span><button class=""ecancel"">' + tr('Cancel') + '</button><button class=""esend"">' + tr('Send') + '</button></div>';
    var ta = box.querySelector('textarea'); ta.value = old;
    function fit() { ta.style.height = 'auto'; ta.style.height = Math.min(ta.scrollHeight + 2, 360) + 'px'; }
    function cancel() { d.classList.remove('editing'); box.remove(); inner.style.display = ''; }
    function send() {
      var t = ta.value.replace(/\s+$/, '');
      if (!t.trim() && !d.querySelector('.thumbs')) return;
      if (t === old) { cancel(); return; }
      if (document.body.classList.contains('busy')) { box.querySelector('.ehint').textContent = tr('Wait for the answer to finish (or press Stop), then edit.'); return; }
      var b = d.querySelector('.bubble');
      cancel();
      if (b) b.textContent = t;
      d.setAttribute('data-edit', t); d.setAttribute('data-text', t);
      // everything after this message is replaced by the new answer
      while (d.nextSibling) d.parentNode.removeChild(d.nextSibling);
      try { window.chrome.webview.postMessage({ type: 'edit', index: parseInt(d.getAttribute('data-u'), 10), text: t }); } catch (e) {}
    }
    d._cancel = cancel;
    box.querySelector('.ecancel').onclick = cancel;
    box.querySelector('.esend').onclick = send;
    ta.addEventListener('input', fit);
    ta.addEventListener('keydown', function (e) {
      if (e.key === 'Escape') { e.preventDefault(); cancel(); }
      else if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); send(); }
    });
    inner.style.display = 'none'; d.classList.add('editing'); d.appendChild(box);
    fit(); ta.focus(); ta.setSelectionRange(ta.value.length, ta.value.length);
  }

  function assistantNode(id) {
    var d = document.createElement('div');
    d.className = 'msg assistant'; d.id = id;
    d.innerHTML = '<div><div class=""role"">' + tr('Assistant') + '</div><div class=""bubble"" id=""' + id + '-bubble""></div><div class=""bubble made"" id=""' + id + '-made"" style=""display:none""></div><div class=""wbar"" id=""' + id + '-bar""><i></i></div><div class=""work"" id=""' + id + '-work""><span class=""spin""></span><span class=""wt""></span></div><div class=""meta"" id=""' + id + '-meta""></div></div>';
    return d;
  }
  // (a bubble with nothing in it yet — the thinking shown, the picture still to come — is hidden, not an empty box)
  function fitBubble(b) {
    if (!b) return;
    var blank = b.textContent.replace(/\s+/g, '') === '' && !b.querySelector('img,video,audio,svg,table,canvas,hr,iframe,.media');
    b.style.display = blank ? 'none' : '';
  }
  function appendAssistantStart(id) {
    removeEmpty();
    body().appendChild(assistantNode(id));
    document.getElementById(id + '-bubble').innerHTML = '<span class=""waiting"">…</span>';
    scroll(true);
  }

  function ensureThinkingPanel(id) {
    var existing = document.getElementById(id + '-thinking');
    if (existing) return existing;
    var bubble = document.getElementById(id + '-bubble');
    if (!bubble) return null;
    var details = document.createElement('details');
    details.id = id + '-thinking'; details.className = 'thinking'; details.open = true;
    details.innerHTML = '<summary>' + tr('💭 Thinking…') + '</summary><div class=""thinking-content"" id=""' + id + '-thinking-body""></div>';
    bubble.parentElement.insertBefore(details, bubble);
    var w = bubble.querySelector('.waiting'); if (w) w.remove();
    fitBubble(bubble);
    return details;
  }
  function setThinkingHtml(id, html) {
    ensureThinkingPanel(id);
    var b = document.getElementById(id + '-thinking-body');
    if (!b) return;
    b.innerHTML = html; b.scrollTop = b.scrollHeight; scroll();
  }
  function collapseThinking(id) {
    var panel = document.getElementById(id + '-thinking');
    if (!panel) return;
    panel.open = false;
    var s = panel.querySelector('summary'); if (s) s.textContent = tr('💭 Thinking (click to expand)');
  }
  function setAssistantHtml(id, html) {
    var b = document.getElementById(id + '-bubble');
    if (!b) return;
    b.innerHTML = html;
    var last = b.lastElementChild;
    var caret = document.createElement('span'); caret.className = 'cursor-inline';
    if (last && /^(P|LI|H1|H2|H3|H4|H5|H6|TD|TH)$/.test(last.tagName)) last.appendChild(caret); else b.appendChild(caret);
    fitBubble(b);
    scroll();
  }
  // Progress of the work (loading a model, drawing 40%…) shown right under the answer, not only in the status bar.
  function setStatusText(id, text) {
    var b = document.getElementById(id + '-bubble');
    if (b && b.querySelector('.waiting')) { b.querySelector('.waiting').textContent = text; return; }
    var w = document.getElementById(id + '-work');
    if (!w || w.getAttribute('data-done')) return;   // (late updates after the answer is finished are ignored)
    if (!text || /^(Done|Έγινε|Έτοιμο)(\s|\(|$)/.test(text)) { w.style.display = 'none'; return; }
    w.querySelector('.wt').textContent = text;
    w.style.display = 'flex';
    scroll();
  }
  // the thin bar above the work text: how much of the whole request is done (all its steps)
  function setProgress(id, pct) {
    var b = document.getElementById(id + '-bar');
    if (!b || b.getAttribute('data-done')) return;
    if (pct < 0) { b.style.display = 'none'; return; }
    b.style.display = 'block';
    b.firstChild.style.width = Math.max(0, Math.min(100, pct)) + '%';
  }
  function readingDone() {}
  function msgIndex(node) { return Array.prototype.indexOf.call(document.querySelectorAll('.msg.user, .msg.assistant'), node); }
  function deleteMsg(node) { try { window.chrome.webview.postMessage({ type: 'deletemsg', index: msgIndex(node) }); } catch (e) {} }

  function copyToClipboard(text, btn) {
    function flash() { if (!btn) return; var old = btn.textContent; btn.textContent = tr('Copied!'); setTimeout(function () { btn.textContent = old; }, 1200); }
    try {
      if (window.chrome && window.chrome.webview && window.chrome.webview.postMessage) {
        window.chrome.webview.postMessage({ type: 'copy', text: text }); flash(); return;
      }
    } catch (e) {}
    if (navigator.clipboard && window.isSecureContext) { navigator.clipboard.writeText(text).then(flash).catch(function () { execCommandCopy(text); flash(); }); return; }
    execCommandCopy(text); flash();
  }
  function execCommandCopy(text) {
    var ta = document.createElement('textarea');
    ta.value = text; ta.setAttribute('readonly', ''); ta.style.position = 'fixed'; ta.style.top = '-1000px'; ta.style.opacity = '0';
    document.body.appendChild(ta); ta.focus(); ta.select();
    try { document.execCommand('copy'); } catch (e) {}
    document.body.removeChild(ta);
  }
  // Render $…$ / $$…$$ produced by Markdig's math extension with KaTeX.
  function renderMath(root) {
    if (!window.katex) return;
    root.querySelectorAll('.math').forEach(function (el) {
      if (el.getAttribute('data-done')) return;
      var tex = el.textContent.trim(), display = el.tagName === 'DIV';
      tex = tex.replace(/^\\\(|\\\)$/g, '').replace(/^\\\[|\\\]$/g, '').trim();
      try { katex.render(tex, el, { displayMode: display, throwOnError: false, output: 'html' }); el.setAttribute('data-done', '1'); } catch (e) {}
    });
  }
  function decorate(b) {
    renderMath(b);
    b.querySelectorAll('pre').forEach(function (pre) {
      var codeEl = pre.querySelector('code');
      if (codeEl && window.hljs) { try { hljs.highlightElement(codeEl); } catch (e) {} }
      if (pre.querySelector('.copy-btn')) return;
      var btn = document.createElement('button');
      btn.className = 'copy-btn'; btn.textContent = tr('Copy');
      btn.onclick = function (ev) { ev.stopPropagation(); copyToClipboard(codeEl ? codeEl.innerText : pre.innerText, btn); };
      pre.appendChild(btn);
    });
  }
  // Pictures, videos and songs made so far, shown while the next step runs.
  function setMade(id, html) {
    var m = document.getElementById(id + '-made');
    if (!m) return;
    m.innerHTML = html; m.style.display = html ? 'block' : 'none';
    decorate(m); scroll();
  }
  function finalizeAssistant(id, html, thinkingHtml, meta) {
    var b = document.getElementById(id + '-bubble');
    if (!b) return;
    var mm = document.getElementById(id + '-made'); if (mm) mm.remove();
    var bb = document.getElementById(id + '-bar'); if (bb) { bb.style.display = 'none'; bb.setAttribute('data-done', '1'); }
    var wk = document.getElementById(id + '-work'); if (wk) { wk.style.display = 'none'; wk.setAttribute('data-done', '1'); }
    b.innerHTML = html;
    decorate(b);
    fitBubble(b);
    if (thinkingHtml) {
      var panel = ensureThinkingPanel(id);
      if (panel) {
        var tb = document.getElementById(id + '-thinking-body'); if (tb) { tb.innerHTML = thinkingHtml; renderMath(tb); }
        panel.open = false;
        var s = panel.querySelector('summary'); if (s) s.textContent = tr('💭 Thinking (click to expand)');
      }
    }
    var m = document.getElementById(id + '-meta');
    if (m) {
      m.innerHTML = '';
      var c = document.createElement('button'); c.textContent = tr('Copy answer');
      c.onclick = function () { copyToClipboard(b.innerText, c); };
      m.appendChild(c);
      // 📦 an answer with code: all its files in one ZIP
      if (b.querySelector('pre')) {
        var zb = document.createElement('button'); zb.textContent = tr('📦 Save files (ZIP)'); zb.title = tr('Save every code block of this answer as files, in one ZIP');
        zb.onclick = function () { try { window.chrome.webview.postMessage({ type: 'zipfiles', index: msgIndex(document.getElementById(id)) }); } catch (e) {} };
        m.appendChild(zb);
      }
      var ex = document.createElement('button'); ex.textContent = tr('💾 Export'); ex.title = tr('Save this answer as PDF, Word, Excel, LibreOffice…');
      ex.onclick = function () { try { window.chrome.webview.postMessage({ type: 'exportmsg', index: msgIndex(document.getElementById(id)) }); } catch (e) {} };
      m.appendChild(ex);
      var del = document.createElement('button'); del.textContent = '🗑 ' + tr('Delete'); del.className = 'mdel'; del.title = tr('Delete this answer');
      del.onclick = function () { deleteMsg(document.getElementById(id)); };
      m.appendChild(del);
      if (meta) { var sp = document.createElement('span'); sp.textContent = meta; m.appendChild(sp); }
    }
    scroll();
  }
  // Rebuild a whole conversation in one call (much faster than one call per message).
  function loadAll(items) {
    clearAll();
    var frag = document.createDocumentFragment();
    var finals = [];
    var ui = 0;
    items.forEach(function (it, i) {
      if (it.role === 'user') { frag.appendChild(userNode(it.text, it.imgs, ui++)); }
      else { var id = 'h' + i; frag.appendChild(assistantNode(id)); finals.push([id, it]); }
    });
    body().appendChild(frag);
    finals.forEach(function (f) { finalizeAssistant(f[0], f[1].html, f[1].thinkingHtml, f[1].meta); });
    scroll(true);
  }
"
End Module
