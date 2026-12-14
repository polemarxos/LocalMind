Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Globalization
Imports System.Linq
Imports System.Text.RegularExpressions
Imports Microsoft.Win32

Public Enum GpuVendor
    None
    Nvidia
    Amd
    Intel
    Other
End Enum

Public Class GpuDevice
    Public Property Name As String
    Public Property Vendor As GpuVendor
    Public Property VramBytes As Long
    Public Property ComputeCap As Double      ' NVIDIA only (e.g. 8.6)
End Class

''' <summary>
''' Detects GPUs, VRAM and system RAM without WMI. NVIDIA cards are queried through
''' nvidia-smi (exact numbers, CUDA version); everything else through the display-adapter
''' registry key, whose 64-bit qwMemorySize value is accurate even above 4 GB
''' (WMI's AdapterRAM is capped at 4 GB).
''' </summary>
Public Class HardwareInfo

    Public Property Gpus As New List(Of GpuDevice)()
    Public Property RamBytes As Long
    Public Property CudaDriverVersion As Double     ' highest CUDA version the driver supports
    Public Property DriverVersion As Double          ' NVIDIA driver (e.g. 581.57; 0 = unknown)
    Public Property CpuThreads As Integer = Environment.ProcessorCount

    Private Shared _cached As HardwareInfo
    Private Shared ReadOnly _lock As New Object()

    Public Shared Function Current() As HardwareInfo
        SyncLock _lock
            If _cached Is Nothing Then _cached = Detect()
            Return _cached
        End SyncLock
    End Function

    Public Shared Sub Invalidate()
        SyncLock _lock
            _cached = Nothing
        End SyncLock
    End Sub

    ''' <summary>Usable VRAM: NVIDIA total if present, otherwise the largest discrete adapter.</summary>
    Public ReadOnly Property VramBytes As Long
        Get
            Dim nv = Gpus.Where(Function(g) g.Vendor = GpuVendor.Nvidia).ToList()
            If nv.Count > 0 Then Return nv.Sum(Function(g) g.VramBytes)
            If Gpus.Count = 0 Then Return 0
            Dim best = Gpus.Max(Function(g) g.VramBytes)
            ' Integrated GPUs report a tiny dedicated carve-out; treat them as "no GPU".
            Return If(best >= 2L * 1024 * 1024 * 1024, best, 0)
        End Get
    End Property

    Public ReadOnly Property VramGB As Double
        Get
            Return VramBytes / 1024.0 / 1024.0 / 1024.0
        End Get
    End Property

    Public ReadOnly Property RamGB As Double
        Get
            Return RamBytes / 1024.0 / 1024.0 / 1024.0
        End Get
    End Property

    Public ReadOnly Property PrimaryVendor As GpuVendor
        Get
            If Gpus.Any(Function(g) g.Vendor = GpuVendor.Nvidia) Then Return GpuVendor.Nvidia
            If VramBytes = 0 Then Return GpuVendor.None
            Dim best = Gpus.OrderByDescending(Function(g) g.VramBytes).First()
            Return best.Vendor
        End Get
    End Property

    Public ReadOnly Property Summary As String
        Get
            Dim gpuText As String
            If Gpus.Count = 0 OrElse VramBytes = 0 Then
                gpuText = "No dedicated GPU detected (CPU mode)"
            Else
                Dim main = Gpus.Where(Function(g) g.VramBytes > 0).OrderByDescending(Function(g) g.VramBytes).ToList()
                gpuText = String.Join(" + ", main.Select(Function(g) g.Name)) &
                          $" · {VramGB:0.0} GB VRAM"
            End If
            Return $"{gpuText} · {RamGB:0} GB RAM · {CpuThreads} CPU threads"
        End Get
    End Property

    '────────────────────────────────────────────────────────────
    Private Shared Function Detect() As HardwareInfo
        Dim hw As New HardwareInfo()
        ' (screenshot checks: a pretend PC, e.g. LOCALMIND_FAKE_GPU=amd:16:32 = AMD card, 16 GB VRAM, 32 GB RAM)
        Dim fake = Environment.GetEnvironmentVariable("LOCALMIND_FAKE_GPU")
        If Not String.IsNullOrEmpty(fake) Then
            Dim f = fake.Split(":"c)
            Dim vram = If(f.Length > 1, CDbl(f(1)), 8), ram = If(f.Length > 2, CDbl(f(2)), 32)
            Dim isNv = f(0).Equals("nvidia", StringComparison.OrdinalIgnoreCase)
            hw.RamBytes = CLng(ram * 1024 * 1024 * 1024)
            hw.Gpus.Add(New GpuDevice With {.Name = If(isNv, $"NVIDIA GeForce RTX ({vram:0} GB)", $"AMD Radeon RX ({vram:0} GB)"),
                                            .Vendor = If(isNv, GpuVendor.Nvidia, GpuVendor.Amd), .VramBytes = CLng(vram * 1024 * 1024 * 1024), .ComputeCap = If(isNv, 12, 0)})
            Return hw
        End If
        Try
            hw.RamBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes
        Catch
        End Try

        Try
            DetectNvidia(hw)
        Catch
        End Try

        Try
            DetectFromRegistry(hw)
        Catch
        End Try

        Return hw
    End Function

    Private Shared Sub DetectNvidia(hw As HardwareInfo)
        Dim csv = RunTool("nvidia-smi", "--query-gpu=name,memory.total,compute_cap,driver_version --format=csv,noheader,nounits")
        ' (an older nvidia-smi without one of the fields answers with an error: ask without the driver version)
        If String.IsNullOrWhiteSpace(csv) OrElse csv.Contains("Field") Then csv = RunTool("nvidia-smi", "--query-gpu=name,memory.total,compute_cap --format=csv,noheader,nounits")
        If String.IsNullOrWhiteSpace(csv) Then Return

        Dim driver As Double = 0
        For Each line In csv.Split({vbCr, vbLf}, StringSplitOptions.RemoveEmptyEntries)
            Dim parts = line.Split(","c).Select(Function(p) p.Trim()).ToArray()
            If parts.Length < 2 Then Continue For
            Dim mib As Double
            Double.TryParse(parts(1), NumberStyles.Float, CultureInfo.InvariantCulture, mib)
            Dim cc As Double
            If parts.Length >= 3 Then Double.TryParse(parts(2), NumberStyles.Float, CultureInfo.InvariantCulture, cc)
            If parts.Length >= 4 Then
                Dim dv As Double
                If Double.TryParse(parts(3).Split("."c).Take(2).Aggregate(Function(a, b) a & "." & b), NumberStyles.Float, CultureInfo.InvariantCulture, dv) Then driver = Math.Max(driver, dv)
            End If
            hw.Gpus.Add(New GpuDevice With {
                .Name = parts(0), .Vendor = GpuVendor.Nvidia,
                .VramBytes = CLng(mib * 1024 * 1024), .ComputeCap = cc})
        Next
        hw.DriverVersion = driver

        ' The CUDA version the driver supports: from the driver version (quick), else from nvidia-smi's own header,
        ' which some PCs take several seconds to print.
        hw.CudaDriverVersion = CudaForDriver(driver)
        If hw.CudaDriverVersion = 0 Then
            Dim header = RunTool("nvidia-smi", "", 15000)
            Dim m = Regex.Match(If(header, ""), "CUDA Version:\s*(\d+\.\d+)")
            If m.Success Then
                Dim v As Double
                If Double.TryParse(m.Groups(1).Value, NumberStyles.Float, CultureInfo.InvariantCulture, v) Then hw.CudaDriverVersion = v
            End If
        End If
    End Sub

    ''' <summary>The newest CUDA a Windows driver supports (NVIDIA's minimum driver for each CUDA version); 0 = unknown.</summary>
    Public Shared Function CudaForDriver(driver As Double) As Double
        If driver <= 0 Then Return 0
        For Each pair In {(580.0, 13.0), (576.02, 12.9), (570.0, 12.8), (560.76, 12.6), (555.85, 12.5), (551.61, 12.4),
                          (545.84, 12.3), (536.25, 12.2), (531.14, 12.1), (527.41, 12.0), (452.39, 11.0)}
            If driver >= pair.Item1 Then Return pair.Item2
        Next
        Return 0
    End Function

    Private Shared Sub DetectFromRegistry(hw As HardwareInfo)
        Const ClassKey = "SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"
        Using root = Registry.LocalMachine.OpenSubKey(ClassKey)
            If root Is Nothing Then Return
            For Each subName In root.GetSubKeyNames()
                If Not Regex.IsMatch(subName, "^\d{4}$") Then Continue For
                Using k = root.OpenSubKey(subName)
                    If k Is Nothing Then Continue For
                    Dim desc = TryCast(k.GetValue("DriverDesc"), String)
                    If String.IsNullOrWhiteSpace(desc) Then Continue For
                    If desc.IndexOf("Basic Display", StringComparison.OrdinalIgnoreCase) >= 0 Then Continue For
                    If desc.IndexOf("Remote", StringComparison.OrdinalIgnoreCase) >= 0 Then Continue For

                    Dim vendor = VendorFromName(desc)
                    ' NVIDIA cards are already covered (more precisely) by nvidia-smi.
                    If vendor = GpuVendor.Nvidia AndAlso hw.Gpus.Any(Function(g) g.Vendor = GpuVendor.Nvidia) Then Continue For

                    Dim bytes = ReadMemorySize(k)
                    If hw.Gpus.Any(Function(g) g.Name = desc AndAlso g.VramBytes = bytes) Then Continue For
                    hw.Gpus.Add(New GpuDevice With {.Name = desc, .Vendor = vendor, .VramBytes = bytes})
                End Using
            Next
        End Using
    End Sub

    Private Shared Function ReadMemorySize(k As RegistryKey) As Long
        Dim v = k.GetValue("HardwareInformation.qwMemorySize")
        Dim r = ToLong(v)
        If r > 0 Then Return r
        Return ToLong(k.GetValue("HardwareInformation.MemorySize"))
    End Function

    Private Shared Function ToLong(v As Object) As Long
        If v Is Nothing Then Return 0
        If TypeOf v Is Long Then Return CLng(v)
        If TypeOf v Is Integer Then Return CLng(CUInt(CInt(v) And &HFFFFFFFFL))
        Dim b = TryCast(v, Byte())
        If b IsNot Nothing Then
            If b.Length >= 8 Then Return BitConverter.ToInt64(b, 0)
            If b.Length >= 4 Then Return BitConverter.ToUInt32(b, 0)
        End If
        Return 0
    End Function

    Private Shared Function VendorFromName(n As String) As GpuVendor
        Dim s = n.ToLowerInvariant()
        If s.Contains("nvidia") OrElse s.Contains("geforce") OrElse s.Contains("quadro") OrElse s.Contains("rtx") Then Return GpuVendor.Nvidia
        If s.Contains("amd") OrElse s.Contains("radeon") Then Return GpuVendor.Amd
        If s.Contains("intel") OrElse s.Contains(" arc") Then Return GpuVendor.Intel
        Return GpuVendor.Other
    End Function

    ''' <summary>Graphics memory in use right now on the first NVIDIA card (bytes), or -1 when it can't be read.</summary>
    Public Shared Function UsedVramBytes() As Long
        Dim csv = RunTool("nvidia-smi", "--query-gpu=memory.used --format=csv,noheader,nounits", 3000)
        If String.IsNullOrWhiteSpace(csv) Then Return -1
        Dim mib As Double
        If Not Double.TryParse(csv.Split({vbCr, vbLf}, StringSplitOptions.RemoveEmptyEntries)(0).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, mib) Then Return -1
        Return CLng(mib * 1024 * 1024)
    End Function

    ''' <summary>
    ''' Waits (up to <paramref name="maxSeconds"/>) until graphics memory stops dropping after a model was closed:
    ''' Windows frees it a moment after the program ends, and a model started too early sees too little free memory.
    ''' </summary>
    Public Shared Async Function WaitForVramReleaseAsync(ct As Threading.CancellationToken, Optional maxSeconds As Integer = 15) As Threading.Tasks.Task
        Dim sw = Stopwatch.StartNew()
        Dim last = Await Threading.Tasks.Task.Run(Function() UsedVramBytes())
        If last < 0 Then
            Await Threading.Tasks.Task.Delay(1500, ct)     ' (no reading on this card: a short pause instead)
            Return
        End If
        Const Settled = 96L * 1024 * 1024
        While sw.Elapsed.TotalSeconds < maxSeconds
            Await Threading.Tasks.Task.Delay(700, ct)
            Dim now = Await Threading.Tasks.Task.Run(Function() UsedVramBytes())
            If now < 0 OrElse last - now < Settled Then Exit While    ' stopped going down
            last = now
        End While
    End Function

    <Runtime.InteropServices.StructLayout(Runtime.InteropServices.LayoutKind.Sequential)>
    Private Structure MEMORYSTATUSEX
        Public dwLength As UInteger
        Public dwMemoryLoad As UInteger
        Public ullTotalPhys As ULong
        Public ullAvailPhys As ULong
        Public ullTotalPageFile As ULong
        Public ullAvailPageFile As ULong
        Public ullTotalVirtual As ULong
        Public ullAvailVirtual As ULong
        Public ullAvailExtendedVirtual As ULong
    End Structure

    <Runtime.InteropServices.DllImport("kernel32.dll", SetLastError:=True)>
    Private Shared Function GlobalMemoryStatusEx(ByRef buffer As MEMORYSTATUSEX) As Boolean
    End Function

    ''' <summary>Free system RAM right now (bytes), or -1 when it can't be read.</summary>
    Public Shared Function FreeRamBytes() As Long
        If Not OperatingSystem.IsWindows() Then Return -1
        Try
            Dim m As New MEMORYSTATUSEX With {.dwLength = CUInt(Runtime.InteropServices.Marshal.SizeOf(GetType(MEMORYSTATUSEX)))}
            If GlobalMemoryStatusEx(m) Then Return CLng(m.ullAvailPhys)
        Catch
        End Try
        Return -1
    End Function

    ''' <summary>
    ''' Windows' memory for programs ("commit": RAM plus the page file), free and total. Programs are refused memory when
    ''' it runs out, even while RAM looks free, which happens with large models and a small page file. (-1 when unknown)
    ''' </summary>
    Public Shared Function CommitBytes() As (Free As Long, Total As Long)
        If Not OperatingSystem.IsWindows() Then Return (-1, -1)
        Try
            Dim m As New MEMORYSTATUSEX With {.dwLength = CUInt(Runtime.InteropServices.Marshal.SizeOf(GetType(MEMORYSTATUSEX)))}
            If GlobalMemoryStatusEx(m) Then Return (CLng(m.ullAvailPageFile), CLng(m.ullTotalPageFile))
        Catch
        End Try
        Return (-1, -1)
    End Function

    ' (process parents, from a Toolhelp snapshot: which WebView2 processes are LocalMind's own)
    <Runtime.InteropServices.StructLayout(Runtime.InteropServices.LayoutKind.Sequential, CharSet:=Runtime.InteropServices.CharSet.Unicode)>
    Private Structure PROCESSENTRY32W
        Public dwSize As UInteger
        Public cntUsage As UInteger
        Public th32ProcessID As UInteger
        Public th32DefaultHeapID As IntPtr
        Public th32ModuleID As UInteger
        Public cntThreads As UInteger
        Public th32ParentProcessID As UInteger
        Public pcPriClassBase As Integer
        Public dwFlags As UInteger
        <Runtime.InteropServices.MarshalAs(Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst:=260)>
        Public szExeFile As String
    End Structure

    <Runtime.InteropServices.DllImport("kernel32.dll", SetLastError:=True)>
    Private Shared Function CreateToolhelp32Snapshot(flags As UInteger, pid As UInteger) As IntPtr
    End Function
    <Runtime.InteropServices.DllImport("kernel32.dll", CharSet:=Runtime.InteropServices.CharSet.Unicode)>
    Private Shared Function Process32FirstW(snap As IntPtr, ByRef e As PROCESSENTRY32W) As Boolean
    End Function
    <Runtime.InteropServices.DllImport("kernel32.dll", CharSet:=Runtime.InteropServices.CharSet.Unicode)>
    Private Shared Function Process32NextW(snap As IntPtr, ByRef e As PROCESSENTRY32W) As Boolean
    End Function
    <Runtime.InteropServices.DllImport("kernel32.dll")>
    Private Shared Function CloseHandle(h As IntPtr) As Boolean
    End Function

    ''' <summary>The processes started by LocalMind, directly or through another one (its WebView2, its engines).</summary>
    Public Shared Function OwnDescendants() As HashSet(Of Integer)
        Dim result As New HashSet(Of Integer)()
        If Not OperatingSystem.IsWindows() Then Return result
        Dim parentOf As New Dictionary(Of Integer, Integer)()
        Dim snap = CreateToolhelp32Snapshot(2UI, 0UI)  ' TH32CS_SNAPPROCESS
        If snap = IntPtr.Zero OrElse snap = New IntPtr(-1) Then Return result
        Try
            Dim e As New PROCESSENTRY32W With {.dwSize = CUInt(Runtime.InteropServices.Marshal.SizeOf(GetType(PROCESSENTRY32W)))}
            If Process32FirstW(snap, e) Then
                Do
                    parentOf(CInt(e.th32ProcessID)) = CInt(e.th32ParentProcessID)
                Loop While Process32NextW(snap, e)
            End If
        Finally
            CloseHandle(snap)
        End Try
        Dim me_ = Environment.ProcessId
        For Each pid In parentOf.Keys
            Dim cur = pid, hops = 0
            While parentOf.ContainsKey(cur) AndAlso hops < 12
                Dim par = parentOf(cur)
                If par = me_ Then
                    result.Add(pid)
                    Exit While
                End If
                If par = cur OrElse par = 0 Then Exit While
                cur = par
                hops += 1
            End While
        Next
        Return result
    End Function

    ' (LocalMind's programs, by process name, as people know them)
    Private Shared ReadOnly OwnPrograms As (Exe As String, Label As String)() = {
        ("llama-server", "chat engine"), ("sd-cli", "picture/video engine"), ("llama-tts", "voice/music engine"),
        ("whisper-cli", "speech recognition"), ("ffmpeg", "ffmpeg"), ("LocalMind", "LocalMind"), ("msedgewebview2", "chat view (WebView2)")}

    ''' <summary>
    ''' Memory per program right now: "commit" (memory it holds, counted against RAM + page file) and RAM in use.
    ''' Only programs that are running are listed.
    ''' </summary>
    Public Shared Function ProcessMemory() As List(Of (Label As String, Commit As Long, Ram As Long))
        Dim list As New List(Of (Label As String, Commit As Long, Ram As Long))()
        ' (WebView2 runs for many apps — Widgets, Teams, Outlook…: only the processes LocalMind started count)
        Dim own As HashSet(Of Integer) = Nothing
        Try
            own = OwnDescendants()
        Catch
        End Try
        For Each p In OwnPrograms
            Try
                Dim procs = Process.GetProcessesByName(p.Exe)
                If p.Exe = "msedgewebview2" AndAlso own IsNot Nothing AndAlso own.Count > 0 Then
                    procs = procs.Where(Function(x) own.Contains(x.Id)).ToArray()
                End If
                If procs.Length = 0 Then Continue For
                Dim commit As Long = 0, ram As Long = 0
                For Each pr In procs
                    Try
                        commit += pr.PrivateMemorySize64
                        ram += pr.WorkingSet64
                    Catch
                    Finally
                        pr.Dispose()
                    End Try
                Next
                list.Add((p.Label & If(procs.Length > 1, $" ×{procs.Length}", ""), commit, ram))
            Catch
            End Try
        Next
        Return list
    End Function

    ''' <summary>One line about memory right now, for logs: free RAM, free memory for programs, graphics memory in use.</summary>
    Public Shared Function MemoryLine() As String
        Dim gb = Function(b As Long) If(b < 0, "?", (b / 1073741824.0).ToString("0.0", Globalization.CultureInfo.InvariantCulture) & " GB")
        Dim parts As New List(Of String)()
        Try
            Dim hw = Current()
            parts.Add($"RAM {gb(FreeRamBytes())} free of {gb(hw.RamBytes)}")
            Dim c = CommitBytes()
            If c.Total > 0 Then parts.Add($"memory for programs (RAM + page file) {gb(c.Free)} free of {gb(c.Total)}")
            Dim used = UsedVramBytes()
            If used > 0 AndAlso hw.VramBytes > 0 Then parts.Add($"graphics memory {gb(used)} used of {gb(hw.VramBytes)}")
            ' (who holds it: each program's commit, with its RAM in use)
            Dim progs = ProcessMemory()
            If progs.Count > 0 Then parts.Add("by program: " & String.Join(", ", progs.Select(Function(x) $"{x.Label} {gb(x.Commit)} (RAM {gb(x.Ram)})")))
        Catch
        End Try
        Return String.Join(" · ", parts)
    End Function

    ''' <summary>Waits (up to <paramref name="maxSeconds"/>) until free RAM stops rising after a model was closed.</summary>
    Public Shared Async Function WaitForRamReleaseAsync(ct As Threading.CancellationToken, Optional maxSeconds As Integer = 10) As Threading.Tasks.Task
        Dim last = FreeRamBytes()
        If last < 0 Then Return
        Dim sw = Stopwatch.StartNew()
        Const Settled = 128L * 1024 * 1024
        While sw.Elapsed.TotalSeconds < maxSeconds
            Await Threading.Tasks.Task.Delay(500, ct)
            Dim now = FreeRamBytes()
            If now < 0 OrElse now - last < Settled Then Exit While    ' stopped going up
            last = now
        End While
    End Function

    Friend Shared Function RunTool(exe As String, args As String, Optional timeoutMs As Integer = 6000) As String
        Try
            Dim psi As New ProcessStartInfo(exe, args) With {
                .UseShellExecute = False, .CreateNoWindow = True,
                .RedirectStandardOutput = True, .RedirectStandardError = True
            }
            Using p = Process.Start(psi)
                Dim outTask = p.StandardOutput.ReadToEndAsync()
                If Not p.WaitForExit(timeoutMs) Then
                    Try : p.Kill() : Catch : End Try
                    Return Nothing
                End If
                Return outTask.Result
            End Using
        Catch
            Return Nothing
        End Try
    End Function
End Class
