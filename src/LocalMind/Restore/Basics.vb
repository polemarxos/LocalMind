Imports System.IO

' Copied from PastTint (polemarxos/PastTint, Core/Basics.vb). Kept as it is there, inside its own namespace, so the two
' stay easy to compare; LocalMind-specific glue is in RestoreTools.vb.
Namespace PastTintCore

    ''' <summary>Folders. Everything lives next to PastTint.exe, so the whole folder can be moved to another disk or PC.</summary>
    Public Module Paths
        Private _base As String

        Public Property BaseDir As String
            Get
                If _base Is Nothing Then _base = FindBase()
                Return _base
            End Get
            Set(value As String)
                _base = value
            End Set
        End Property

        ''' <summary>True when the exe folder can't be written and the user profile is used instead.</summary>
        Public Property IsFallback As Boolean

        Private Function FindBase() As String
            Dim exeDir = Path.GetDirectoryName(Environment.ProcessPath)
            Try
                Dim probe = Path.Combine(exeDir, ".pasttint-" & Guid.NewGuid().ToString("N") & ".tmp")
                File.WriteAllText(probe, "")
                File.Delete(probe)
                Return exeDir
            Catch
                IsFallback = True
                Dim d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PastTint")
                Directory.CreateDirectory(d)
                Return d
            End Try
        End Function

        Private Function Folder(name As String) As String
            Dim d = Path.Combine(BaseDir, name)
            Directory.CreateDirectory(d)
            Return d
        End Function

        Public ReadOnly Property Tools As String
            Get
                Return Folder("tools")
            End Get
        End Property
    End Module

    ''' <summary>pasttint.log next to the exe. Logging never throws.</summary>
    Public Module Log
        Private ReadOnly _gate As New Object

        Public ReadOnly Property FilePath As String
            Get
                Return Path.Combine(Paths.BaseDir, "pasttint.log")
            End Get
        End Property

        Public Sub Write(text As String, Optional ex As Exception = Nothing)
            Try
                SyncLock _gate
                    Dim f = FilePath
                    If File.Exists(f) AndAlso New FileInfo(f).Length > 1024 * 1024 Then File.Move(f, f & ".old", True)
                    Dim line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") & "  " & text
                    If ex IsNot Nothing Then line &= Environment.NewLine & "    " & ex.ToString().Replace(vbLf, vbLf & "    ")
                    File.AppendAllText(f, line & Environment.NewLine)
                End SyncLock
            Catch
            End Try
        End Sub
    End Module

    ''' <summary>User interface language: every text is written as T("Greek", "English").</summary>
    Public Module Lang
        Public Property Greek As Boolean = True

        Public Function T(el As String, en As String) As String
            Return If(Greek, el, en)
        End Function
    End Module

    Public Module Fmt
        Public Function Bytes(n As Long) As String
            If n >= 1L << 30 Then Return (n / (1L << 30)).ToString("0.0") & " GB"
            If n >= 1L << 20 Then Return (n / (1L << 20)).ToString("0") & " MB"
            Return (n / 1024.0).ToString("0") & " KB"
        End Function

        ''' <summary>A name that Windows accepts as a file or folder name.</summary>
        Public Function SafeName(name As String) As String
            Dim bad = "<>:""/\|?*".ToCharArray()
            Dim sb As New Text.StringBuilder
            For Each c In If(name, "")
                sb.Append(If(AscW(c) < 32 OrElse bad.Contains(c), "_"c, c))
            Next
            Dim r = sb.ToString().Trim().TrimEnd("."c, " "c)
            If r.Length > 100 Then r = r.Substring(0, 100).TrimEnd("."c, " "c)
            If r = "" Then r = "photo"
            Dim stem = r.Split("."c)(0).ToUpperInvariant()
            If {"CON", "PRN", "AUX", "NUL"}.Contains(stem) OrElse Text.RegularExpressions.Regex.IsMatch(stem, "^(COM|LPT)[1-9]$") Then r = "_" & r
            Return r
        End Function
    End Module

End Namespace
