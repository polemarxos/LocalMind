

' Copied from PastTint (polemarxos/PastTint, Core/Recipe.vb). Kept as it is there, inside its own namespace, so the two
' stay easy to compare; LocalMind-specific glue is in RestoreTools.vb.
Namespace PastTintCore

''' <summary>What to do with a photo. Every photo has its own copy.</summary>
Public Class Recipe
    Public Property Repair As Boolean = True
    Public Property Sensitivity As Double = 0.5
    Public Property Tone As Boolean = True
    Public Property ToneAmount As Double = 0.8
    ''' <summary>1, 2 or 4 times the size of the photo.</summary>
    Public Property Scale As Integer = 1
    Public Property Grain As Double = 0.5
    Public Property Faces As Boolean = True
    Public Property FaceStrength As Double = 0.6
    Public Property Colorize As Boolean = True
    Public Property ColorModel As String = "vivid"
    Public Property Saturation As Double = 0.9
    Public Property Warmth As Double = 0

    Public Shared ReadOnly ColorModels As String() = {"vivid", "soft", "artistic", "light"}

    Public Function Copy() As Recipe
        Return DirectCast(MemberwiseClone(), Recipe)
    End Function

    ''' <summary>Puts values from a settings file back into their limits.</summary>
    Public Sub Fix()
        Sensitivity = Limit(Sensitivity, 0, 1, 0.5)
        ToneAmount = Limit(ToneAmount, 0, 1, 0.8)
        Grain = Limit(Grain, 0, 1, 0.5)
        FaceStrength = Limit(FaceStrength, 0, 1, 0.6)
        Saturation = Limit(Saturation, 0, 1.6, 0.9)
        Warmth = Limit(Warmth, -1, 1, 0)
        If Scale <> 2 AndAlso Scale <> 4 Then Scale = 1
        If Not ColorModels.Contains(ColorModel) Then ColorModel = "vivid"
    End Sub

    Private Shared Function Limit(v As Double, lo As Double, hi As Double, fallback As Double) As Double
        Return If(Double.IsNaN(v), fallback, Math.Clamp(v, lo, hi))
    End Function

    Public ReadOnly Property UsesUpscaler As Boolean
        Get
            Return Scale > 1 OrElse Grain > 0.001
        End Get
    End Property

    ''' <summary>The files this recipe needs. The large upscaler is only practical on a graphics card.</summary>
    Public Function Needs(onGpu As Boolean) As String()
        Dim l As New List(Of String) From {"onnxruntime", "directml"}
        If Repair Then l.AddRange({"scratch", "lama", "yunet"})
        If UsesUpscaler Then l.Add(If(onGpu, "x4plus", "x4fast"))
        If Faces Then l.AddRange({"yunet", "gfpgan"})
        If Colorize Then l.Add(ColorModel)
        Return l.ToArray()
    End Function
End Class

End Namespace
