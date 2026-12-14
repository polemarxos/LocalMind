Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.IO.Compression
Imports System.Linq
Imports System.Text
Imports System.Text.RegularExpressions

''' <summary>
''' 📦 The files in an answer: every fenced code block, named by the path written just before it ("`src/app.py`",
''' "**index.html**", "### main.py", "File: style.css") or in its fence ("```python app.py", "```js title=app.js"),
''' else file1.py, file2.js… by its language. Saved together as one ZIP, folders kept.
''' </summary>
Public Module CodeFiles

    Public Class CodeFile
        Public Property Path As String
        Public Property Text As String
    End Class

    Private ReadOnly FenceRx As New Regex("^(?<ind>[ \t]{0,3})(?<f>`{3,}|~{3,})[ \t]*(?<info>[^\r\n`]*)\r?\n(?<body>.*?)\r?\n\k<ind>\k<f>[ \t]*$",
                                          RegexOptions.Multiline Or RegexOptions.Singleline Or RegexOptions.Compiled)
    ' a file path: letters, digits, . _ - / \ , with an extension (or a known name such as Dockerfile)
    Private Const PathPat As String = "(?<p>(?:[\w.\-]+[/\\])*(?:[\w\-][\w.\-]*\.[A-Za-z0-9]{1,8}|Dockerfile|Makefile|Procfile|LICENSE|README))"
    Private ReadOnly BeforeRx As New Regex("^\s*(?:#{1,6}\s*|[-*]\s*|\d+[.)]\s*)?(?:\*\*|__)?(?:file(?:name)?\s*[:：]\s*|📄\s*)?[`'""]?" & PathPat & "[`'""]?(?:\*\*|__)?\s*[:：]?\s*(?:\(.*\))?\s*$",
                                           RegexOptions.IgnoreCase Or RegexOptions.Compiled)
    Private ReadOnly InfoRx As New Regex("(?:^|[\s:])(?:title|file(?:name)?|name)?\s*=?\s*[""']?" & PathPat & "[""']?\s*$", RegexOptions.IgnoreCase Or RegexOptions.Compiled)

    Private ReadOnly Ext As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
        {"python", "py"}, {"py", "py"}, {"javascript", "js"}, {"js", "js"}, {"typescript", "ts"}, {"ts", "ts"}, {"tsx", "tsx"}, {"jsx", "jsx"},
        {"html", "html"}, {"css", "css"}, {"json", "json"}, {"csharp", "cs"}, {"cs", "cs"}, {"c#", "cs"}, {"vb", "vb"}, {"vbnet", "vb"}, {"vb.net", "vb"},
        {"java", "java"}, {"kotlin", "kt"}, {"kt", "kt"}, {"swift", "swift"}, {"go", "go"}, {"rust", "rs"}, {"rs", "rs"}, {"c", "c"}, {"cpp", "cpp"}, {"c++", "cpp"},
        {"h", "h"}, {"php", "php"}, {"ruby", "rb"}, {"rb", "rb"}, {"sql", "sql"}, {"bash", "sh"}, {"sh", "sh"}, {"shell", "sh"}, {"powershell", "ps1"}, {"ps1", "ps1"},
        {"bat", "bat"}, {"cmd", "cmd"}, {"yaml", "yml"}, {"yml", "yml"}, {"xml", "xml"}, {"markdown", "md"}, {"md", "md"}, {"toml", "toml"}, {"ini", "ini"},
        {"dart", "dart"}, {"lua", "lua"}, {"r", "r"}, {"scss", "scss"}, {"vue", "vue"}, {"svelte", "svelte"}, {"dockerfile", "Dockerfile"}, {"gradle", "gradle"}}

    ' "make me an app / a program / a website / a script / the code for…", "φτιάξε μου μια εφαρμογή…"
    Private ReadOnly AskRx As New Regex("\b(app|application|program|software|website|web ?site|web ?page|web ?app|script|game|tool|extension|plugin|bot|api|cli|code|project|source)\b|" &
                                        "\.(py|js|ts|html|cs|vb|java|kt|cpp|go|rs)\b|εφαρμογ|πρόγραμμα|προγραμμα|ιστοσελίδ|ιστοσελιδ|κώδικ|κωδικ|παιχνίδι|σενάριο",
                                        RegexOptions.IgnoreCase Or RegexOptions.Compiled)

    Public Function AsksForCode(text As String) As Boolean
        Return Not String.IsNullOrWhiteSpace(text) AndAlso AskRx.IsMatch(text)
    End Function

    ''' <summary>The code blocks of an answer as files (empty when there is none).</summary>
    Public Function FromAnswer(markdown As String) As List(Of CodeFile)
        Dim result As New List(Of CodeFile)()
        If String.IsNullOrEmpty(markdown) Then Return result
        Dim used As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim counter = 0
        Dim unnamed As New List(Of Integer)()
        For Each m As Match In FenceRx.Matches(markdown)
            Dim info = m.Groups("info").Value.Trim()
            Dim body = m.Groups("body").Value
            If body.Trim() = "" Then Continue For
            Dim lang = info.Split({" "c, ":"c, "{"c}, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()
            Dim name As String = Nothing
            ' 1. in the fence: ```python app.py · ```js title="app.js" · ```app.py
            Dim im = InfoRx.Match(info)
            If im.Success Then name = im.Groups("p").Value
            ' 2. on the line(s) just before it
            If name Is Nothing Then
                Dim before = markdown.Substring(0, m.Index).TrimEnd().Split({vbLf}, StringSplitOptions.None)
                For Each l In before.Reverse().Take(2)
                    Dim bm = BeforeRx.Match(l.TrimEnd(vbCr))
                    If bm.Success Then
                        name = bm.Groups("p").Value
                        Exit For
                    End If
                    If l.Trim() <> "" Then Exit For
                Next
            End If
            ' 3. by its language — not a command to type ("dotnet run", "pip install …"): those are left out
            If name Is Nothing Then
                Dim shellLang = lang Is Nothing OrElse Regex.IsMatch(lang, "^(bash|sh|shell|zsh|console|terminal|cmd|bat|powershell|ps1?|pwsh|text|txt|plaintext)$", RegexOptions.IgnoreCase)
                If shellLang AndAlso body.Trim().Split({vbLf}, StringSplitOptions.RemoveEmptyEntries).Length <= 5 Then Continue For
                unnamed.Add(result.Count)
                counter += 1
                Dim e As String = Nothing
                If lang Is Nothing OrElse Not Ext.TryGetValue(lang, e) Then e = "txt"
                name = If(e = "Dockerfile", "Dockerfile", $"file{counter}.{e}")
            End If
            name = Clean(name)
            ' (the same file twice: the later block is the newer version)
            Dim existing = result.FirstOrDefault(Function(f) String.Equals(f.Path, name, StringComparison.OrdinalIgnoreCase))
            If existing IsNot Nothing Then
                existing.Text = body
            Else
                result.Add(New CodeFile With {.Path = name, .Text = body})
            End If
            used.Add(name)
        Next
        ' (an answer that names its files: a block without a name is an example or a command, not one of them)
        If unnamed.Count < result.Count AndAlso unnamed.Count > 0 Then
            For Each i In unnamed.OrderByDescending(Function(x) x)
                result.RemoveAt(i)
            Next
        End If
        Return result
    End Function

    ''' <summary>A safe relative path inside the ZIP (no drive, no "..", forward slashes).</summary>
    Private Function Clean(p As String) As String
        Dim parts = p.Replace("\"c, "/"c).Split("/"c).Where(Function(x) x <> "" AndAlso x <> "." AndAlso x <> "..").
                      Select(Function(x) New String(x.Where(Function(c) Not IO.Path.GetInvalidFileNameChars().Contains(c)).ToArray()))
        Dim r = String.Join("/", parts.Where(Function(x) x <> ""))
        Return If(r = "", "file.txt", r)
    End Function

    ''' <summary>Writes the files to a ZIP (folders kept, UTF-8).</summary>
    Public Sub SaveZip(files As IEnumerable(Of CodeFile), zipPath As String)
        If File.Exists(zipPath) Then File.Delete(zipPath)
        Using z = ZipFile.Open(zipPath, ZipArchiveMode.Create)
            For Each f In files
                Dim entry = z.CreateEntry(f.Path, CompressionLevel.Optimal)
                Using w As New StreamWriter(entry.Open(), New UTF8Encoding(False))
                    w.Write(f.Text.Replace(vbCrLf, vbLf).Replace(vbLf, Environment.NewLine))
                End Using
            Next
        End Using
    End Sub
End Module
