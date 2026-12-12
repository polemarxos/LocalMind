Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq

''' <summary>
''' Data\Logs\updates.log: every update LocalMind installed (itself, an engine), with its date — so "did
''' stable-diffusion.cpp update today?" has an answer after the fact (Updates window → History).
''' </summary>
Public Module UpdateHistory
    Private ReadOnly _lock As New Object()

    Public ReadOnly Property FilePath As String
        Get
            Return Path.Combine(FailureLog.Folder, "updates.log")
        End Get
    End Property

    ''' <summary>One line: "2026-12-13 08:02  Pictures & video (stable-diffusion.cpp): sd-master-1226… → sd-master-1240…". Never throws.</summary>
    Public Sub Add(what As String)
        Try
            SyncLock _lock
                Directory.CreateDirectory(FailureLog.Folder)
                File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm") & "  " & what.Replace(vbCr, " ").Replace(vbLf, " ") & Environment.NewLine)
                ' (the last 500 lines are kept)
                Dim lines = File.ReadAllLines(FilePath)
                If lines.Length > 600 Then File.WriteAllLines(FilePath, lines.Skip(lines.Length - 500))
            End SyncLock
        Catch
        End Try
    End Sub

    ''' <summary>The newest first.</summary>
    Public Function Recent(Optional max As Integer = 200) As List(Of String)
        Try
            SyncLock _lock
                If Not File.Exists(FilePath) Then Return New List(Of String)()
                Return File.ReadAllLines(FilePath).Where(Function(l) l.Trim() <> "").Reverse().Take(max).ToList()
            End SyncLock
        Catch
            Return New List(Of String)()
        End Try
    End Function
End Module
