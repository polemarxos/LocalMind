Imports System
Imports System.IO
Imports System.Linq
Imports System.Text

''' <summary>
''' Data\Logs\failures.log: every request that failed, with what was asked, the step, the error and the end of the
''' engine's own log. Help → Copy diagnostics includes the last entries.
''' </summary>
Public NotInheritable Class FailureLog

    Private Shared ReadOnly _lock As New Object()
    Private Const MaxBytes As Long = 1024 * 1024

    Public Shared ReadOnly Property Folder As String
        Get
            Return Path.Combine(AppPaths.Roaming, "Logs")
        End Get
    End Property

    Public Shared ReadOnly Property FilePath As String
        Get
            Return Path.Combine(Folder, "failures.log")
        End Get
    End Property

    ''' <summary>Adds an entry. Never throws.</summary>
    Public Shared Sub Write(request As String, stepName As String, ex As Exception)
        Try
            Dim sb As New StringBuilder()
            sb.AppendLine("════════ " & DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") & " · LocalMind " & Updater.CurrentVersion.ToString(3))
            sb.AppendLine("Request: " & Shorten(If(request, ""), 600))
            If Not String.IsNullOrEmpty(stepName) Then sb.AppendLine("Step:    " & stepName)
            sb.AppendLine("Error:   " & If(ex?.Message, "(none)").Trim())
            ' (memory at that moment: most failures of big models are about memory)
            ' (while the job ran, when known: the moment after a failure is often calm, as the engine has closed)
            Dim during = TryCast(ex?.Data("memoryDuring"), String)
            If Not String.IsNullOrEmpty(during) Then sb.AppendLine("During:  " & during)
            Dim mem = HardwareInfo.MemoryLine()
            If mem <> "" Then sb.AppendLine("After:   " & mem)
            Dim engineLog = TryCast(ex?.Data("engineLog"), String)
            If Not String.IsNullOrEmpty(engineLog) Then
                Dim lines = engineLog.Split({vbCrLf, vbLf}, StringSplitOptions.None)
                ' the first line is the command line; then the end of the engine's output
                sb.AppendLine("Command: " & Shorten(lines(0), 1500))
                sb.AppendLine("Engine output (end):")
                For Each l In lines.Skip(1).Where(Function(x) x.Trim() <> "").Reverse().Take(40).Reverse()
                    sb.AppendLine("  " & Shorten(l, 400))
                Next
            ElseIf ex IsNot Nothing AndAlso Not String.IsNullOrEmpty(ex.StackTrace) Then
                sb.AppendLine("Where:   " & Shorten(ex.GetType().Name & " " & ex.StackTrace.Split({vbCrLf, vbLf}, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim(), 300))
            End If
            sb.AppendLine()
            SyncLock _lock
                Directory.CreateDirectory(Folder)
                ' (kept small: the oldest half goes when it grows past 1 MB)
                Dim fi As New FileInfo(FilePath)
                If fi.Exists AndAlso fi.Length > MaxBytes Then
                    Dim all = File.ReadAllText(FilePath)
                    File.WriteAllText(FilePath, all.Substring(all.Length \ 2))
                End If
                File.AppendAllText(FilePath, sb.ToString(), Encoding.UTF8)
            End SyncLock
        Catch
        End Try
    End Sub

    ''' <summary>The last few entries (for diagnostics).</summary>
    Public Shared Function LastEntries(count As Integer, Optional newestFirst As Boolean = False) As String
        Try
            If Not File.Exists(FilePath) Then Return ""
            Dim parts = File.ReadAllText(FilePath).Split({"════════ "}, StringSplitOptions.RemoveEmptyEntries)
            Dim last = parts.Skip(Math.Max(0, parts.Length - count))
            If newestFirst Then last = last.Reverse()
            Return String.Concat(last.Select(Function(p) "════════ " & p))
        Catch
            Return ""
        End Try
    End Function

    ''' <summary>
    ''' The failures of the last few days (newest first, at most count), and how many older ones there are. Older ones
    ''' are usually fixed already and only make the report harder to read.
    ''' </summary>
    Public Shared Function RecentEntries(count As Integer, days As Integer) As (Text As String, Older As Integer)
        Try
            If Not File.Exists(FilePath) Then Return ("", 0)
            Dim parts = File.ReadAllText(FilePath).Split({"════════ "}, StringSplitOptions.RemoveEmptyEntries)
            Dim since = DateTime.Now.AddDays(-days)
            Dim recent As New List(Of String)(), older = 0
            For Each p In parts
                Dim d As DateTime
                Dim stamp = If(p.Length >= 19, p.Substring(0, 19), "")
                If DateTime.TryParseExact(stamp, "yyyy-MM-dd HH:mm:ss", Globalization.CultureInfo.InvariantCulture, Globalization.DateTimeStyles.None, d) AndAlso d < since Then
                    older += 1
                Else
                    recent.Add(p)
                End If
            Next
            Dim shown = recent.Skip(Math.Max(0, recent.Count - count)).Reverse()
            Return (String.Concat(shown.Select(Function(p) "════════ " & p)), older + Math.Max(0, recent.Count - count))
        Catch
            Return ("", 0)
        End Try
    End Function

    Private Shared Function Shorten(s As String, max As Integer) As String
        s = If(s, "")
        Return If(s.Length > max, s.Substring(0, max) & "…", s)
    End Function
End Class
