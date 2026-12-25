Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Linq
Imports System.Windows.Forms

''' <summary>
''' 🔍 Mark what to zoom in on: drag a frame over the picture with the mouse. Opens when the vision model found nothing,
''' when the user wants to mark it themselves, or to check the areas it found before zooming (they are shown and can be
''' kept, or replaced by a new frame).
''' </summary>
Public Class AreaPickerForm
    Inherits Form

    ''' <summary>The areas chosen (in the picture's own pixels); empty when cancelled.</summary>
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public ReadOnly Property Areas As New List(Of Rectangle)()

    Private ReadOnly _img As Bitmap
    Private ReadOnly _canvas As New PictureCanvas()
    Private ReadOnly _proposed As List(Of Rectangle)
    Private _drawn As Rectangle?
    Private _dragFrom As Point?
    Private _dragTo As Point
    Private ReadOnly _btnOk As Button
    Private ReadOnly _hint As Label

    ''' <summary>A panel that paints without flicker.</summary>
    Private Class PictureCanvas
        Inherits Panel
        Public Sub New()
            DoubleBuffered = True
            ResizeRedraw = True
        End Sub
    End Class

    Public Sub New(picture As String, Optional proposed As List(Of Rectangle) = Nothing, Optional what As String = Nothing)
        _img = ImageTools.Load(picture)
        _proposed = If(proposed, New List(Of Rectangle)())
        Text = Localizer.T("Zoom — mark the area")
        StartPosition = FormStartPosition.CenterParent
        MinimizeBox = False
        ShowInTaskbar = False
        KeyPreview = True
        Theme.ApplyForm(Me)
        ' (the picture as big as fits on the screen, at most 1200 × 800)
        Dim scr = Screen.FromPoint(Cursor.Position).WorkingArea
        Dim maxW = Math.Min(1200, scr.Width - 120), maxH = Math.Min(800, scr.Height - 220)
        Dim k = Math.Min(1.0, Math.Min(maxW / CDbl(_img.Width), maxH / CDbl(_img.Height)))
        Dim cw = Math.Max(320, CInt(_img.Width * k)), ch = Math.Max(200, CInt(_img.Height * k))
        ClientSize = New Size(cw + 24, ch + 110)
        MinimumSize = New Size(420, 320)

        _hint = Theme.MakeLabel(If(_proposed.Count > 0,
                                   Localizer.T("The yellow frame is what will be zoomed. Keep it, or drag a new frame with the mouse."),
                                   If(String.IsNullOrWhiteSpace(what), Localizer.T("Drag a frame with the mouse around what to zoom in on."),
                                      String.Format(Localizer.T("'{0}' wasn’t found. Drag a frame with the mouse around it."), what))))
        _hint.AutoSize = False
        _hint.Dock = DockStyle.Top
        _hint.Height = 40
        _hint.Padding = New Padding(12, 10, 12, 0)

        _canvas.Dock = DockStyle.Fill
        _canvas.BackColor = Theme.CBack
        _canvas.Cursor = Cursors.Cross
        AddHandler _canvas.Paint, AddressOf PaintCanvas
        AddHandler _canvas.MouseDown, Sub(s, e)
                                          If e.Button <> MouseButtons.Left OrElse Not PicRect().Contains(e.Location) Then Return
                                          _dragFrom = e.Location
                                          _dragTo = e.Location
                                      End Sub
        AddHandler _canvas.MouseMove, Sub(s, e)
                                          If _dragFrom Is Nothing Then Return
                                          _dragTo = e.Location
                                          _canvas.Invalidate()
                                      End Sub
        AddHandler _canvas.MouseUp, Sub(s, e)
                                        If _dragFrom Is Nothing Then Return
                                        Dim r = ToPicture(_dragFrom.Value, e.Location)
                                        _dragFrom = Nothing
                                        ' (a click without a drag: nothing changes)
                                        If r.Width >= 8 AndAlso r.Height >= 8 Then _drawn = r
                                        UpdateOk()
                                        _canvas.Invalidate()
                                    End Sub

        Dim bar As New FlowLayoutPanel() With {.Dock = DockStyle.Bottom, .Height = 52, .FlowDirection = FlowDirection.RightToLeft,
                                               .Padding = New Padding(10, 10, 10, 6), .BackColor = Theme.CPanel}
        _btnOk = Theme.MakeButton("🔍 " & Localizer.T("Zoom"), primary:=True, width:=120)
        AddHandler _btnOk.Click, Sub()
                                     Areas.Clear()
                                     If _drawn.HasValue Then Areas.Add(_drawn.Value) Else Areas.AddRange(_proposed)
                                     DialogResult = DialogResult.OK
                                     Close()
                                 End Sub
        Dim cancel = Theme.MakeButton(Localizer.T("Cancel"), width:=100)
        AddHandler cancel.Click, Sub()
                                     DialogResult = DialogResult.Cancel
                                     Close()
                                 End Sub
        Dim clear = Theme.MakeButton(Localizer.T("Clear"), width:=100)
        AddHandler clear.Click, Sub()
                                    _drawn = Nothing
                                    _proposed.Clear()
                                    UpdateOk()
                                    _canvas.Invalidate()
                                End Sub
        bar.Controls.AddRange({_btnOk, cancel, clear})
        AcceptButton = _btnOk
        CancelButton = cancel

        Controls.Add(_canvas)
        Controls.Add(_hint)
        Controls.Add(bar)
        UpdateOk()
    End Sub

    Private Sub UpdateOk()
        _btnOk.Enabled = _drawn.HasValue OrElse _proposed.Count > 0
    End Sub

    ''' <summary>Where the picture is drawn in the canvas (fitted, centred).</summary>
    Private Function PicRect() As Rectangle
        Dim cs = _canvas.ClientSize
        Dim k = Math.Min((cs.Width - 8) / CDbl(_img.Width), (cs.Height - 8) / CDbl(_img.Height))
        k = Math.Max(0.01, k)
        Dim w = CInt(_img.Width * k), h = CInt(_img.Height * k)
        Return New Rectangle((cs.Width - w) \ 2, (cs.Height - h) \ 2, w, h)
    End Function

    ''' <summary>A frame dragged on the canvas, in the picture's pixels (kept inside it).</summary>
    Private Function ToPicture(a As Point, b As Point) As Rectangle
        Dim pr = PicRect()
        Dim k = _img.Width / CDbl(pr.Width)
        Dim x1 = (Math.Min(a.X, b.X) - pr.X) * k, y1 = (Math.Min(a.Y, b.Y) - pr.Y) * k
        Dim x2 = (Math.Max(a.X, b.X) - pr.X) * k, y2 = (Math.Max(a.Y, b.Y) - pr.Y) * k
        Dim r = Rectangle.FromLTRB(CInt(Math.Max(0, x1)), CInt(Math.Max(0, y1)), CInt(Math.Min(_img.Width, x2)), CInt(Math.Min(_img.Height, y2)))
        Return r
    End Function

    Private Function ToScreen(r As Rectangle) As RectangleF
        Dim pr = PicRect()
        Dim k = pr.Width / CDbl(_img.Width)
        Return New RectangleF(CSng(pr.X + r.X * k), CSng(pr.Y + r.Y * k), CSng(r.Width * k), CSng(r.Height * k))
    End Function

    Private Sub PaintCanvas(sender As Object, e As PaintEventArgs)
        Dim g = e.Graphics
        g.InterpolationMode = InterpolationMode.HighQualityBicubic
        Dim pr = PicRect()
        g.DrawImage(_img, pr)
        g.SmoothingMode = SmoothingMode.AntiAlias
        Dim frames As New List(Of RectangleF)()
        If _dragFrom IsNot Nothing Then
            frames.Add(ToScreen(ToPicture(_dragFrom.Value, _dragTo)))
        ElseIf _drawn.HasValue Then
            frames.Add(ToScreen(_drawn.Value))
        Else
            frames.AddRange(_proposed.Select(Function(r) ToScreen(r)))
        End If
        If frames.Count = 0 Then Return
        ' (outside the frames a little darker, so what is marked stands out)
        Using outside As New Region(pr)
            For Each f In frames
                outside.Exclude(f)
            Next
            Using dim_ As New SolidBrush(Color.FromArgb(110, 0, 0, 0))
                g.FillRegion(dim_, outside)
            End Using
        End Using
        For Each f In frames
            Using dark As New Pen(Color.FromArgb(170, 0, 0, 0), 5)
                g.DrawRectangle(dark, f.X, f.Y, f.Width, f.Height)
            End Using
            Using p As New Pen(Color.FromArgb(250, 204, 21), 2.5F)
                g.DrawRectangle(p, f.X, f.Y, f.Width, f.Height)
            End Using
        Next
    End Sub

    Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
        _img.Dispose()
        MyBase.OnFormClosed(e)
    End Sub
End Class
