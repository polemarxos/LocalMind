Imports System.Collections.Generic
Imports System.Runtime.Serialization
Imports Newtonsoft.Json

Public Class ChatMessage
    Public Property Role As String
    Public Property Content As String
    Public Property Thinking As String
    Public Property Images As List(Of String) = New List(Of String)()
    ''' <summary>Sound files attached to the message (kept in the chat audio folder), e.g. a voice to copy.</summary>
    Public Property AudioFiles As List(Of String) = New List(Of String)()
    ''' <summary>
    ''' The pictures as files, when several were attached together or came in a ZIP / folder (kept in a temporary
    ''' folder): the same change can be made to each of them.
    ''' </summary>
    Public Property PictureFiles As List(Of String) = New List(Of String)()
    ''' <summary>The pictures came from a ZIP or a folder (not attached one by one).</summary>
    Public Property PicturesFromArchive As Boolean
    ''' <summary>🔍 (an answer) The picture this answer zoomed into, and the words asked: for "no, the left one".</summary>
    Public Property ZoomSource As String
    Public Property ZoomRequest As String
    ''' <summary>Model that produced an assistant message (for mixed-model chats).</summary>
    Public Property Model As String
    Public Property TokensPerSecond As Double
    ''' <summary>How long the whole answer took (thinking, tools, pictures, videos…), in seconds.</summary>
    Public Property TotalSeconds As Double

    Public Function ShouldSerializeTotalSeconds() As Boolean
        Return TotalSeconds > 0
    End Function

    Public Function ShouldSerializeImages() As Boolean
        Return Images IsNot Nothing AndAlso Images.Count > 0
    End Function

    Public Function ShouldSerializePictureFiles() As Boolean
        Return PictureFiles IsNot Nothing AndAlso PictureFiles.Count > 0
    End Function

    Public Function ShouldSerializeZoomSource() As Boolean
        Return Not String.IsNullOrEmpty(ZoomSource)
    End Function

    Public Function ShouldSerializeZoomRequest() As Boolean
        Return Not String.IsNullOrEmpty(ZoomRequest)
    End Function

    Public Function ShouldSerializePicturesFromArchive() As Boolean
        Return PicturesFromArchive
    End Function

    Public Function ShouldSerializeAudioFiles() As Boolean
        Return AudioFiles IsNot Nothing AndAlso AudioFiles.Count > 0
    End Function
End Class

Public Class ChatSession
    Public Property Id As String = Guid.NewGuid().ToString("N")
    Public Property Title As String = "New Chat"
    Public Property CreatedAt As DateTime = DateTime.Now
    Public Property UpdatedAt As DateTime = DateTime.Now
    Public Property Model As String
    Public Property PersonaName As String
    ''' <summary>Folder shown in the chat list (empty = no folder).</summary>
    Public Property Folder As String
    Public Property Messages As List(Of ChatMessage) = New List(Of ChatMessage)()

    <OnDeserialized>
    Friend Sub OnDeserializedMethod(context As System.Runtime.Serialization.StreamingContext)
        ' Chats saved by v1 have no UpdatedAt.
        If UpdatedAt = Nothing OrElse UpdatedAt < CreatedAt Then UpdatedAt = CreatedAt
    End Sub
End Class

Public Class Persona
    Public Property Id As String = Guid.NewGuid().ToString("N")
    Public Property Name As String
    Public Property SystemPrompt As String
    Public Property Temperature As Double = 0.7
End Class


