Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Net
Imports System.Net.Http
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports Newtonsoft.Json.Linq

''' <summary>
''' Every GitHub API read (releases, compare) goes through here. Without an account GitHub allows 60 reads an hour from
''' one address, and every update check, at every start, used several. So:
'''  • an answer younger than 2 minutes is used again without asking GitHub (one check asks for the same thing twice);
'''  • an older one is asked for with its ETag: "not changed" (304) doesn't count against the 60;
'''  • when the limit is reached anyway, the last answer is used, and only when there is none the step is put off
'''    (<see cref="RateLimitedException"/> says until when).
''' Kept in Data\Cache\github.
''' </summary>
Public Module GitHubApi

    ''' <summary>GitHub's hourly limit is used up and nothing was saved to use instead.</summary>
    Public Class RateLimitedException
        Inherits Exception
        Public ReadOnly Property ResetAt As DateTime
        Public Sub New(resetAt As DateTime)
            MyBase.New(String.Format(Localizer.T("GitHub's hourly limit was reached — checked again after {0}"), resetAt.ToString("HH:mm")))
            Me.ResetAt = resetAt
        End Sub
    End Class

    Private ReadOnly FreshFor As TimeSpan = TimeSpan.FromMinutes(2)
    Private ReadOnly _lock As New Object()

    Private ReadOnly Property CacheDir As String
        Get
            Return Path.Combine(AppPaths.Roaming, "Cache", "github")
        End Get
    End Property

    Private Function CacheFile(url As String) As String
        Dim h = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(url))).ToLowerInvariant()
        Return Path.Combine(CacheDir, h & ".json")
    End Function

    ''' <summary>The text of a GitHub API address (JSON). Throws <see cref="RateLimitedException"/> or HttpRequestException.</summary>
    Public Async Function GetTextAsync(url As String, ct As CancellationToken, Optional fresh As Boolean = False) As Task(Of String)
        Dim file = CacheFile(url)
        Dim cached As JObject = Nothing
        Try
            SyncLock _lock
                If IO.File.Exists(file) Then cached = JObject.Parse(IO.File.ReadAllText(file))
            End SyncLock
        Catch
            cached = Nothing
        End Try
        Dim cachedBody = cached?.Value(Of String)("body")
        Dim cachedAt = If(cached?.Value(Of DateTime?)("at"), DateTime.MinValue)
        If Not fresh AndAlso cachedBody IsNot Nothing AndAlso DateTime.Now - cachedAt < FreshFor Then Return cachedBody

        Using req As New HttpRequestMessage(HttpMethod.Get, url)
            req.Headers.UserAgent.ParseAdd("LocalMind/" & Updater.CurrentVersion.ToString())
            req.Headers.Accept.ParseAdd("application/vnd.github+json")
            Dim etag = cached?.Value(Of String)("etag")
            If cachedBody IsNot Nothing AndAlso Not String.IsNullOrEmpty(etag) Then req.Headers.TryAddWithoutValidation("If-None-Match", etag)
            Using cts = CancellationTokenSource.CreateLinkedTokenSource(ct)
                cts.CancelAfter(TimeSpan.FromSeconds(25))
                Using resp = Await Downloader.Http.SendAsync(req, cts.Token)
                    If resp.StatusCode = HttpStatusCode.NotModified AndAlso cachedBody IsNot Nothing Then
                        Save(file, url, cachedBody, etag)
                        Return cachedBody
                    End If
                    If resp.StatusCode = HttpStatusCode.Forbidden OrElse resp.StatusCode = CType(429, HttpStatusCode) Then
                        Dim remaining = HeaderOf(resp, "X-RateLimit-Remaining")
                        If remaining = "0" OrElse resp.StatusCode = CType(429, HttpStatusCode) OrElse HeaderOf(resp, "Retry-After") IsNot Nothing Then
                            ' (the limit: the last answer still tells the newest version well enough)
                            If cachedBody IsNot Nothing Then Return cachedBody
                            Dim reset = DateTime.Now.AddHours(1)
                            Dim epoch As Long
                            If Long.TryParse(HeaderOf(resp, "X-RateLimit-Reset"), epoch) Then reset = DateTimeOffset.FromUnixTimeSeconds(epoch).LocalDateTime
                            Dim after As Integer
                            If Integer.TryParse(HeaderOf(resp, "Retry-After"), after) Then reset = DateTime.Now.AddSeconds(after)
                            Throw New RateLimitedException(reset)
                        End If
                    End If
                    resp.EnsureSuccessStatusCode()
                    Dim body = Await resp.Content.ReadAsStringAsync(cts.Token)
                    Save(file, url, body, resp.Headers.ETag?.ToString())
                    Return body
                End Using
            End Using
        End Using
    End Function

    Public Async Function GetJsonAsync(url As String, ct As CancellationToken) As Task(Of JToken)
        Return JToken.Parse(Await GetTextAsync(url, ct))
    End Function

    ''' <summary>True for the limit, also when it is wrapped in another exception.</summary>
    Public Function IsRateLimit(ex As Exception) As Boolean
        Dim e = ex
        Do While e IsNot Nothing
            If TypeOf e Is RateLimitedException Then Return True
            e = e.InnerException
        Loop
        Return False
    End Function

    ''' <summary>
    ''' A plain sentence for a connection that failed: a firewall blocking LocalMind ("An attempt was made to access a
    ''' socket in a way forbidden by its access permissions"), no internet, a timeout. Nothing = another error.
    ''' </summary>
    Public Function ConnectionProblem(ex As Exception) As String
        Dim e = ex
        Do While e IsNot Nothing
            Dim se = TryCast(e, Net.Sockets.SocketException)
            If se IsNot Nothing Then
                Select Case se.SocketErrorCode
                    Case Net.Sockets.SocketError.AccessDenied
                        Return Localizer.T("Blocked by a firewall — allow LocalMind.exe to connect to the internet")
                    Case Net.Sockets.SocketError.HostNotFound, Net.Sockets.SocketError.NetworkUnreachable, Net.Sockets.SocketError.HostUnreachable, Net.Sockets.SocketError.TryAgain
                        Return Localizer.T("No internet connection")
                    Case Net.Sockets.SocketError.TimedOut, Net.Sockets.SocketError.ConnectionRefused, Net.Sockets.SocketError.ConnectionReset
                        Return Localizer.T("The server didn't answer — try again later")
                End Select
            End If
            If TypeOf e Is TaskCanceledException OrElse TypeOf e Is TimeoutException Then Return Localizer.T("The server didn't answer — try again later")
            e = e.InnerException
        Loop
        Return Nothing
    End Function

    Private Function HeaderOf(resp As HttpResponseMessage, name As String) As String
        Dim values As IEnumerable(Of String) = Nothing
        If resp.Headers.TryGetValues(name, values) Then Return values.FirstOrDefault()
        Return Nothing
    End Function

    Private Sub Save(file As String, url As String, body As String, etag As String)
        Try
            SyncLock _lock
                Directory.CreateDirectory(CacheDir)
                IO.File.WriteAllText(file, New JObject From {{"url", url}, {"at", DateTime.Now}, {"etag", etag}, {"body", body}}.ToString(Newtonsoft.Json.Formatting.None))
            End SyncLock
        Catch
        End Try
    End Sub
End Module
