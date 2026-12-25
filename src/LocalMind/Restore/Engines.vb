Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Reflection
Imports Microsoft.ML.OnnxRuntime

' Copied from PastTint (polemarxos/PastTint, Core/Engines.vb). Kept as it is there, inside its own namespace, so the two
' stay easy to compare; LocalMind-specific glue is in RestoreTools.vb.
Namespace PastTintCore

''' <summary>Points the managed libraries to the native engines that were downloaded into "tools".</summary>
Public Module Engines
    Private _ready As Boolean
    Private _ort As IntPtr

    Public Sub UseOnnx()
        If _ready Then Return
        If OperatingSystem.IsWindows() Then
            Dim dir = Path.Combine(Paths.Tools, "onnxruntime")
            ' load by full path: Windows has an older onnxruntime.dll and DirectML.dll of its own in System32
            NativeLibrary.Load(Path.Combine(dir, "DirectML.dll"))
            _ort = NativeLibrary.Load(Path.Combine(dir, "onnxruntime.dll"))
            Try
                NativeLibrary.SetDllImportResolver(GetType(InferenceSession).Assembly, AddressOf Resolve)
            Catch ex As InvalidOperationException
                Log.Write("onnxruntime already has a resolver: " & ex.Message)
            End Try
        End If
        _ready = True
    End Sub

    Private Function Resolve(name As String, asm As Assembly, search As DllImportSearchPath?) As IntPtr
        If name.StartsWith("onnxruntime", StringComparison.OrdinalIgnoreCase) AndAlso Not name.Contains("extensions") Then Return _ort
        Return IntPtr.Zero
    End Function
End Module

Public Class GpuInfo
    Public Property Index As Integer
    Public Property Name As String
    Public Property VramBytes As Long

    Public ReadOnly Property VramGb As Double
        Get
            Return VramBytes / (1L << 30)
        End Get
    End Property
End Class

''' <summary>Lists the graphics cards in the order DirectML numbers them.</summary>
Public Module Gpu
    <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
    Private Structure AdapterDesc
        <MarshalAs(UnmanagedType.ByValTStr, SizeConst:=128)> Public Description As String
        Public VendorId As UInteger
        Public DeviceId As UInteger
        Public SubSysId As UInteger
        Public Revision As UInteger
        Public DedicatedVideo As UIntPtr
        Public DedicatedSystem As UIntPtr
        Public SharedSystem As UIntPtr
        Public LuidLow As UInteger
        Public LuidHigh As Integer
        Public Flags As UInteger
    End Structure

    Private Declare Function CreateDXGIFactory1 Lib "dxgi" (ByRef riid As Guid, ByRef factory As IntPtr) As Integer

    <UnmanagedFunctionPointer(CallingConvention.StdCall)>
    Private Delegate Function EnumAdapters1Fn(this As IntPtr, index As UInteger, ByRef adapter As IntPtr) As Integer
    <UnmanagedFunctionPointer(CallingConvention.StdCall)>
    Private Delegate Function GetDesc1Fn(this As IntPtr, ByRef desc As AdapterDesc) As Integer

    Private Function Method(Of TFn)(obj As IntPtr, slot As Integer) As TFn
        Dim table = Marshal.ReadIntPtr(obj)
        Return Marshal.GetDelegateForFunctionPointer(Of TFn)(Marshal.ReadIntPtr(table, slot * IntPtr.Size))
    End Function

    Private _list As List(Of GpuInfo)

    Public Function List() As List(Of GpuInfo)
        If _list IsNot Nothing Then Return _list
        Dim res As New List(Of GpuInfo)
        Dim factory As IntPtr
        Try
            Dim iid As New Guid("770aae78-f26f-4dba-a829-253c83d1b387")
            If CreateDXGIFactory1(iid, factory) >= 0 AndAlso factory <> IntPtr.Zero Then
                Dim enumFn = Method(Of EnumAdapters1Fn)(factory, 12)
                For i = 0 To 15
                    Dim ad As IntPtr
                    If enumFn(factory, CUInt(i), ad) < 0 Then Exit For
                    Try
                        Dim d As New AdapterDesc
                        If Method(Of GetDesc1Fn)(ad, 10)(ad, d) >= 0 Then
                            ' flag 2 = software adapter (Microsoft Basic Render Driver)
                            If (d.Flags And 2UI) = 0 AndAlso d.VendorId <> &H1414UI Then
                                res.Add(New GpuInfo With {.Index = i, .Name = d.Description.Trim(), .VramBytes = CLng(d.DedicatedVideo.ToUInt64())})
                            End If
                        End If
                    Finally
                        Marshal.Release(ad)
                    End Try
                Next
            End If
        Catch ex As Exception
            Log.Write("Could not list the graphics cards", ex)
        Finally
            If factory <> IntPtr.Zero Then Marshal.Release(factory)
        End Try
        _list = res
        Return res
    End Function

    ''' <summary>The chosen card, the one with the most memory for "auto", or Nothing for the CPU.</summary>
    Public Function Choose(setting As String) As GpuInfo
        If setting = "cpu" Then Return Nothing
        Dim all = List()
        If setting IsNot Nothing AndAlso setting.StartsWith("gpu:") Then
            Dim hit = all.FirstOrDefault(Function(g) g.Name = setting.Substring(4))
            If hit IsNot Nothing Then Return hit
        End If
        ' built-in graphics with little memory of its own is slower than the CPU for this work
        Return all.Where(Function(g) g.VramGb >= 2.0).OrderByDescending(Function(g) g.VramBytes).FirstOrDefault()
    End Function
End Module

End Namespace
