Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text

''' <summary>
''' Help → Copy diagnostics: what is needed to understand a problem on this PC, as plain text to paste in a message.
''' The PC, the graphics driver, the settings that change how the engines run, which engine builds are installed and
''' which of their programs exist, and the last failures. No API keys, chats or personal settings.
''' </summary>
Public NotInheritable Class DiagnosticsReport

    Private Shared ReadOnly KeyPrograms As String() = {"llama-server", "llama-tts", "sd-cli", "whisper-cli", "ffmpeg"}

    Public Shared Function Build() As String
        Dim sb As New StringBuilder()
        Dim s = AppCore.Settings
        sb.AppendLine("LocalMind diagnostics · " & DateTime.Now.ToString("yyyy-MM-dd HH:mm"))
        Section(sb, "App")
        Line(sb, "Version", Updater.CurrentVersion.ToString(3))
        Line(sb, "Windows", Environment.OSVersion.VersionString & If(Environment.Is64BitOperatingSystem, " (64-bit)", ""))
        Line(sb, "Portable", If(AppPaths.IsPortable, "yes", "no") & " · " & AppPaths.AppDir)
        Line(sb, "Language", s.Language)

        ' ⚠ what went wrong lately comes first: what was asked, the step, the error, memory then, the engine's last lines
        Section(sb, "Last failures (newest first)")
        ' (the last 2 days: older failures are usually fixed already)
        Dim fails = FailureLog.RecentEntries(4, 2)
        sb.AppendLine(If(String.IsNullOrWhiteSpace(fails.Text), "  (none in the last 2 days)", fails.Text.TrimEnd()))
        If fails.Older > 0 Then sb.AppendLine($"  ({fails.Older} older not shown — Data\Logs)")

        ' 🎬 the last picture/video job, even when it "worked" (a black or wrong result is no failure): when, the
        ' command, the engine's lines about LoRAs, its warnings and errors, and how it ended
        Section(sb, "Last picture/video job")
        Try
            Dim jf = Path.Combine(AppPaths.Roaming, "engine-last-job.log")
            If Not File.Exists(jf) Then
                sb.AppendLine("  (none yet)")
            Else
                Dim all = File.ReadAllLines(jf).Select(Function(l) l.TrimEnd()).ToList()
                Dim body = all.Skip(3).Where(Function(l) l.Trim() <> "" AndAlso Not l.Contains("|#") AndAlso Not l.Contains("|=")).ToList()
                sb.AppendLine("  " & all(0))
                If all.Count > 1 Then sb.AppendLine("  Command: " & If(all(1).Length > 1500, all(1).Substring(0, 1500) & "…", all(1)))
                Dim pick = Function(title As String, rows As IEnumerable(Of String), max As Integer)
                               Dim l = rows.Distinct().ToList()
                               If l.Count = 0 Then Return 0
                               sb.AppendLine("  " & title & ":")
                               For Each x In l.Skip(Math.Max(0, l.Count - max))
                                   sb.AppendLine("    " & x.Trim())
                               Next
                               Return l.Count
                           End Function
                pick("LoRA lines", body.Where(Function(l) l.IndexOf("lora", StringComparison.OrdinalIgnoreCase) >= 0), 25)
                pick("Warnings and errors", body.Where(Function(l) l.Contains("[W]") OrElse l.Contains("[E]") OrElse l.IndexOf("nan", StringComparison.OrdinalIgnoreCase) >= 0 AndAlso System.Text.RegularExpressions.Regex.IsMatch(l, "\bnan\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)), 20)
                pick("End", body.Skip(Math.Max(0, body.Count - 20)), 20)
            End If
        Catch ex As Exception
            sb.AppendLine("  (could not read: " & ex.Message & ")")
        End Try

        ' 🎵 the last song / speech job: model, how long it took, the engine's settings and its last lines
        Section(sb, "Last song/voice job")
        Try
            Dim af = Path.Combine(AppPaths.Roaming, "audio-last-job.log")
            If Not File.Exists(af) Then
                sb.AppendLine("  (none yet)")
            Else
                Dim all = File.ReadAllLines(af).Select(Function(l) l.TrimEnd()).Where(Function(l) l.Trim() <> "").ToList()
                For Each l In all.Take(4)
                    sb.AppendLine("  " & If(l.Length > 1500, l.Substring(0, 1500) & "…", l))
                Next
                Dim body = all.Skip(4).ToList()
                Dim keep = body.Where(Function(l) l.Contains("[W]") OrElse l.Contains("[E]") OrElse l.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                                                   l.IndexOf("offload", StringComparison.OrdinalIgnoreCase) >= 0 OrElse l.IndexOf("CUDA", StringComparison.Ordinal) >= 0 OrElse
                                                   l.IndexOf("t/s", StringComparison.Ordinal) >= 0 OrElse l.IndexOf("tokens per second", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                                                   l.IndexOf("n_ctx", StringComparison.Ordinal) >= 0 OrElse l.IndexOf("flash", StringComparison.OrdinalIgnoreCase) >= 0).Distinct().ToList()
                If keep.Count > 0 Then
                    sb.AppendLine("  Engine lines:")
                    For Each l In keep.Skip(Math.Max(0, keep.Count - 30))
                        sb.AppendLine("    " & l.Trim())
                    Next
                End If
                sb.AppendLine("  End:")
                For Each l In body.Skip(Math.Max(0, body.Count - 15))
                    sb.AppendLine("    " & l.Trim())
                Next
            End If
        Catch ex As Exception
            sb.AppendLine("  (could not read: " & ex.Message & ")")
        End Try

        Section(sb, "PC")
        Try
            Dim hw = HardwareInfo.Current()
            Line(sb, "Summary", hw.Summary)
            For Each g In hw.Gpus
                Line(sb, "GPU", $"{g.Name} · {g.Vendor} · {g.VramBytes / (1024.0 ^ 3):0.0} GB" & If(g.ComputeCap > 0, $" · compute {g.ComputeCap:0.0}", ""))
            Next
            Line(sb, "CUDA (driver)", If(hw.CudaDriverVersion > 0, hw.CudaDriverVersion.ToString("0.0", Globalization.CultureInfo.InvariantCulture), "—") &
                                      If(hw.DriverVersion > 0, " · driver " & hw.DriverVersion.ToString("0.##", Globalization.CultureInfo.InvariantCulture), ""))
            Line(sb, "Free RAM", $"{HardwareInfo.FreeRamBytes() / (1024.0 ^ 3):0.0} GB")
            ' (RAM + page file: when it runs out, programs are refused memory even while RAM looks free)
            Dim c = HardwareInfo.CommitBytes()
            If c.Total > 0 Then
                Line(sb, "RAM + page file", $"{c.Free / (1024.0 ^ 3):0.0} GB free of {c.Total / (1024.0 ^ 3):0.0} GB" &
                                            If(hw.RamBytes > 0 AndAlso c.Total < hw.RamBytes * 1.5, "  ⚠ small page file for big models", ""))
            End If
            Line(sb, "Low-RAM mode", $"{If(s.LowRamMode, "auto")} → pictures & video {If(s.LowRamActive(hw.VramGB), "on", "off")} · chat {If(s.LowRamActive(hw.VramGB, forChat:=True, ramGB:=hw.RamBytes / 1073741824.0), "on", "off")}")
        Catch ex As Exception
            Line(sb, "PC", "(could not read: " & ex.Message & ")")
        End Try

        ' who holds memory right now (commit = counted against RAM + page file; RAM = in RAM right now)
        Section(sb, "Memory by program (now)")
        Try
            Dim progs = HardwareInfo.ProcessMemory()
            If progs.Count = 0 Then sb.AppendLine("  (none of LocalMind's programs is running)")
            For Each pm In progs
                Line(sb, pm.Label, $"commit {pm.Commit / (1024.0 ^ 3):0.0} GB · RAM {pm.Ram / (1024.0 ^ 3):0.0} GB")
            Next
            Dim gpuUsed = HardwareInfo.UsedVramBytes()
            If gpuUsed > 0 Then Line(sb, "graphics memory", $"{gpuUsed / (1024.0 ^ 3):0.0} GB used")
        Catch
        End Try

        Section(sb, "Settings")
        Line(sb, "Backend", s.Backend.ToString())
        Line(sb, "Engine", $"{s.EngineVariant} → {AppCore.Engine.EffectiveVariant}")
        Line(sb, "Engine updates", "checked after the start and every 6 h; installed with Update now" & If(AppCore.Settings.LastEngineCheck > DateTime.MinValue, $" · last check {AppCore.Settings.LastEngineCheck:yyyy-MM-dd HH:mm}", ""))
        Line(sb, "Pictures / music", $"{If(s.EnableImages, "on", "off")} / {If(s.EnableAudio, "on", "off")}")
        Line(sb, "Content", If(s.UncensoredContent, "Uncensored", "Standard"))
        Line(sb, "Engine state", AppCore.Engine.State.ToString() & " · " & AppCore.Engine.StateMessage)
        Line(sb, "Loaded model", If(AppCore.Engine.CurrentModel?.DisplayName, "—"))
        If s.BadEngineVersions IsNot Nothing AndAlso s.BadEngineVersions.Count > 0 Then
            Line(sb, "Skipped versions", String.Join(", ", s.BadEngineVersions))
        End If

        Section(sb, "Engines")
        Try
            Dim root = AppPaths.EngineFolder
            If Not Directory.Exists(root) Then
                sb.AppendLine("  (none installed yet)")
            Else
                For Each vf In Directory.EnumerateFiles(root, "version.txt", SearchOption.AllDirectories).OrderBy(Function(x) x)
                    Dim d = Path.GetDirectoryName(vf)
                    Dim rel = Path.GetRelativePath(root, d)
                    Dim exes = Directory.EnumerateFiles(d, "*.exe", SearchOption.AllDirectories).
                                         Select(Function(f) Path.GetFileNameWithoutExtension(f).ToLowerInvariant()).ToHashSet()
                    Dim keys = KeyPrograms.Where(Function(k) exes.Contains(k)).ToList()
                    Dim info = $"{EngineHistory.Version(d)} · {exes.Count} programs" &
                               If(keys.Count > 0, " (" & String.Join(", ", keys) & ")", "") &
                               If(EngineHistory.Works(d), " · works", "")
                    ' (an engine folder without its main program is what the startup check repairs)
                    If rel.Equals(AppCore.Engine.EffectiveVariant, StringComparison.OrdinalIgnoreCase) AndAlso Not exes.Contains("llama-tts") Then info &= " · ⚠ llama-tts missing"
                    Line(sb, rel, info)
                Next
            End If
        Catch ex As Exception
            sb.AppendLine("  (could not read: " & ex.Message & ")")
        End Try

        ' program errors (Data\errors.log): the last few, newest first, each in three lines (when, what, where)
        Section(sb, "Program errors (Data\errors.log, last 7 days, newest first)")
        Try
            Dim ef = Path.Combine(AppPaths.Roaming, "errors.log")
            Dim entries As New List(Of List(Of String))()
            If File.Exists(ef) Then
                For Each l In File.ReadAllLines(ef)
                    If l.Trim() = "" Then Continue For
                    If l.StartsWith("[") Then entries.Add(New List(Of String)()) Else If entries.Count = 0 Then Continue For
                    entries(entries.Count - 1).Add(l.Trim())
                Next
            End If
            ' (the last 7 days: "[2026-12-11 15:38:50] …")
            Dim since = DateTime.Now.AddDays(-7)
            Dim recentErr = entries.Where(Function(e)
                                              Dim d As DateTime
                                              Dim m = Text.RegularExpressions.Regex.Match(e(0), "^\[(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)\]")
                                              Return Not m.Success OrElse Not DateTime.TryParseExact(m.Groups(1).Value, "yyyy-MM-dd HH:mm:ss", Globalization.CultureInfo.InvariantCulture, Globalization.DateTimeStyles.None, d) OrElse d >= since
                                          End Function).ToList()
            If recentErr.Count = 0 Then sb.AppendLine("  (none in the last 7 days)")
            If entries.Count > recentErr.Count Then sb.AppendLine($"  ({entries.Count - recentErr.Count} older not shown)")
            entries = recentErr
            For Each e In entries.Skip(Math.Max(0, entries.Count - 3)).Reverse()
                sb.AppendLine("  " & e(0))
                If e.Count > 1 Then sb.AppendLine("    " & Shorten(e(1), 250))
                Dim where = e.Skip(2).FirstOrDefault(Function(x) x.Contains("LocalMind."))
                If where IsNot Nothing Then sb.AppendLine("    " & Shorten(where, 200))
            Next
        Catch
        End Try

        ' crashes that closed LocalMind (Windows keeps them in its Application log)
        Section(sb, "Crashes (Windows event log)")
        sb.AppendLine(CrashEvents())
        Return sb.ToString()
    End Function

    ''' <summary>The last LocalMind crashes Windows recorded (.NET Runtime / Application Error), short.</summary>
    Private Shared Function CrashEvents() As String
        If Not OperatingSystem.IsWindows() Then Return "  (Windows only)"
        Try
            Dim q = "*[System[(Provider[@Name='.NET Runtime'] or Provider[@Name='Application Error']) and TimeCreated[timediff(@SystemTime) <= 1209600000]]]"
            Dim psi As New Diagnostics.ProcessStartInfo("wevtutil", $"qe Application /q:""{q}"" /c:40 /rd:true /f:text /uni:true") With {
                .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True, .StandardOutputEncoding = Encoding.Unicode}
            Dim text As String
            Using p = Diagnostics.Process.Start(psi)
                text = p.StandardOutput.ReadToEnd()
                p.WaitForExit(10000)
            End Using
            ' one event per "Event[" block; only LocalMind's, the date and the first lines of what went wrong
            Dim found As New List(Of String)()
            For Each ev In text.Split({"Event["}, StringSplitOptions.RemoveEmptyEntries)
                If ev.IndexOf("LocalMind", StringComparison.OrdinalIgnoreCase) < 0 Then Continue For
                ' (Windows translates the labels: the date is found by its form, 2026-11-28T16:26:47)
                Dim dateLine = ev.Split({vbCr, vbLf}, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(Function(l) System.Text.RegularExpressions.Regex.IsMatch(l, "\d{4}-\d{2}-\d{2}T\d{2}:\d{2}"))
                ' (the description follows the last "label:" line of the header; its own lines carry the details)
                Dim i = ev.IndexOf("Description:", StringComparison.Ordinal)
                Dim desc = If(i >= 0, ev.Substring(i + 12), ev.Substring(Math.Max(0, ev.IndexOf(If(dateLine, ""), StringComparison.Ordinal))))
                Dim lines = desc.Split({vbCr, vbLf}, StringSplitOptions.RemoveEmptyEntries).Select(Function(l) l.Trim()).Where(Function(l) l <> "").Take(14)
                found.Add("  " & If(dateLine?.Trim(), "") & vbLf & String.Join(vbLf, lines.Select(Function(l) "    " & If(l.Length > 200, l.Substring(0, 200) & "…", l))))
                If found.Count >= 3 Then Exit For
            Next
            Return If(found.Count = 0, "  (none in the last 2 weeks)", String.Join(vbLf, found))
        Catch ex As Exception
            Return "  (could not read: " & ex.Message & ")"
        End Try
    End Function

    Private Shared Function Shorten(s As String, max As Integer) As String
        Return If(s.Length > max, s.Substring(0, max) & "…", s)
    End Function

    Private Shared Sub Section(sb As StringBuilder, title As String)
        sb.AppendLine()
        sb.AppendLine("── " & title)
    End Sub

    Private Shared Sub Line(sb As StringBuilder, name As String, value As String)
        sb.AppendLine("  " & name.PadRight(16) & " " & If(value, ""))
    End Sub
End Class
