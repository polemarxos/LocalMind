Imports System
Imports System.Collections.Generic
Imports System.Linq
Imports System.Net.Http
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks
Imports Newtonsoft.Json.Linq

''' <summary>
''' Where each engine's release notes are, and what changed between two versions (the commit titles from GitHub), for
''' the Updates window.
''' </summary>
Public Module EngineChanges

    Public Class EngineLine
        Public Property Name As String
        Public Property Version As String
        ''' <summary>The version before this check (Nothing = unchanged).</summary>
        Public Property OldVersion As String
    End Class

    Private ReadOnly _http As New HttpClient() With {.Timeout = TimeSpan.FromSeconds(20)}

    ''' <summary>(repo, tag or commit) of an engine version, or Nothing when unknown.</summary>
    Private Function Locate(name As String, version As String) As (Repo As String, Tag As String, Commit As String)
        Dim v = If(version, "").Replace("✓", "").Trim()
        If name.Contains("llama.cpp") Then
            Dim m = Regex.Match(v, "\bb\d+\b")
            If m.Success Then Return ("ggml-org/llama.cpp", m.Value, m.Value)
        ElseIf name.Contains("stable-diffusion.cpp") Then
            Dim m = Regex.Match(v, "master-(\d+)-([0-9a-f]{7,})")
            If m.Success Then Return ("leejet/stable-diffusion.cpp", $"master-{m.Groups(1).Value}-{m.Groups(2).Value}", m.Groups(2).Value)
        ElseIf name.Contains("whisper.cpp") Then
            Dim m = Regex.Match(v, "v\d+(\.\d+)+")
            If m.Success Then Return ("ggml-org/whisper.cpp", m.Value, m.Value)
        ElseIf name.Contains("pandoc") Then
            Dim m = Regex.Match(v, "\d+(\.\d+)+")
            If m.Success Then Return ("jgm/pandoc", m.Value, m.Value)
        End If
        Return (Nothing, Nothing, Nothing)
    End Function

    ''' <summary>The page for an engine version: its release notes, or what changed since the old version.</summary>
    Public Function PageUrl(e As EngineLine) As String
        Dim n = Locate(e.Name, e.Version)
        If n.Repo Is Nothing Then Return If(e.Name.Contains("FFmpeg"), "https://ffmpeg.org/", Nothing)
        If Not String.IsNullOrEmpty(e.OldVersion) Then
            Dim o = Locate(e.Name, e.OldVersion)
            If o.Repo IsNot Nothing AndAlso o.Commit <> n.Commit Then Return $"https://github.com/{n.Repo}/compare/{o.Commit}...{n.Commit}"
        End If
        Return $"https://github.com/{n.Repo}/releases/tag/{n.Tag}"
    End Function

    ''' <summary>The commit titles between the old and the new version, newest first (at most <paramref name="max"/>).</summary>
    Public Async Function ChangesAsync(e As EngineLine, max As Integer, ct As CancellationToken) As Task(Of List(Of String))
        Dim result As New List(Of String)()
        If String.IsNullOrEmpty(e.OldVersion) Then Return result
        Dim n = Locate(e.Name, e.Version), o = Locate(e.Name, e.OldVersion)
        If n.Repo Is Nothing OrElse o.Repo Is Nothing OrElse o.Commit = n.Commit Then Return result
        Try
            Using req As New HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{n.Repo}/compare/{o.Commit}...{n.Commit}")
                req.Headers.UserAgent.ParseAdd("LocalMind")
                req.Headers.Accept.ParseAdd("application/vnd.github+json")
                Using resp = Await _http.SendAsync(req, ct)
                    If Not resp.IsSuccessStatusCode Then Return result
                    Dim j = JObject.Parse(Await resp.Content.ReadAsStringAsync(ct))
                    Dim commits = TryCast(j("commits"), JArray)
                    If commits Is Nothing Then Return result
                    For Each c In commits.Reverse()
                        Dim msg = If(c("commit")?.Value(Of String)("message"), "").Split({vbLf}, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()
                        If String.IsNullOrWhiteSpace(msg) OrElse msg.StartsWith("Merge ") Then Continue For
                        result.Add(msg.Trim())
                        If result.Count >= max Then Exit For
                    Next
                    Dim total = j.Value(Of Integer?)("total_commits")
                    If total.HasValue AndAlso total.Value > result.Count Then result.Add(String.Format(Localizer.T("…{0} changes in all"), total.Value))
                End Using
            End Using
        Catch
        End Try
        Return result
    End Function
End Module
