Imports System.Drawing
Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Windows.Forms
Imports Microsoft.Web.WebView2.Core
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Public Class MainForm

    Private _personas As List(Of Persona)
    Private _session As ChatSession
    Private _cts As CancellationTokenSource
    Private _isGenerating As Boolean
    Private _webReady As Boolean
    Private _streamMsgId As String
    ''' <summary>Pictures, videos and songs this answer has made so far (kept when it is stopped).</summary>
    Private _madeMarkdown As String = ""
    Private _streamTokens As Integer
    Private _streamStart As DateTime
    Private _pendingAttachments As New List(Of AttachmentItem)()
    Private _chatContextMenu As ContextMenuStrip
    ' (when a picture / video / sound in the chat was last right-clicked)
    Private _mediaMenuAt As DateTime = DateTime.MinValue
    Private _miDeleteChat As ToolStripMenuItem
    Private _miRenameChat As ToolStripMenuItem

    Private ReadOnly _liveAssistantText As New StringBuilder()
    Private ReadOnly _liveTextLock As New Object()
    Private ReadOnly _liveThinkingText As New StringBuilder()
    Private ReadOnly _liveThinkingLock As New Object()
    Private _lastRenderedThinkingLength As Integer
    Private _firstContentSeen As Boolean

    Private _flushTimer As System.Windows.Forms.Timer
    Private _lastRenderedLength As Integer
    Private _lastRenderedAt As DateTime

    Private _connTimer As System.Windows.Forms.Timer
    Private _statusTimer As System.Windows.Forms.Timer
    Private _lastOnlineState As Boolean = False
    Private _isCheckingConnection As Boolean = False
    Private _isFirstConnectionCheck As Boolean = True
    Private _chatListDirty As Boolean
    Private _modelsDirty As Boolean
    Private _engineInstallTask As Task

    Private Const NoPersonaLabel As String = "(No persona)"
    Private Const SearchPlaceholder As String = "Search chats…"

    Private Class AttachmentItem
        Public Path As String
        Public IsImage As Boolean
        Public IsAudio As Boolean
        Public Text As String
        Public Base64 As String
        ''' <summary>🖼🖼 The pictures of an attached ZIP or folder (copied into a temporary folder).</summary>
        Public PictureFiles As List(Of String)
        Public Chip As Control
        ''' <summary>Reading a scanned document (or the text in a picture) in the background; Send waits for it.</summary>
        Public Reading As Task
    End Class

    Public Sub New()
        InitializeComponent()
        Theme.DarkTitleBar(Me)
        MediaStudio.InpaintComposer = AddressOf ImageTools.CompositeInpaint
        OnnxTools.Register()
        Try
            Me.Icon = Theme.AppIcon()
        Catch
        End Try
    End Sub

    Private ReadOnly Property Settings As AppSettings
        Get
            Return AppCore.Settings
        End Get
    End Property

    '════════════════════════════════════════════════════════════
    '  Startup
    '════════════════════════════════════════════════════════════
    Private Async Sub MainForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        _session = New ChatSession()
        Text = "LocalMind " & Application.ProductVersion.Split("+"c)(0)
        ' 🔄 model updates that waited because their file was in use go in place now, before any model loads
        Dim appliedUpdates As New List(Of String)()
        Try
            appliedUpdates = ModelFiles.ApplyPendingAndTidy()
        Catch
        End Try

        _flushTimer = New System.Windows.Forms.Timer() With {.Interval = 60}
        AddHandler _flushTimer.Tick, AddressOf FlushLiveRender

        _connTimer = New System.Windows.Forms.Timer() With {.Interval = 5000}
        AddHandler _connTimer.Tick, AddressOf CheckConnectionTick

        ' Cheap UI-thread pump for things that change on background threads.
        _statusTimer = New System.Windows.Forms.Timer() With {.Interval = 700}
        AddHandler _statusTimer.Tick, AddressOf StatusTick
        AddHandler lblDownloads.Click, Sub() OpenModelManagerAt("downloads")
        _statusTimer.Start()

        AddHandler AppCore.Engine.StateChanged, AddressOf OnEngineState
        AddHandler AppCore.Library.Changed, Sub() _modelsDirty = True
        AddHandler AppCore.History.Changed, AddressOf OnHistoryChanged
        AddHandler AppCore.Downloads.JobCompleted, AddressOf OnDownloadCompleted
        AddHandler AppCore.BackendChanged, Sub() _modelsDirty = True

        LoadPersonasIntoCombo()
        RefreshChatList()
        Await InitWebViewAsync()

        AppCore.Library.Refresh()
        Await RefreshModelsKeepSelectionAsync()
        Await CheckConnectionNowAsync()
        _connTimer.Start()

        btnThinking.Checked = Settings.ShowThinking
        AddHandler cmbModels.SelectedIndexChanged, AddressOf SaveModelSelection
        AddHandler cmbPersonas.SelectedIndexChanged, AddressOf SavePersonaSelection
        AddHandler ChatAgent.PersonaRequested, AddressOf OnPersonaRequested
        AddHandler btnThinking.CheckedChanged, AddressOf SaveThinkingPreference

        _webReady = True
        txtSearch.Text = ""
        txtSearch.PlaceholderText = SearchPlaceholder
        txtSearch.ForeColor = Theme.CText

        BuildChatContextMenu()
        BuildFileMenuExtras()
        BuildPromptsButton()
        BuildToolsUi()
        BuildFolderFilter()
        SetupTray()
        AddHandler txtInput.DragEnter, AddressOf Files_DragEnter
        AddHandler txtInput.DragDrop, AddressOf Files_DragDrop
        AddHandler Me.DragEnter, AddressOf Files_DragEnter
        AddHandler Me.DragDrop, AddressOf Files_DragDrop

        miNewChat.ShortcutKeys = Keys.Control Or Keys.N
        ApplyModernLayout()
        Localizer.Apply(Me)
        Theme.Recolor(Me)
        If _tray?.ContextMenuStrip IsNot Nothing Then
            For Each it As ToolStripItem In _tray.ContextMenuStrip.Items
                Localizer.WalkItem(it)
            Next
        End If
        ShowEmptyState()
        SetStatus("Ready")

        If Settings.AutoResumeDownloads Then
            Dim n = AppCore.Downloads.ResumePending()
            If n > 0 Then SetStatus($"Resuming {n} unfinished download(s)…")
        End If
        If Settings.LanEnabled Then Await StartLanAsync()

        FirstRun()
        PrepareEngineInBackground()
        ' (screenshot checks)
        Select Case Environment.GetEnvironmentVariable("LOCALMIND_PREVIEW")
            Case "library" : OpenLibrary()
            Case "cast", "characters" : OpenCharacters()
            Case "profiles" : Me.Post(Sub() OpenModelManagerAt("profiles"))
            Case "setup" : Me.Post(Sub() OpenRecommended())
            Case "welcome"
                ' the window a new user sees at the first start
                Me.Post(Sub()
                            Using f As New SetupForm(Localizer.T("Welcome! Download the recommended models for your PC?"))
                                f.ShowDialog(Me)
                            End Using
                        End Sub)
            Case "box"
                Me.Post(Sub() Localizer.Box(Me, "Delete Qwen3-8B (Q4_K_M) from disk? The file is 4.7 GB.", "Delete", MessageBoxButtons.YesNo, MessageBoxIcon.Warning))
            Case "musicvideo-choice"
                ' 🎬🎵 the choice at the start of a music video
                Me.Post(Sub() AskMusicVideoMode("Midnight City", 214, 31, 3))
            Case "cuelist"
                ' (the [ list of speech cues, opened in the chat box)
                Me.Post(Sub()
                            txtInput.Text = If(Localizer.Language = "el", "πες αυτό: [", "say this: [")
                            txtInput.SelectionStart = txtInput.TextLength
                            txtInput.Focus()
                            UpdateMentions()
                        End Sub)
            Case "musicvideo-story", "musicvideo-sing"
                ' 🎬🎵 the story before the video is made (an example story, pictures from Outputs)
                Me.Post(Sub()
                            Dim slots = MusicVideo.SceneSlots(New MusicVideo.SongShape With {.Seconds = 64})
                            Dim el = Localizer.Language = "el"
                            Dim story = MusicVideo.ParseStory(
                                "{""title"":""Midnight City"",""summary"":""" & If(el, "Δύο φίλοι περιπλανιούνται στην πόλη τη νύχτα, χάνονται στο πλήθος και ξαναβρίσκονται στην ταράτσα την ώρα που ξημερώνει.",
                                                                                   "Two friends wander the city at night, lose each other in the crowd and meet again on a rooftop at dawn.") &
                                """,""style"":""cinematic, neon reflections, 35mm film grain, teal and orange"",""scenes"":[" &
                                "{""pictures"":[1],""prompt"":""a young woman with red hair walks alone down a rainy street at night, neon reflections, slow dolly forward""}," &
                                "{""pictures"":[2],""prompt"":""her friend in a yellow raincoat waits at a crowded crossing, looking around, handheld camera""}," &
                                "{""pictures"":[1,2],""prompt"":""the two friends run through the crowd towards each other, lights streaking, fast tracking shot""}," &
                                "{""pictures"":[3],""prompt"":""a quiet rooftop above the city, first light of dawn, slow crane up""}," &
                                "{""pictures"":[1,2,3],""prompt"":""the friends sit on the rooftop edge laughing as the sun rises, gentle push-in""}," &
                                "{""pictures"":[],""prompt"":""a tram passes below the rooftop, morning mist over the river, wide shot""}," &
                                "{""pictures"":[2],""prompt"":""close-up of the friend in the yellow raincoat smiling, golden light on her face""}," &
                                "{""pictures"":[1],""prompt"":""the red-haired woman throws her arms up as birds fly past, slow motion""}," &
                                "{""pictures"":[1,2],""prompt"":""the two friends walk away along the river at sunrise, camera rises slowly""}]}", slots, 3)
                            AddWordsForPreview(story)
                            ' (🎤 lip sync asked for: the sung scenes ticked)
                            If Environment.GetEnvironmentVariable("LOCALMIND_PREVIEW") = "musicvideo-sing" Then MusicVideo.PickSung(story)
                            Dim pics = Directory.GetFiles(MediaStudio.OutputFolder).Where(AddressOf ImageTools.IsPicture).Take(3).ToList()
                            While pics.Count < 3 : pics.Add("picture.png") : End While
                            Using f As New MusicVideoForm(story, pics, "Midnight City", MusicVideo.Estimate(story.Scenes.Count))
                                f.ShowDialog(Me)
                            End Using
                        End Sub)
            Case "zoompick"
                ' 🔍 the area window, with a frame proposed (LOCALMIND_PREVIEW_PIC, else the first picture in Outputs)
                Me.Post(Sub()
                            Dim pic = Environment.GetEnvironmentVariable("LOCALMIND_PREVIEW_PIC")
                            If String.IsNullOrEmpty(pic) OrElse Not File.Exists(pic) Then pic = Directory.GetFiles(MediaStudio.OutputFolder).FirstOrDefault(AddressOf ImageTools.IsPicture)
                            If pic Is Nothing Then Return
                            Dim sz = ImageTools.SizeOf(pic)
                            Using f As New AreaPickerForm(pic, New List(Of Rectangle) From {New Rectangle(sz.Width \ 2, sz.Height \ 12, sz.Width * 9 \ 20, sz.Height * 3 \ 4)})
                                f.ShowDialog(Me)
                            End Using
                        End Sub)
            Case "updates"
                ' 🔄 the notice of engines with a new version
                Me.Post(Sub() ShowEngineUpdatesNotice(New List(Of EngineUpdater.Available) From {
                            New EngineUpdater.Available With {.Key = "llama", .Name = "llama.cpp", .Installed = "b13696", .Newer = "b13702"},
                            New EngineUpdater.Available With {.Key = "sd", .Name = "stable-diffusion.cpp", .Installed = "sd-master-1300-43c763e-r21", .Newer = "sd-master-1304-9be1d20-r21"}}))
            Case "settings-look"
                Me.Post(Sub()
                            Using sf As New SettingsForm()
                                AddHandler sf.Shown, Sub()
                                                         Dim tabs = sf.Controls.OfType(Of TabControl)().FirstOrDefault()
                                                         If tabs IsNot Nothing Then tabs.SelectedIndex = tabs.TabCount - 1
                                                     End Sub
                                sf.ShowDialog(Me)
                            End Using
                        End Sub)
            Case Else
                ' any window by name (screenshot checks): LOCALMIND_PREVIEW=form:KnowledgeForm
                Dim pv = Environment.GetEnvironmentVariable("LOCALMIND_PREVIEW")
                If pv IsNot Nothing AndAlso pv.StartsWith("form:") Then
                    Try
                        Dim t = GetType(MainForm).Assembly.GetType("LocalMind." & pv.Substring(5))
                        Dim ctor = t.GetConstructors().OrderBy(Function(c) c.GetParameters().Length).First()
                        Dim args = ctor.GetParameters().Select(Function(pp) As Object
                                                                   If pp.HasDefaultValue Then Return pp.DefaultValue
                                                                   If pp.ParameterType Is GetType(String) Then Return ""
                                                                   If pp.ParameterType Is GetType(List(Of Persona)) Then Return AppCore.Personas.Load()
                                                                   If pp.ParameterType.IsGenericType AndAlso pp.ParameterType.GetGenericTypeDefinition() Is GetType(IEnumerable(Of )) Then Return New List(Of String) From {"Qwen3-8B-Q4_K_M"}
                                                                   If pp.ParameterType Is GetType(Func(Of String, Task(Of String))) Then Return CType(Function(q As String) Task.FromResult(""), Func(Of String, Task(Of String)))
                                                                   Return Nothing
                                                               End Function).ToArray()
                        Dim f = CType(ctor.Invoke(args), Form)
                        f.Show(Me)
                    Catch ex As Exception
                        SetStatus("preview: " & ex.Message)
                    End Try
                End If
        End Select

        ' Help → Check for updates / Update everything now, plus a quiet daily round that updates
        ' LocalMind, the engines and the model list by itself.
        ' (one item: LocalMind, the engines, the model list and your models' updates, with every version in the answer)
        Dim miUpdate As New ToolStripMenuItem(Localizer.T("Check for updates…"))
        ' (the window opens at once with the list of what is being checked)
        AddHandler miUpdate.Click, Sub() OpenUpdatesWindow()
        ' 📋 what is needed to understand a problem on this PC, ready to paste in a message
        Dim miDiag As New ToolStripMenuItem(Localizer.T("📋 Copy diagnostics"))
        AddHandler miDiag.Click, Sub()
                                     Dim text As String
                                     Try
                                         text = DiagnosticsReport.Build()
                                     Catch ex As Exception
                                         text = "LocalMind diagnostics failed: " & ex.Message
                                     End Try
                                     Try
                                         Clipboard.SetText(text)
                                         Localizer.Box(Me, Localizer.T("The diagnostics are copied. Paste them (Ctrl+V) in your message.") & vbCrLf & vbCrLf &
                                                           Localizer.T("They contain your PC, the engine versions and the last failures (with what you asked). No API keys or chats."),
                                                       "LocalMind", MessageBoxButtons.OK, MessageBoxIcon.Information)
                                     Catch ex As Exception
                                         Localizer.Box(Me, ex.Message, "LocalMind")
                                     End Try
                                 End Sub
        Dim miFailLog As New ToolStripMenuItem(Localizer.T("Open the failure log"))
        AddHandler miFailLog.Click, Sub()
                                        Try
                                            If Not IO.File.Exists(FailureLog.FilePath) Then
                                                Localizer.Box(Me, Localizer.T("Nothing has failed yet."), "LocalMind")
                                                Return
                                            End If
                                            Process.Start(New ProcessStartInfo(FailureLog.FilePath) With {.UseShellExecute = True})
                                        Catch ex As Exception
                                            Localizer.Box(Me, ex.Message, "LocalMind")
                                        End Try
                                    End Sub
        menuHelp.DropDownItems.Insert(0, New ToolStripSeparator())
        menuHelp.DropDownItems.Insert(0, miFailLog)
        menuHelp.DropDownItems.Insert(0, miDiag)
        menuHelp.DropDownItems.Insert(0, miUpdate)
        ' 🔄 model updates and 🧹 disk space (Models menu)
        Dim miModelUpdates As New ToolStripMenuItem("🔄 " & Localizer.T("Model updates…"))
        AddHandler miModelUpdates.Click, Sub() ShowModelUpdates(Nothing)
        Dim miDisk As New ToolStripMenuItem("🧹 " & Localizer.T("Disk space…"))
        AddHandler miDisk.Click, Sub()
                                     Using f As New DiskSpaceForm()
                                         f.ShowDialog(Me)
                                     End Using
                                 End Sub
        menuModels.DropDownItems.Add(New ToolStripSeparator())
        menuModels.DropDownItems.Add(miModelUpdates)
        menuModels.DropDownItems.Add(miDisk)
        If appliedUpdates.Count > 0 Then SetStatus("🔄 " & Localizer.T("Updated:") & " " & String.Join(", ", appliedUpdates))
        AddHandler EngineHistory.RolledBack, AddressOf OnEngineRolledBack
        CheckEnginesAtStartLater()
        AutoUpdateEverythingLater()
        LoadDone.TrySetResult(True)
        ' "Set up myself" at the first start: straight to the Model Manager
        If OpenModelsAfterLoad Then Me.Post(Sub() OpenModelManagerAt(Nothing))
    End Sub

    ''' <summary>Opens the Model Manager once the window is up (the first start's "Set up myself").</summary>
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property OpenModelsAfterLoad As Boolean

    ''' <summary>Set when the window has finished loading (the loading screen waits for it).</summary>
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public ReadOnly Property LoadDone As New TaskCompletionSource(Of Boolean)()

    ''' <summary>Closes LocalMind and opens it again (e.g. for a new look).</summary>
    Public Sub RestartApp()
        Updater.Restart(Environment.ProcessPath)
        _reallyExit = True
        Close()
    End Sub


    ''' <summary>One-time welcome: choose abilities, then the Model Manager for new users.</summary>
    Private Sub FirstRun()
        If Not Settings.FeaturesAsked Then
            Using f As New FeaturesForm()
                f.ShowDialog(Me)
            End Using
            ApplyFeatures()
        End If

        If OfferRestoredModels() Then Return
        If Not Settings.FirstRunDone Then
            If Settings.Backend = BackendKind.BuiltIn AndAlso AppCore.Library.All().Count = 0 Then
                ' the first setup comes before the app: the recommended models for this PC, or "set up myself";
                ' closing it closes LocalMind, and it shows again at the next start
                Dim choice As String
                Hide()
                Using f As New SetupForm(Localizer.T("Welcome! Download the recommended models for your PC?"), welcome:=True)
                    f.ShowDialog()
                    choice = f.Choice
                End Using
                If choice = "" Then
                    _closingDone = True
                    _reallyExit = True
                    Me.Post(Sub() Close())
                    Return
                End If
                Show()
                Activate()
                _modelsDirty = True
                Settings.FirstRunDone = True
                AppCore.SaveSettings()
                If choice = "manual" Then Me.Post(Sub() OpenModelManagerAt(Nothing))
                Return
            End If
            Settings.FirstRunDone = True
            AppCore.SaveSettings()
        ElseIf Settings.Backend = BackendKind.BuiltIn Then
            Dim unused = OfferSetupUpdateAsync()
        End If
    End Sub

    ''' <summary>Installs the llama.cpp engine in the background so it's ready when the first model finishes downloading.</summary>
    Private Sub PrepareEngineInBackground()
        If Settings.Backend <> BackendKind.BuiltIn OrElse AppCore.Engine.IsInstalled() Then Return
        If _engineInstallTask IsNot Nothing AndAlso Not _engineInstallTask.IsCompleted Then Return
        Dim prog As New Progress(Of (Text As String, Percent As Integer))(Sub(p) SetStatus(p.Text))
        _engineInstallTask = Task.Run(Async Function()
                                          Try
                                              Await AppCore.Engine.InstallAsync(prog, CancellationToken.None)
                                              SetStatus("AI engine installed")
                                          Catch ex As Exception
                                              SetStatus("Engine install failed (will retry on first message): " & ex.Message)
                                          End Try
                                      End Function)
    End Sub


    '════════════════════════════════════════════════════════════
    '  Personas
    '════════════════════════════════════════════════════════════
    Private Sub LoadPersonasIntoCombo()
        _personas = AppCore.Personas.Load()
        Dim prevName = If(cmbPersonas.SelectedItem?.ToString(), Settings.LastPersona)

        cmbPersonas.Items.Clear()
        cmbPersonas.Items.Add(NoPersonaLabel)
        For Each p In _personas
            cmbPersonas.Items.Add(p.Name)
        Next

        Dim idx = 0
        If Not String.IsNullOrEmpty(prevName) AndAlso prevName <> NoPersonaLabel Then
            For i = 0 To _personas.Count - 1
                If String.Equals(_personas(i).Name, prevName, StringComparison.OrdinalIgnoreCase) Then
                    idx = i + 1
                    Exit For
                End If
            Next
        End If
        If cmbPersonas.Items.Count > 0 Then cmbPersonas.SelectedIndex = idx
    End Sub

    ''' <summary>The chat said "your persona is …": pick that persona (a new role is saved so it can be picked again).</summary>
    Private Sub OnPersonaRequested(p As Persona)
        If p Is Nothing OrElse IsDisposed Then Return
        If InvokeRequired Then
            BeginInvoke(Sub() OnPersonaRequested(p))
            Return
        End If
        Try
            Dim list = AppCore.Personas.Load()
            If Not list.Any(Function(x) x.Id = p.Id OrElse String.Equals(x.Name, p.Name, StringComparison.OrdinalIgnoreCase)) Then
                list.Add(p)
                AppCore.Personas.Save(list)
            End If
            LoadPersonasIntoCombo()
            Dim i = cmbPersonas.Items.IndexOf(p.Name)
            If i > 0 Then cmbPersonas.SelectedIndex = i
            SetStatus(Localizer.T("Persona") & ": " & p.Name)
        Catch
        End Try
    End Sub

    Private ReadOnly Property CurrentPersona As Persona
        Get
            If cmbPersonas.SelectedIndex <= 0 OrElse _personas Is Nothing Then Return Nothing
            Dim i = cmbPersonas.SelectedIndex - 1
            If i < 0 OrElse i >= _personas.Count Then Return Nothing
            Return _personas(i)
        End Get
    End Property

    Private Sub SavePersonaSelection(sender As Object, e As EventArgs)
        Dim p = CurrentPersona
        Settings.LastPersona = If(p IsNot Nothing, p.Name, "")
        AppCore.SaveSettings()
        If p IsNot Nothing Then SetStatus("Persona: " & p.Name)
    End Sub

    Private Sub btnEditPersona_Click(sender As Object, e As EventArgs) Handles btnEditPersona.Click
        Dim currentId = CurrentPersona?.Id
        Using dlg As New PersonaEditorForm(_personas)
            If dlg.ShowDialog(Me) <> DialogResult.OK Then Return
        End Using
        _personas = AppCore.Personas.Load()
        LoadPersonasIntoCombo()
        Dim idx = 0
        If currentId IsNot Nothing Then
            For i = 0 To _personas.Count - 1
                If _personas(i).Id = currentId Then
                    idx = i + 1
                    Exit For
                End If
            Next
        End If
        If cmbPersonas.Items.Count > 0 Then cmbPersonas.SelectedIndex = idx
        SetStatus($"Saved {_personas.Count} persona(s) → {AppCore.Personas.FilePath}")
    End Sub

    '════════════════════════════════════════════════════════════
    '  Backend status / models
    '════════════════════════════════════════════════════════════
    Private Async Sub CheckConnectionTick(sender As Object, e As EventArgs)
        Await CheckConnectionNowAsync()
    End Sub

    Private Async Function CheckConnectionNowAsync() As Task
        If Settings.Backend = BackendKind.BuiltIn Then
            ShowEngineState(AppCore.Engine.State, AppCore.Engine.StateMessage)
            Return
        End If
        If _isCheckingConnection Then Return
        _isCheckingConnection = True
        Try
            Dim online As Boolean
            Try
                online = Await AppCore.Backend.IsOnlineAsync()
            Catch
                online = False
            End Try

            Dim name = "Server"
            SetConnLabel(If(online, $"● {name} connected", $"● {name} offline"), If(online, Color.LimeGreen, Color.IndianRed))

            If online AndAlso Not _lastOnlineState AndAlso Not _isFirstConnectionCheck AndAlso Not _isGenerating Then
                SetStatus(name & " reconnected — refreshing models…")
                Await RefreshModelsKeepSelectionAsync()
            ElseIf Not online AndAlso _lastOnlineState Then
                SetStatus(name & " disconnected")
            End If
            _lastOnlineState = online
            _isFirstConnectionCheck = False
        Finally
            _isCheckingConnection = False
        End Try
    End Function

    Private Sub SetConnLabel(text As String, color As Color)
        text = Localizer.T(text)
        If lblConnection.Text <> text Then lblConnection.Text = text
        ' softer versions of the traffic-light colors
        lblConnection.ForeColor = If(color = Color.LimeGreen, Theme.CGood, If(color = Color.Gold, Theme.CWarn,
                                  If(color = Color.IndianRed, Theme.CBad, If(color = Color.Gray, Theme.CDim, color))))
    End Sub

    Private Sub OnEngineState(state As EngineState, message As String)
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Me.Post(Sub()
                    If Settings.Backend <> BackendKind.BuiltIn Then Return
                    ShowEngineState(state, message)
                    If _isGenerating AndAlso (state = EngineState.Stopped OrElse state = EngineState.NotInstalled) Then
                        ' the chat model steps aside so music, pictures or video get the graphics card: not "idle"
                        SetStatus(Localizer.T("Chat model unloaded to free the graphics card — working on your request…"))
                    ElseIf Not String.IsNullOrEmpty(message) Then
                        SetStatus(message)
                    End If
                    If _isGenerating AndAlso state = EngineState.Loading AndAlso _streamMsgId IsNot Nothing Then
                        Js($"setStatusText('{_streamMsgId}', {JsonConvert.SerializeObject("⏳ " & message)});")
                    End If
                End Sub)
    End Sub

    Private Sub ShowEngineState(state As EngineState, message As String)
        ' The chat model is often unloaded while pictures, video or music are made: say what is working instead of "idle".
        If state <> EngineState.Loading AndAlso state <> EngineState.Installing AndAlso state <> EngineState.Error Then
            If MediaStudio.IsBusy Then
                SetConnLabel("◌ Making a picture or video…", Color.Gold)
                lblConnection.ToolTipText = ""
                Return
            End If
            If AudioStudio.IsBusy Then
                SetConnLabel("◌ Making sound…", Color.Gold)
                lblConnection.ToolTipText = ""
                Return
            End If
            If _isGenerating AndAlso state = EngineState.Stopped Then
                SetConnLabel("◌ Working…", Color.Gold)
                lblConnection.ToolTipText = ""
                Return
            End If
        End If
        Select Case state
            Case EngineState.Ready
                SetConnLabel("● Ready", Color.LimeGreen)
                lblConnection.ToolTipText = If(AppCore.Engine.CurrentModel?.DisplayName, "")
            Case EngineState.Loading
                SetConnLabel("◌ Loading model…", Color.Gold)
            Case EngineState.Installing
                SetConnLabel("◌ Installing engine…", Color.Gold)
            Case EngineState.NotInstalled
                SetConnLabel("○ Engine not installed", Color.Gray)
            Case EngineState.Error
                SetConnLabel("● Engine error", Color.IndianRed)
                lblConnection.ToolTipText = message
            Case Else
                SetConnLabel("○ Ready (no chat model loaded)", Color.Silver)
                lblConnection.ToolTipText = Localizer.T("The chat model loads with your next message")
        End Select
    End Sub

    Private Async Function RefreshModelsKeepSelectionAsync() As Task
        Dim wanted = If(cmbModels.SelectedItem?.ToString(), Settings.LastModel)
        Dim models As List(Of String)
        Try
            models = Await AppCore.Backend.ListModelsAsync()
        Catch
            models = New List(Of String)()
        End Try
        cmbModels.Items.Clear()
        For Each m In models
            cmbModels.Items.Add(m)
        Next
        Dim idx = -1
        If Not String.IsNullOrEmpty(wanted) Then idx = cmbModels.Items.IndexOf(wanted)
        If idx < 0 AndAlso cmbModels.Items.Count > 0 Then idx = 0
        _fillingModels = True
        Try
            If idx >= 0 Then cmbModels.SelectedIndex = idx
        Finally
            _fillingModels = False
        End Try
        If _session IsNot Nothing AndAlso _session.Messages.Count = 0 Then ShowEmptyState()
    End Function

    ''' <summary>True while the list is refilled (not a choice of the user: nothing is loaded).</summary>
    Private _fillingModels As Boolean

    Private Sub SaveModelSelection(sender As Object, e As EventArgs)
        If cmbModels.SelectedItem IsNot Nothing Then Settings.LastModel = cmbModels.SelectedItem.ToString()
        AppCore.SaveSettings()
        If _session IsNot Nothing AndAlso _session.Messages.Count = 0 Then ShowEmptyState()
        ' Warm up when the user picks a model, so the first answer is quicker (never at start or on a list refresh).
        If Settings.Backend = BackendKind.BuiltIn AndAlso Not _isGenerating AndAlso Not _fillingModels Then
            Dim m = AppCore.Library.FindByName(Settings.LastModel)
            If m IsNot Nothing AndAlso AppCore.Engine.IsInstalled() Then
                Task.Run(Async Function()
                             Try
                                 Await AppCore.Engine.EnsureModelAsync(m, CancellationToken.None)
                             Catch ex As Exception
                                 SetStatus("Could not load model: " & FirstLine(ex.Message))
                             End Try
                         End Function)
            End If
        End If
    End Sub

    Private Sub SaveThinkingPreference(sender As Object, e As EventArgs)
        Settings.ShowThinking = btnThinking.Checked
        AppCore.SaveSettings()
        SetStatus(If(btnThinking.Checked, "Thinking mode enabled", "Thinking mode disabled"))
    End Sub

    Private _chatViewLight As Boolean

    ''' <summary>
    ''' While a picture, video, song or voice is being made, the chat view (WebView2) is asked to use as little memory
    ''' as it can, so the engine gets it; back to normal afterwards.
    ''' </summary>
    Private Sub LightenChatViewWhileBusy()
        Try
            Dim busy = MediaStudio.IsBusy OrElse AudioStudio.IsBusy
            If busy = _chatViewLight OrElse webChat?.CoreWebView2 Is Nothing Then Return
            webChat.CoreWebView2.MemoryUsageTargetLevel = If(busy, CoreWebView2MemoryUsageTargetLevel.Low, CoreWebView2MemoryUsageTargetLevel.Normal)
            _chatViewLight = busy
        Catch
        End Try
    End Sub

    ''' <summary>UI-thread housekeeping: download progress, refreshes requested by background threads.</summary>
    Private Async Sub StatusTick(sender As Object, e As EventArgs)
        ShowDownloadProgress()
        ShowLoadedMode()
        LightenChatViewWhileBusy()
        Dim lanText = LanButtonText()
        If btnLan.Text <> lanText Then btnLan.Text = lanText

        If _modelsDirty AndAlso Not _isGenerating Then
            _modelsDirty = False
            Await RefreshModelsKeepSelectionAsync()
        End If
        If _chatListDirty Then
            _chatListDirty = False
            If txtSearch.Text = SearchPlaceholder OrElse txtSearch.Text.Trim() = "" Then RefreshChatList()
        End If
    End Sub

    Private _dlBar As ToolStripProgressBar

    ''' <summary>⬇ Downloads that keep going after the Model Manager is closed: a small progress bar in the status bar
    ''' (the details are in its tooltip; click it for the download list).</summary>
    Private Sub ShowDownloadProgress()
        Dim active = AppCore.Downloads.Jobs().Where(Function(j) j.Status = DownloadStatus.Downloading OrElse j.Status = DownloadStatus.Resolving OrElse
                                                                j.Status = DownloadStatus.Verifying OrElse j.Status = DownloadStatus.Queued).ToList()
        If _dlBar Is Nothing Then
            _dlBar = New ToolStripProgressBar() With {.Size = New Size(110, 14), .Minimum = 0, .Maximum = 100, .Visible = False, .Margin = New Padding(6, 4, 2, 2)}
            AddHandler _dlBar.Click, Sub() OpenModelManagerAt("downloads")
            statusStrip.Items.Insert(statusStrip.Items.IndexOf(lblDownloads), _dlBar)
        End If
        If active.Count = 0 Then
            If _dlBar.Visible Then _dlBar.Visible = False
            If lblDownloads.Visible Then lblDownloads.Visible = False
            Return
        End If
        Dim cur = If(active.FirstOrDefault(Function(j) j.Status = DownloadStatus.Downloading), active(0))
        Dim pct = Math.Max(0, Math.Min(100, cur.Percent))
        If _dlBar.Value <> pct Then _dlBar.Value = pct
        Dim t = $"{pct}%" & If(active.Count > 1, $" (+{active.Count - 1})", "")
        If lblDownloads.Text <> t Then lblDownloads.Text = t
        Dim tip = String.Join(vbCrLf, active.Select(Function(j) j.ModelName & " — " & j.StatusText)) & vbCrLf & Localizer.T("Click to see the downloads")
        _dlBar.ToolTipText = tip
        lblDownloads.ToolTipText = tip
        If Not _dlBar.Visible Then _dlBar.Visible = True
        If Not lblDownloads.Visible Then
            lblDownloads.Visible = True
            lblDownloads.ForeColor = Color.White
        End If
    End Sub

    Private Sub OnDownloadCompleted(job As DownloadJob)
        If job.Work IsNot Nothing Then Return          ' (pictures, video, music, voice: nothing to do for the chat)
        _modelsDirty = True
        SetStatus($"✔ {job.ModelName} ({job.Quant}) downloaded — ready to chat")
        If String.IsNullOrEmpty(Settings.LastModel) OrElse AppCore.Library.FindByName(Settings.LastModel) Is Nothing Then
            Settings.LastModel = job.ModelName & " · " & job.Quant
            AppCore.SaveSettings()
        End If
    End Sub

    Private Sub OnHistoryChanged(id As String)
        _chatListDirty = True
        ' A phone continued the chat that is open here → reload it so the PC shows the new messages.
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Me.Post(Async Sub()
                    If _isGenerating OrElse _session Is Nothing OrElse _session.Id <> id Then Return
                    Dim fresh = AppCore.History.Load(id)
                    If fresh IsNot Nothing AndAlso fresh IsNot _session Then
                        _session = fresh
                        Await RebuildChatDisplayAsync()
                    End If
                End Sub)
    End Sub

    '════════════════════════════════════════════════════════════
    '  WebView
    '════════════════════════════════════════════════════════════
    ''' <summary>
    ''' Runs a script in the chat view. Until the view is ready (it starts in the background, and a chat can be
    ''' clicked before that), nothing runs: the chat is drawn in full once the view is ready.
    ''' </summary>
    Private Function Js(script As String) As Task(Of String)
        If webChat Is Nothing OrElse webChat.IsDisposed OrElse webChat.CoreWebView2 Is Nothing OrElse Not _viewReady Then
            _redrawWhenReady = True
            Return Task.FromResult(Of String)(Nothing)
        End If
        Try
            Return webChat.ExecuteScriptAsync(script)
        Catch ex As InvalidOperationException
            _redrawWhenReady = True
            Return Task.FromResult(Of String)(Nothing)
        End Try
    End Function

    Private _viewReady As Boolean
    Private _redrawWhenReady As Boolean

    Private Async Function InitWebViewAsync() As Task
        Try
            Dim env = Await CoreWebView2Environment.CreateAsync(Nothing, AppPaths.WebViewFolder)
            Await webChat.EnsureCoreWebView2Async(env)
            webChat.CoreWebView2.Settings.AreDefaultContextMenusEnabled = True
            webChat.CoreWebView2.Settings.AreDevToolsEnabled = False
            webChat.CoreWebView2.Settings.IsStatusBarEnabled = False
            AddHandler webChat.CoreWebView2.WebMessageReceived, AddressOf OnWebMessage
            Try
                webChat.CoreWebView2.SetVirtualHostNameToFolderMapping("outputs.localmind", MediaStudio.OutputFolder,
                                                                      CoreWebView2HostResourceAccessKind.Allow)
            Catch
            End Try
            ' ⬇ "Download" in a player's menu (or a picture's "Save image as…"): our save window instead, which also
            ' offers the other formats (MP3 / MP4 / WAV for sound)
            AddHandler webChat.CoreWebView2.DownloadStarting, Sub(s, a)
                                                                  Dim u As Uri = Nothing
                                                                  If Not Uri.TryCreate(a.DownloadOperation.Uri, UriKind.Absolute, u) OrElse
                                                                     Not u.Host.Equals("outputs.localmind", StringComparison.OrdinalIgnoreCase) Then Return
                                                                  ' (the place was already chosen in the browser's own save window — "Save image as…"
                                                                  '  from the right-click menu: it is saved there, no second window)
                                                                  If (DateTime.Now - _mediaMenuAt).TotalMinutes < 2 Then
                                                                      _mediaMenuAt = DateTime.MinValue
                                                                      a.Handled = True
                                                                      Return
                                                                  End If
                                                                  Try
                                                                      Dim chosenDir = IO.Path.GetDirectoryName(If(a.ResultFilePath, ""))
                                                                      Dim defaultDir = webChat.CoreWebView2.Profile.DefaultDownloadFolderPath
                                                                      If Not String.IsNullOrEmpty(chosenDir) AndAlso Not String.IsNullOrEmpty(defaultDir) AndAlso
                                                                         Not String.Equals(IO.Path.GetFullPath(chosenDir).TrimEnd("\"c), IO.Path.GetFullPath(defaultDir).TrimEnd("\"c), StringComparison.OrdinalIgnoreCase) Then
                                                                          a.Handled = True
                                                                          Return
                                                                      End If
                                                                  Catch
                                                                  End Try
                                                                  a.Cancel = True
                                                                  Dim name = Uri.UnescapeDataString(u.AbsolutePath.TrimStart("/"c))
                                                                  Me.Post(Sub() ExportOutput(name))
                                                              End Sub
            ' 💾 right-click → "Save image as…" / "Save video as…" on a result: the browser would first ask for a place by
            '  itself and then the download above asks again (two save windows). Its item is replaced by ours, which opens
            '  only LocalMind's save window.
            AddHandler webChat.CoreWebView2.ContextMenuRequested,
                Sub(s, a)
                    Try
                        Dim src = If(a.ContextMenuTarget.HasSourceUri, a.ContextMenuTarget.SourceUri, If(a.ContextMenuTarget.HasLinkUri, a.ContextMenuTarget.LinkUri, Nothing))
                        Dim u As Uri = Nothing
                        If src Is Nothing OrElse Not Uri.TryCreate(src, UriKind.Absolute, u) OrElse
                           Not u.Host.Equals("outputs.localmind", StringComparison.OrdinalIgnoreCase) Then Return
                        Dim name = Uri.UnescapeDataString(u.AbsolutePath.TrimStart("/"c))
                        For i = a.MenuItems.Count - 1 To 0 Step -1
                            Dim it = a.MenuItems(i)
                            If it.Name.StartsWith("save", StringComparison.OrdinalIgnoreCase) AndAlso it.Name.EndsWith("As", StringComparison.OrdinalIgnoreCase) Then
                                Dim ours = webChat.CoreWebView2.Environment.CreateContextMenuItem(it.Label, Nothing, CoreWebView2ContextMenuItemKind.Command)
                                AddHandler ours.CustomItemSelected, Sub() Me.Post(Sub() ExportOutput(name))
                                a.MenuItems.RemoveAt(i)
                                a.MenuItems.Insert(i, ours)
                            End If
                        Next
                    Catch
                    End Try
                End Sub
            ' Links in answers open in the real browser, not inside the chat view.
            AddHandler webChat.CoreWebView2.NewWindowRequested, Sub(s, a)
                                                                    a.Handled = True
                                                                    If Not TryChatAction(a.Uri) Then ModelManagerForm.OpenUrl(a.Uri)
                                                                End Sub
            AddHandler webChat.CoreWebView2.NavigationStarting, Sub(s, a)
                                                                    If a.Uri.StartsWith("http", StringComparison.OrdinalIgnoreCase) Then
                                                                        a.Cancel = True
                                                                        If Not TryChatAction(a.Uri) Then ModelManagerForm.OpenUrl(a.Uri)
                                                                    End If
                                                                End Sub
            Dim tcs As New TaskCompletionSource(Of Boolean)()
            Dim handler As EventHandler(Of CoreWebView2NavigationCompletedEventArgs) = Sub(s, a) tcs.TrySetResult(True)
            AddHandler webChat.CoreWebView2.NavigationCompleted, handler
            webChat.CoreWebView2.NavigateToString(MarkdownRenderer.ShellHtml())
            Await Task.WhenAny(tcs.Task, Task.Delay(5000))
            _viewReady = True
            Await Js("L = " & Localizer.ChatViewStrings() & ";")
            RemoveHandler webChat.CoreWebView2.NavigationCompleted, handler
            ' a chat chosen while the view was starting is drawn now
            If _redrawWhenReady AndAlso _session IsNot Nothing Then
                _redrawWhenReady = False
                Await RebuildChatDisplayAsync()
            End If
        Catch ex As Exception
            Localizer.Box("WebView2 runtime not found." & vbCrLf & ex.Message,
                            "WebView2", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Function

    Private Sub OnWebMessage(sender As Object, e As CoreWebView2WebMessageReceivedEventArgs)
        Try
            Dim obj = JObject.Parse(e.WebMessageAsJson)
            If obj("type")?.ToString() = "prompt" Then
                txtInput.Text = obj("text")?.ToString()
                txtInput.SelectionStart = txtInput.TextLength
                txtInput.Focus()
                Return
            End If
            If obj("type")?.ToString() = "edit" Then
                Dim idx As Integer = -1
                Integer.TryParse(If(obj("index")?.ToString(), ""), idx)
                Dim txt = If(obj("text")?.ToString(), "")
                StartEdit(idx, txt)
                Return
            End If
            If obj("type")?.ToString() = "updates-now" Then
                OpenUpdatesWindow()
                Return
            End If
            If obj("type")?.ToString() = "mediamenu" Then
                _mediaMenuAt = DateTime.Now
                Return
            End If
            If obj("type")?.ToString() = "zipfiles" Then
                Dim zi As Integer = -1
                Integer.TryParse(If(obj("index")?.ToString(), ""), zi)
                SaveAnswerFiles(zi)
                Return
            End If
            If obj("type")?.ToString() = "exportmsg" Then
                Dim ei As Integer = -1
                Integer.TryParse(If(obj("index")?.ToString(), ""), ei)
                ExportAnswer(ei)
                Return
            End If
            If obj("type")?.ToString() = "deletemsg" Then
                Dim di As Integer = -1
                Integer.TryParse(If(obj("index")?.ToString(), ""), di)
                DeleteMessage(di)
                Return
            End If
            If obj("type")?.ToString() = "stopspeak" Then
                Voice.StopSpeaking()
                Return
            End If
            If obj("type")?.ToString() = "copy" Then
                Dim text = obj("text")?.ToString()
                If Not String.IsNullOrEmpty(text) Then
                    Try
                        Clipboard.SetText(text)
                    Catch
                        Thread.Sleep(50)
                        Try : Clipboard.SetText(text) : Catch : End Try
                    End Try
                    SetStatus("Copied to clipboard")
                End If
            End If
        Catch
        End Try
    End Sub

    Private Sub ShowEmptyState()
        If webChat.CoreWebView2 Is Nothing Then Return
        Dim enc = Function(s As String) System.Net.WebUtility.HtmlEncode(Localizer.T(s))
        Dim html As String
        If cmbModels.Items.Count = 0 Then
            If Settings.Backend = BackendKind.BuiltIn Then
                ' First start: three plain steps.
                Dim stepHtml = Function(n As Integer, t As String, d As String) $"<div class='step'><span class='n'>{n}</span><span class='t'>{enc(t)}</span><div class='d'>{enc(d)}</div></div>"
                html = "<div class='logo'>✦</div><h1>" & enc("Welcome to LocalMind") & "</h1>" &
                       "<div class='sub'>" & enc("Your private AI. Everything runs on this PC — nothing is sent to the internet.") & "</div>" &
                       "<div class='steps'>" &
                       stepHtml(1, "Get a model", "Open Models → Recommended models and press Download selected (or pick any model in Get models).") &
                       stepHtml(2, "Choose it", "When the download finishes, pick the model in the Model box at the top.") &
                       stepHtml(3, "Start chatting", "Type your message in the box below and press Ctrl+Enter.") &
                       "</div>"
            Else
                html = "<b>" & enc("No models found") & "</b>" & enc("Check the connection in Tools → Settings.")
            End If
        Else
            ' Ready: a few ideas to start with (click one to put it in the message box).
            Dim card = Function(t As String, d As String, p As String) $"<div class='card' data-p='{System.Net.WebUtility.HtmlEncode(Localizer.T(p))}' onclick='usePrompt(this)'><div class='t'>{enc(t)}</div><div class='d'>{enc(d)}</div></div>"
            Dim cards As New System.Text.StringBuilder()
            cards.Append(card("✍️ Write", "an email, a post, a story…", "Write a friendly email to "))
            cards.Append(card("💡 Explain", "anything, simply", "Explain in simple words: "))
            cards.Append(card("📄 Summarize", "a document — attach it first", "Summarize the attached document in 5 bullet points."))
            If Settings.EnableImages Then
                cards.Append(card("🖼 Make a picture", "just describe it", "Generate an image of "))
                cards.Append(card("🎬 Make a video", "a short clip from words or a photo", "Generate a video of "))
            End If
            If Settings.EnableAudio Then cards.Append(card("🎵 Make a song", "lyrics and music", "Make a song about "))
            html = "<div class='logo'>✦</div><h1>" & enc("How can I help?") & "</h1>" &
                   "<div class='sub'>" & enc("Model") & ": " & System.Net.WebUtility.HtmlEncode(If(cmbModels.SelectedItem?.ToString(), "")) & "</div>" &
                   "<div class='cards'>" & cards.ToString() & "</div>" &
                   "<div class='hint'>" & enc("Ctrl+Enter sends · paste or drop pictures and files to attach them") & "</div>"
        End If
        Js($"showEmpty({JsonConvert.SerializeObject(html)});")
    End Sub

    '════════════════════════════════════════════════════════════
    '  Sending / streaming
    '════════════════════════════════════════════════════════════
    Private Async Sub btnSend_Click(sender As Object, e As EventArgs) Handles btnSend.Click
        Await SendCurrentInputAsync()
    End Sub

    Private Async Function SendCurrentInputAsync() As Task
        If _isGenerating Then Return
        If cmbModels.SelectedIndex < 0 Then
            If Settings.Backend = BackendKind.BuiltIn Then
                If Localizer.Box(Me, "No model is downloaded yet. Open the Model Manager now?", "No model",
                                   MessageBoxButtons.YesNo, MessageBoxIcon.Question) = DialogResult.Yes Then OpenModelManager()
            Else
                Localizer.Box(Me, "Select a model first. Check that the server in Tools → Settings is reachable.")
            End If
            Return
        End If

        Dim text = txtInput.Text.Trim()
        If text.Length = 0 AndAlso _pendingAttachments.Count = 0 Then Return

        ' 📄 scanned documents still being read: wait for them (the answer needs their text)
        Dim reading = _pendingAttachments.Where(Function(a) a.Reading IsNot Nothing AndAlso Not a.Reading.IsCompleted).Select(Function(a) a.Reading).ToArray()
        If reading.Length > 0 Then
            btnSend.Enabled = False
            SetStatus("Reading the scanned pages first…")
            Try
                Await Task.WhenAll(reading)
            Catch
            Finally
                btnSend.Enabled = True
            End Try
        End If

        Dim userMsg As New ChatMessage With {.Role = "user", .Content = text}
        ' 🖼🖼 the pictures (or a ZIP / folder of them): kept as files too, so the same change can be made to each
        ' (and a background removed by the background model from the original picture)
        Dim pictureCount = _pendingAttachments.Where(Function(a) a.IsImage).Count()
        Dim archives = _pendingAttachments.Where(Function(a) a.PictureFiles IsNot Nothing).ToList()
        If pictureCount >= 1 OrElse archives.Count > 0 Then
            Try
                Dim keep As String = Nothing
                Dim used As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
                For Each a In _pendingAttachments
                    If a.PictureFiles IsNot Nothing Then
                        userMsg.PictureFiles.AddRange(a.PictureFiles)
                    ElseIf a.IsImage AndAlso File.Exists(a.Path) Then
                        If keep Is Nothing Then keep = BatchPictures.NewFolder()
                        Dim copy = Path.Combine(keep, BatchPictures.UniqueName(Path.GetFileName(a.Path), used))
                        File.Copy(a.Path, copy, True)
                        userMsg.PictureFiles.Add(copy)
                    ElseIf a.IsImage AndAlso Not String.IsNullOrEmpty(a.Base64) Then
                        ' (a pasted picture has no file: saved as one, so zoom, enlarge, background removal and the rest find it)
                        If keep Is Nothing Then keep = BatchPictures.NewFolder()
                        Dim saved = Path.Combine(keep, BatchPictures.UniqueName(Path.GetFileName(a.Path), used))
                        File.WriteAllBytes(saved, Convert.FromBase64String(a.Base64))
                        userMsg.PictureFiles.Add(saved)
                    End If
                Next
                userMsg.PicturesFromArchive = archives.Count > 0
            Catch ex As Exception
                Safety.Log(ex, "Keeping the attached pictures")
            End Try
        End If
        For Each a In _pendingAttachments
            If a.PictureFiles IsNot Nothing Then
                userMsg.Content &= vbCrLf & vbCrLf & a.Text
            ElseIf a.IsImage Then
                userMsg.Images.Add(a.Base64)
                If Not String.IsNullOrWhiteSpace(a.Text) Then
                    userMsg.Content &= vbCrLf & vbCrLf & "[Text read from the attached picture " & Path.GetFileName(a.Path) & "]" & vbCrLf &
                                       DocumentService.Trim(a.Text, DocumentService.MaxStoredChars) & vbCrLf & "[End of text]"
                End If
            ElseIf a.IsAudio Then
                userMsg.AudioFiles.Add(a.Path)
                userMsg.Content &= vbCrLf & vbCrLf & "[Attached voice recording: " & Path.GetFileName(a.Path).Substring(23) & "]"
            Else
                userMsg.Content &= vbCrLf & vbCrLf &
                    "[Attached document: " & Path.GetFileName(a.Path) & "]" & vbCrLf &
                    DocumentService.Trim(a.Text, DocumentService.MaxStoredChars) & vbCrLf & "[End of document]"
            End If
        Next

        _session.Messages.Add(userMsg)
        If _session.Messages.Count = 1 Then
            _session.Title = If(text.Length > 0, Truncate(text, 40), "File chat")
        End If
        _session.Model = cmbModels.SelectedItem?.ToString()
        _session.PersonaName = If(CurrentPersona IsNot Nothing, CurrentPersona.Name, "")
        _session.UpdatedAt = DateTime.Now

        Await Js($"appendUser({JsonConvert.SerializeObject(DisplayText(userMsg.Content))}, {ImagesJson(userMsg)}, {JsonConvert.SerializeObject(EditableText(userMsg.Content))})")

        txtInput.Clear()
        ClearAttachments()
        If AudioModeOn() <> "" AndAlso MusicVideoPlanFor(userMsg) Is Nothing Then
            ' (🎵 / 🗣 mode: straight to the music or voice model, no chat model)
            Await GenerateAudioDirectAsync(AudioModeOn(), text, userMsg)
        ElseIf _btnImage IsNot Nothing AndAlso _btnImage.Checked AndAlso BatchKindFor(userMsg, True) = BatchPictures.BatchKind.None AndAlso ZoomPlanFor(userMsg) Is Nothing AndAlso MusicVideoPlanFor(userMsg) Is Nothing Then
            Await GenerateImageAsync(text, userMsg)
        Else
            Await GenerateAsync()
        End If
    End Function

    Private Async Function GenerateAsync() As Task
        If _isGenerating Then Return

        _isGenerating = True
        Dim busyJs = Js("setBusy(true)")
        btnSend.Enabled = False
        btnStop.Enabled = True
        btnRegenerate.Enabled = False
        _cts = New CancellationTokenSource()

        SyncLock _liveTextLock
            _liveAssistantText.Clear()
        End SyncLock
        SyncLock _liveThinkingLock
            _liveThinkingText.Clear()
        End SyncLock
        _lastRenderedLength = 0
        _lastRenderedThinkingLength = 0
        _firstContentSeen = False
        _streamTokens = 0
        _streamStart = DateTime.Now
        lblTokens.Text = "0 tok/s"

        _madeMarkdown = ""
        MediaStudio.LastFailed = False : AudioStudio.LastFailed = False     ' (the red dot is for the last message only)
        _streamMsgId = "msg-" & Guid.NewGuid().ToString("N").Substring(0, 8)
        Await Js($"appendAssistantStart('{_streamMsgId}')")
        SetStatus("Thinking…")
        _flushTimer.Start()

        Dim persona = CurrentPersona
        Dim payload = AppCore.BuildPayload(_session, persona)
        Dim opts As New ChatRequestOptions With {
            .Model = _session.Model,
            .Temperature = If(persona IsNot Nothing, persona.Temperature, Settings.DefaultTemperature),
            .TopP = Settings.TopP,
            .MaxTokens = Settings.MaxTokens,
            .EnableThinking = btnThinking.Checked
        }

        Dim result As ChatResult = Nothing
        Dim assistantText As String = ""
        Dim sw = Stopwatch.StartNew()
        Dim backend = AppCore.Backend
        Dim ct = _cts.Token
        Dim sources As List(Of SourceRef) = Nothing

        Try
            ' 🖼🖼 several pictures and one change for each ("remove the background from all of them"): made picture by picture
            Dim lastUser = _session.Messages.LastOrDefault(Function(x) x.Role = "user")
            ' (✂ "remove the background" with no picture attached: of the last picture made in this chat)
            If lastUser IsNot Nothing AndAlso lastUser.PictureFiles.Count = 0 Then
                Dim made = BatchPictures.LastPicture(_session.Messages.Where(Function(x) x.Role = "assistant").Select(Function(x) x.Content), MediaStudio.OutputFolder)
                If made IsNot Nothing AndAlso BatchPictures.KindOf(BatchPictures.TypedText(lastUser.Content), 1, True) = BatchPictures.BatchKind.Cutout Then
                    lastUser.PictureFiles.Add(made)
                End If
            End If
            Dim batch = BatchKindFor(lastUser, _btnImage IsNot Nothing AndAlso _btnImage.Checked)
            ' 🔍 "zoom in on the moon": the real part of the photo, found by words, enlarged and cleaned
            ' 🎬🎵 "make a music video for this song": the story, the scenes on the beat, the clips under the song
            Dim musicVideo = MusicVideoPlanFor(lastUser)
            Dim zoom = If(musicVideo Is Nothing, ZoomPlanFor(lastUser), Nothing)
            _zoomDone = Nothing
            If musicVideo IsNot Nothing Then
                assistantText = Await RunMusicVideoAsync(musicVideo, ct)
            ElseIf zoom IsNot Nothing Then
                assistantText = Await RunZoomAsync(zoom, ct)
            ElseIf batch <> BatchPictures.BatchKind.None Then
                assistantText = Await RunBatchAsync(batch, lastUser, backend, ct)
            Else
                If _btnDocs.Checked OrElse _btnWeb.Checked Then
                    Dim msgId = _streamMsgId
                    sources = Await AppCore.AugmentAsync(payload, _btnDocs.Checked, _btnWeb.Checked,
                        Sub(t)
                            SetStatus(t)
                            Js($"setStatusText('{msgId}', {JsonConvert.SerializeObject(t)});")
                        End Sub, ct)
                End If
                ' 📄 a long document (a book) that doesn't fit in what the model reads at once: read in parts, answered from notes
                If DocumentDigest.EstimateTokens(String.Join(vbLf, payload.Select(Function(m) m.Content))) > 6000 Then
                    Dim digestId = _streamMsgId
                    Dim ctxTokens = Await ContextTokensAsync(ct)
                    Await DocumentDigest.FitAsync(payload, ctxTokens,
                        Function(sysText, userText) AskOnceAsync(backend, sysText, userText, ct),
                        Sub(t) Me.Post(Sub()
                                           SetStatus(t)
                                           Js($"setStatusText('{digestId}', {JsonConvert.SerializeObject(t)});")
                                       End Sub), ct,
                        If(Settings.Backend = BackendKind.BuiltIn, Function(t) AppCore.Engine.CountTokensAsync(t, ct), Nothing))
                End If
                ' Run off the UI thread: token callbacks only append to buffers; the timer renders.
                Dim streamOnce = Function(o As ChatRequestOptions) Task.Run(Function() backend.StreamChatAsync(payload, o,
                    Sub(token)
                        SyncLock _liveThinkingLock
                            _liveThinkingText.Append(token)
                        End SyncLock
                    End Sub,
                    Sub(token)
                        SyncLock _liveTextLock
                            _liveAssistantText.Append(token)
                        End SyncLock
                        Interlocked.Increment(_streamTokens)
                    End Sub, ct))
                ' The model may use tools by itself (draw, make a song, search the web) when the user asks for it.
                Dim madeId = _streamMsgId
                Dim answer = Await ChatAgent.AnswerAsync(streamOnce, payload, opts, Not _btnWeb.Checked, AddressOf ToolStatus,
                                                         Sub()
                                                             SyncLock _liveTextLock
                                                                 _liveAssistantText.Clear()
                                                             End SyncLock
                                                         End Sub, ct,
                                                         Sub(m)
                                                             _madeMarkdown = m
                                                             Me.Post(Sub() Js($"setMade('{madeId}', {JsonConvert.SerializeObject(MarkdownRenderer.ToHtml(m))});"))
                                                         End Sub, If(_inVoiceChat, Nothing, New Func(Of List(Of String), HashSet(Of String), Task(Of List(Of String)))(AddressOf AskStepsAsync)),
                                                         Function(sysT, usrT) AskOnceAsync(backend, sysT, usrT, ct))
                result = answer.Result
                If answer.Sources IsNot Nothing Then sources = answer.Sources
                assistantText = result.Content & answer.Markdown & AppCore.SourcesMarkdown(sources)
            End If
        Catch oce As OperationCanceledException
            SyncLock _liveTextLock
                assistantText = _liveAssistantText.ToString()
            End SyncLock
            assistantText &= _madeMarkdown & vbCrLf & vbCrLf & "_[stopped]_"
        Catch ex As Exception
            FailureLog.Write(payload?.LastOrDefault(Function(m) m.Role = "user")?.Content, "", ex)
            assistantText = If(_madeMarkdown = "", "", _madeMarkdown.Trim() & vbCrLf & vbCrLf) & "⚠ Error: " & ex.Message
        Finally
            sw.Stop()
            _flushTimer.Stop()
            _isGenerating = False
            If Settings.Backend = BackendKind.BuiltIn Then ShowEngineState(AppCore.Engine.State, AppCore.Engine.StateMessage)
            Dim busyOff = Js("setBusy(false)")
            btnSend.Enabled = True
            btnStop.Enabled = False
            btnRegenerate.Enabled = True
        End Try

        Dim thinkingText As String
        If result IsNot Nothing Then
            thinkingText = result.Thinking
        Else
            SyncLock _liveThinkingLock
                thinkingText = _liveThinkingText.ToString()
            End SyncLock
        End If

        Dim tokens = If(result IsNot Nothing AndAlso result.Tokens > 0, result.Tokens, _streamTokens)
        Dim tps = If(result IsNot Nothing AndAlso result.EngineTokensPerSecond > 0, result.EngineTokensPerSecond,
                     If(sw.Elapsed.TotalSeconds > 0, tokens / sw.Elapsed.TotalSeconds, 0))

        Dim msg As New ChatMessage With {
            .Role = "assistant", .Content = assistantText, .Thinking = thinkingText,
            .Model = _session.Model, .TokensPerSecond = Math.Round(tps, 1), .TotalSeconds = Math.Round(sw.Elapsed.TotalSeconds, 1)}
        If _zoomDone.HasValue Then
            msg.ZoomSource = _zoomDone.Value.Source
            msg.ZoomRequest = _zoomDone.Value.Request
            _zoomDone = Nothing
        End If

        Await Js(
            $"finalizeAssistant('{_streamMsgId}', {JsonConvert.SerializeObject(MarkdownRenderer.ToHtml(assistantText))}, " &
            $"{JsonConvert.SerializeObject(If(String.IsNullOrEmpty(thinkingText), "", MarkdownRenderer.ToHtml(thinkingText)))}, " &
            $"{JsonConvert.SerializeObject(MetaText(msg))});")

        _session.Messages.Add(msg)
        _session.UpdatedAt = DateTime.Now
        AppCore.History.Save(_session)
        RefreshChatList()

        lblTokens.Text = $"{tps:0.0} tok/s  ({tokens} tokens, {sw.Elapsed.TotalSeconds:0.0}s)"
        ' ⏱ the chat speed seen in real answers (Model Manager → Installed)
        If result IsNot Nothing AndAlso result.EngineTokensPerSecond > 0 AndAlso Not String.IsNullOrEmpty(_session.Model) Then
            JobTimes.Record("chat:" & _session.Model, result.EngineTokensPerSecond, If(result.PromptTokensPerSecond > 0, $"{result.PromptTokensPerSecond:0}", ""))
        End If
        SetStatus("Done")
    End Function

    ''' <summary>🪜 Shows the steps of a message that asks for several things; Nothing = cancelled.</summary>
    Private Function AskStepsAsync(plan As List(Of String), unsure As HashSet(Of String)) As Task(Of List(Of String))
        Dim tcs As New TaskCompletionSource(Of List(Of String))(TaskCreationOptions.RunContinuationsAsynchronously)
        Me.Post(Sub()
                    Try
                        Using f As New StepsForm(plan, unsure)
                            Dim r = f.ShowDialog(Me)
                            If f.DontAskAgain Then
                                Settings.ConfirmSteps = False
                                AppCore.SaveSettings()
                            End If
                            tcs.TrySetResult(If(r = DialogResult.OK, f.Chosen, Nothing))
                        End Using
                    Catch ex As Exception
                        tcs.TrySetResult(plan)   ' (the window couldn't show: run everything, as before)
                    End Try
                End Sub)
        Return tcs.Task
    End Function

    ''' <summary>How many tokens the chat model reads at once (for the built-in engine: loads the model to find out).</summary>
    Private Async Function ContextTokensAsync(ct As CancellationToken) As Task(Of Integer)
        Try
            If Settings.Backend = BackendKind.BuiltIn Then
                Dim m = AppCore.Library.FindByName(_session.Model)
                If m IsNot Nothing Then
                    Using lease = Await AppCore.Engine.AcquireAsync(m, ct)
                    End Using
                    If AppCore.Engine.LoadedContext > 0 Then Return AppCore.Engine.LoadedContext
                End If
            End If
        Catch ex As OperationCanceledException
            Throw
        Catch
        End Try
        Return If(Settings.AutoContext, Math.Max(8192, Settings.MinAutoContext), Math.Max(4096, Settings.ContextSize))
    End Function

    ''' <summary>One question to the chat model, answered in full (for reading a long document in parts).</summary>
    Private Async Function AskOnceAsync(backend As IChatBackend, systemText As String, userText As String, ct As CancellationToken) As Task(Of String)
        Dim msgs As New List(Of ChatMessage) From {
            New ChatMessage With {.Role = "system", .Content = systemText},
            New ChatMessage With {.Role = "user", .Content = userText}}
        Dim o As New ChatRequestOptions With {.Model = _session.Model, .Temperature = 0.3, .TopP = Settings.TopP, .MaxTokens = 1200, .EnableThinking = False}
        Dim r = Await Task.Run(Function() backend.StreamChatAsync(msgs, o, Sub(t) Return, Sub(t) Return, ct))
        Return If(r?.Content, "")
    End Function

    Private Sub FlushLiveRender(sender As Object, e As EventArgs)
        Dim contentSnapshot As String
        Dim thinkingSnapshot As String
        SyncLock _liveTextLock
            contentSnapshot = _liveAssistantText.ToString()
        End SyncLock
        SyncLock _liveThinkingLock
            thinkingSnapshot = _liveThinkingText.ToString()
        End SyncLock

        Dim secs = (DateTime.Now - _streamStart).TotalSeconds
        If secs > 0.15 AndAlso _streamTokens > 0 Then
            lblTokens.Text = $"{_streamTokens / secs:0.0} tok/s  ({_streamTokens} tokens)"
        End If

        ' Re-rendering markdown is O(length): render less often as the answer grows.
        Dim minInterval = Math.Min(600, 60 + Math.Max(contentSnapshot.Length, thinkingSnapshot.Length) \ 80)
        If (DateTime.Now - _lastRenderedAt).TotalMilliseconds < minInterval Then Return

        Dim contentChanged = contentSnapshot.Length > _lastRenderedLength
        Dim thinkingChanged = thinkingSnapshot.Length > _lastRenderedThinkingLength
        If Not contentChanged AndAlso Not thinkingChanged Then Return
        _lastRenderedAt = DateTime.Now

        If thinkingChanged Then
            _lastRenderedThinkingLength = thinkingSnapshot.Length
            Dim tHtml = MarkdownRenderer.ToHtml(MarkdownRenderer.BalanceFences(thinkingSnapshot))
            Js($"setThinkingHtml('{_streamMsgId}', {JsonConvert.SerializeObject(tHtml)});")
            SetStatus("Thinking…")
        End If

        If contentChanged Then
            _lastRenderedLength = contentSnapshot.Length
            Dim html = MarkdownRenderer.ToHtml(MarkdownRenderer.BalanceFences(contentSnapshot))
            Js($"setAssistantHtml('{_streamMsgId}', {JsonConvert.SerializeObject(html)});")
            If Not _firstContentSeen Then
                _firstContentSeen = True
                Js($"collapseThinking('{_streamMsgId}');")
                SetStatus("Writing…")
            End If
        End If
    End Sub

    Private Sub btnStop_Click(sender As Object, e As EventArgs) Handles btnStop.Click
        Try : _cts?.Cancel() : Catch : End Try
        SetStatus("Stopped")
    End Sub

    Private Async Sub btnRegenerate_Click(sender As Object, e As EventArgs) Handles btnRegenerate.Click
        If _isGenerating Then Return
        While _session.Messages.Count > 0 AndAlso _session.Messages.Last().Role = "assistant"
            _session.Messages.RemoveAt(_session.Messages.Count - 1)
        End While
        If _session.Messages.Count = 0 Then Return
        _session.Model = If(cmbModels.SelectedItem?.ToString(), _session.Model)
        Await RebuildChatDisplayAsync()
        Await GenerateAsync()
    End Sub

    ''' <summary>Rebuilds the whole conversation with a single script call.</summary>
    Private Async Function RebuildChatDisplayAsync() As Task
        If _session.Messages.Count = 0 Then
            ShowEmptyState()
            Return
        End If
        Dim items As New JArray()
        For Each m In _session.Messages
            If m.Role = "user" Then
                Dim o As New JObject From {{"role", "user"}, {"text", DisplayText(m.Content)}, {"edit", EditableText(m.Content)}}
                If m.Images IsNot Nothing AndAlso m.Images.Count > 0 Then
                    o("imgs") = New JArray(m.Images.Select(Function(i) ImageUtil.ToDataUrl(i)).ToArray())
                End If
                items.Add(o)
            ElseIf m.Role = "assistant" Then
                items.Add(New JObject From {
                    {"role", "assistant"},
                    {"html", MarkdownRenderer.ToHtml(m.Content)},
                    {"thinkingHtml", If(String.IsNullOrEmpty(m.Thinking), "", MarkdownRenderer.ToHtml(m.Thinking))},
                    {"meta", MetaText(m)}})
            End If
        Next
        Await Js("loadAll(" & items.ToString(Formatting.None) & ");")
    End Function

    Private Shared Function MetaText(m As ChatMessage) As String
        Dim parts As New List(Of String)
        If Not String.IsNullOrEmpty(m.Model) Then parts.Add(m.Model)
        If m.TokensPerSecond > 0 Then parts.Add($"{m.TokensPerSecond:0.0} tok/s")
        If m.TotalSeconds > 0 Then parts.Add("⏱ " & JobTimes.FormatSeconds(m.TotalSeconds))
        Return String.Join("  ·  ", parts)
    End Function

    Private Shared ReadOnly DocBlock As New Regex("\[Attached document: (.+?)\][\s\S]*?\[End of document\]", RegexOptions.Compiled)
    ' 🖼🖼 "[Attached ZIP photos.zip: 24 pictures]" → "📦 photos.zip · 24 pictures"
    Private Shared ReadOnly PicturesBlock As New Regex("\[Attached (?:ZIP|folder) (.+?): (\d+) pictures(?: \(\d+ other files left out\))?\]", RegexOptions.Compiled)
    Private Shared ReadOnly PictureTextBlock As New Regex("\[Text read from the attached picture [^\]]*\][\s\S]*?\[End of text\]", RegexOptions.Compiled)

    ''' <summary>Shows "📎 file.pdf" instead of the full document text inside the user bubble.</summary>
    Private Shared Function DisplayText(content As String) As String
        If String.IsNullOrEmpty(content) Then Return ""
        ' (the text read from an attached photo isn't shown: the photo itself is)
        Dim shown = PicturesBlock.Replace(content, Function(m) $"📦 {m.Groups(1).Value} · {m.Groups(2).Value} {Localizer.T("pictures")}")
        Return PictureTextBlock.Replace(DocBlock.Replace(shown, "📎 $1"), "").Trim()
    End Function

    Private Const AttachMark As String = vbCrLf & vbCrLf & "[Attached "

    ''' <summary>The part of a user message the user typed (attachment blocks cut off).</summary>
    Friend Shared Function EditableText(content As String) As String
        If String.IsNullOrEmpty(content) Then Return ""
        If content.StartsWith("[Attached ", StringComparison.Ordinal) Then Return ""
        Dim i = content.IndexOf(AttachMark, StringComparison.Ordinal)
        Return If(i < 0, content, content.Substring(0, i))
    End Function

    ''' <summary>The attachment blocks after the typed text ("" when there are none).</summary>
    Friend Shared Function AttachmentPart(content As String) As String
        If String.IsNullOrEmpty(content) Then Return ""
        If content.StartsWith("[Attached ", StringComparison.Ordinal) Then Return vbCrLf & vbCrLf & content
        Dim i = content.IndexOf(AttachMark, StringComparison.Ordinal)
        Return If(i < 0, "", content.Substring(i))
    End Function

    ''' <summary>Edit a sent message: replace its text, drop everything after it and answer again.</summary>
    Private Async Sub StartEdit(userIndex As Integer, newText As String)
        Dim failed = False
        Try
            Await EditAndResendAsync(userIndex, newText)
        Catch ex As Exception
            Safety.Log(ex, "edit message")
            SetStatus("⚠ " & ex.Message)
            failed = True
        End Try
        If failed Then Await RebuildChatDisplayAsync()
    End Sub

    Private Async Function EditAndResendAsync(userIndex As Integer, newText As String) As Task
        If _isGenerating Then
            SetStatus("Wait for the answer to finish (or press Stop), then edit.")
            Await RebuildChatDisplayAsync()
            Return
        End If
        If _session Is Nothing Then Return
        Dim n = -1, pos = -1
        For k = 0 To _session.Messages.Count - 1
            If _session.Messages(k).Role = "user" Then
                n += 1
                If n = userIndex Then pos = k : Exit For
            End If
        Next
        If pos < 0 Then
            SetStatus("That message could not be found — it was not changed.")
            Await RebuildChatDisplayAsync()
            Return
        End If
        Dim msg = _session.Messages(pos)
        newText = If(newText, "").TrimEnd()
        Dim rest = AttachmentPart(msg.Content)
        If newText.Length = 0 AndAlso rest.Length = 0 AndAlso (msg.Images Is Nothing OrElse msg.Images.Count = 0) Then Return
        msg.Content = If(newText.Length = 0, rest.TrimStart(), newText & rest)
        If _session.Messages.Count > pos + 1 Then _session.Messages.RemoveRange(pos + 1, _session.Messages.Count - pos - 1)
        If pos = 0 AndAlso newText.Length > 0 Then _session.Title = Truncate(newText, 40)
        _session.Model = If(cmbModels.SelectedItem?.ToString(), _session.Model)
        _session.UpdatedAt = DateTime.Now
        AppCore.History.Save(_session)
        Await RebuildChatDisplayAsync()
        If AudioModeOn() <> "" AndAlso newText.Length > 0 Then
            Await GenerateAudioDirectAsync(AudioModeOn(), newText, msg)
        ElseIf _btnImage IsNot Nothing AndAlso _btnImage.Checked AndAlso newText.Length > 0 Then
            Await GenerateImageAsync(newText, msg)
        Else
            Await GenerateAsync()
        End If
    End Function

    Private Shared Function ImagesJson(m As ChatMessage) As String
        If m.Images Is Nothing OrElse m.Images.Count = 0 Then Return "null"
        Return JsonConvert.SerializeObject(m.Images.Select(Function(i) ImageUtil.ToDataUrl(i)).ToList())
    End Function

    Private Sub btnClear_Click(sender As Object, e As EventArgs) Handles btnClear.Click
        txtInput.Clear()
        ClearAttachments()
    End Sub

    '════════════════════════════════════════════════════════════
    '  Input: keys, paste, drag & drop
    '════════════════════════════════════════════════════════════
    Private Async Sub txtInput_KeyDown(sender As Object, e As KeyEventArgs) Handles txtInput.KeyDown
        If MentionKeyDown(e) Then Return
        If e.Control AndAlso e.KeyCode = Keys.Enter Then
            e.SuppressKeyPress = True
            Await SendCurrentInputAsync()
        ElseIf e.KeyCode = Keys.Escape AndAlso _isGenerating Then
            e.SuppressKeyPress = True
            btnStop.PerformClick()
        ElseIf (e.Control AndAlso e.KeyCode = Keys.V) OrElse (e.Shift AndAlso e.KeyCode = Keys.Insert) Then
            ' Paste images/files as attachments instead of embedding them in the text box.
            Try
                If Clipboard.ContainsImage() Then
                    e.SuppressKeyPress = True
                    Using img = Clipboard.GetImage()
                        ' (kept whole as a file too: zoom and enlarging use the full picture, the chat model a smaller copy)
                        Dim pasted = $"pasted-{DateTime.Now:HHmmss}.png"
                        Try
                            Dim full = Path.Combine(BatchPictures.NewFolder(), pasted)
                            img.Save(full, Drawing.Imaging.ImageFormat.Png)
                            pasted = full
                        Catch
                        End Try
                        AddAttachment(New AttachmentItem With {
                            .Path = pasted, .IsImage = True,
                            .Base64 = DocumentService.ImageToBase64(img)})
                    End Using
                    SetStatus("Image pasted as attachment")
                ElseIf Clipboard.ContainsFileDropList() Then
                    e.SuppressKeyPress = True
                    AttachFiles(Clipboard.GetFileDropList().Cast(Of String)().ToArray())
                ElseIf Clipboard.ContainsText() Then
                    ' Plain-text paste (drop formatting from web pages / Word).
                    e.SuppressKeyPress = True
                    txtInput.SelectedText = Clipboard.GetText()
                End If
            Catch
            End Try
        End If
    End Sub

    Private Sub Files_DragEnter(sender As Object, e As DragEventArgs)
        If e.Data.GetDataPresent(DataFormats.FileDrop) Then e.Effect = DragDropEffects.Copy
    End Sub

    Private Sub Files_DragDrop(sender As Object, e As DragEventArgs)
        Dim files = TryCast(e.Data.GetData(DataFormats.FileDrop), String())
        If files Is Nothing OrElse files.Length = 0 Then Return
        ' Dropping .gguf files imports models instead of attaching them.
        Dim ggufs = files.Where(Function(f) f.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase)).ToArray()
        If ggufs.Length > 0 Then
            If Localizer.Box(Me, $"Add {ggufs.Length} GGUF model file(s) to your models folder (copy)?", "Import models",
                               MessageBoxButtons.YesNo, MessageBoxIcon.Question) = DialogResult.Yes Then
                Dim target = Path.Combine(AppCore.Library.Folder, "imported")
                Directory.CreateDirectory(target)
                For Each f In ggufs
                    Try
                        File.Copy(f, Path.Combine(target, Path.GetFileName(f)), True)
                    Catch ex As Exception
                        Localizer.Box(Me, ex.Message, "Import", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                    End Try
                Next
                AppCore.Library.Refresh()
            End If
            files = files.Except(ggufs).ToArray()
        End If
        If files.Length > 0 Then AttachFiles(files)
    End Sub

    '════════════════════════════════════════════════════════════
    '  Chat list & search
    '════════════════════════════════════════════════════════════
    Private Sub RefreshChatList()
        Dim selectedId = If(_session?.Id, "")
        lstChats.BeginUpdate()
        lstChats.Items.Clear()
        Dim folder = CurrentFolderFilter()
        For Each s In AppCore.History.ListAll()
            If folder IsNot Nothing AndAlso Not String.Equals(If(s.Folder, ""), folder, StringComparison.OrdinalIgnoreCase) Then Continue For
            Dim i = lstChats.Items.Add(New ChatListItem(s))
            ' Re-selecting the open chat is a no-op in lstChats_SelectedIndexChanged.
            If s.Id = selectedId Then lstChats.SelectedIndex = i
        Next
        lstChats.EndUpdate()
    End Sub

    Private Async Sub lstChats_SelectedIndexChanged(sender As Object, e As EventArgs) Handles lstChats.SelectedIndexChanged
        Dim item = TryCast(lstChats.SelectedItem, ChatListItem)
        If item Is Nothing OrElse _isGenerating Then Return
        If _session IsNot Nothing AndAlso item.Session.Id = _session.Id Then Return
        _session = AppCore.History.Load(item.Session.Id)
        If _session Is Nothing Then _session = item.Session
        ' Switch to the model this chat used, if it is available.
        If Not String.IsNullOrEmpty(_session.Model) AndAlso cmbModels.Items.Contains(_session.Model) Then
            cmbModels.SelectedItem = _session.Model
        End If
        Await RebuildChatDisplayAsync()
    End Sub

    Private Sub txtSearch_TextChanged(sender As Object, e As EventArgs) Handles txtSearch.TextChanged
        If Not _webReady Then Return
        Dim q = txtSearch.Text.Trim()
        If String.IsNullOrEmpty(q) OrElse q = SearchPlaceholder Then
            RefreshChatList()
            Return
        End If
        lstChats.BeginUpdate()
        lstChats.Items.Clear()
        For Each hit In AppCore.History.Search(q)
            lstChats.Items.Add(New ChatListItem(hit.Item1, hit.Item2))
        Next
        lstChats.EndUpdate()
    End Sub

    Private Sub txtSearch_GotFocus(sender As Object, e As EventArgs) Handles txtSearch.GotFocus
        ' (the box shows its placeholder by itself)
    End Sub

    Private Sub txtSearch_LostFocus(sender As Object, e As EventArgs) Handles txtSearch.LostFocus
        ' (the box shows its placeholder by itself)
    End Sub

    '════════════════════════════════════════════════════════════
    '  New / Save / Export / Import
    '════════════════════════════════════════════════════════════
    Private Sub btnNewChat_Click(sender As Object, e As EventArgs) Handles btnNewChat.Click, miNewChat.Click
        If _isGenerating Then Return
        AppCore.History.Save(_session)
        _session = New ChatSession() With {.Folder = CurrentFolderFilter()}
        txtInput.Clear()
        ClearAttachments()
        RefreshChatList()
        ShowEmptyState()
        txtInput.Focus()
        SetStatus("New chat")
    End Sub

    Private Sub miSave_Click(sender As Object, e As EventArgs) Handles miSave.Click
        If _session.Messages.Count = 0 Then Return
        AppCore.History.Save(_session)
        RefreshChatList()
        SetStatus("Saved")
    End Sub

    Private Sub miExport_Click(sender As Object, e As EventArgs) Handles miExport.Click
        If _session Is Nothing OrElse _session.Messages.Count = 0 Then
            Localizer.Box("Nothing to export yet — send a message first.")
            Return
        End If
        Using dlg As New SaveFileDialog()
            dlg.Title = "Export chat"
            dlg.Filter = "Markdown chat (*.md)|*.md|All files (*.*)|*.*"
            dlg.DefaultExt = "md"
            dlg.AddExtension = True
            dlg.FileName = SafeFileName(If(_session.Title, "chat")) & ".md"
            If dlg.ShowDialog() <> DialogResult.OK Then Return
            Try
                ChatFileIO.ExportToFile(_session, dlg.FileName)
                SetStatus("Exported → " & Path.GetFileName(dlg.FileName))
            Catch ex As Exception
                Localizer.Box("Export failed:" & vbCrLf & ex.Message, "Export", MessageBoxButtons.OK, MessageBoxIcon.Error)
            End Try
        End Using
    End Sub

    Private Async Sub miImport_Click(sender As Object, e As EventArgs) Handles miImport.Click
        If _isGenerating Then
            Localizer.Box("Wait for the current response to finish or press Stop first.")
            Return
        End If
        Using dlg As New OpenFileDialog()
            dlg.Title = "Import chat"
            dlg.Filter = "Markdown chat (*.md)|*.md|Markdown (*.markdown)|*.markdown|Text (*.txt)|*.txt|All files (*.*)|*.*"
            If dlg.ShowDialog() <> DialogResult.OK Then Return
            Try
                If _session IsNot Nothing AndAlso _session.Messages.Count > 0 Then AppCore.History.Save(_session)
                Dim imported = ChatFileIO.ImportFromFile(dlg.FileName)
                If imported.Messages.Count = 0 Then
                    Localizer.Box("The file did not contain any messages.", "Import", MessageBoxButtons.OK, MessageBoxIcon.Information)
                    Return
                End If
                AppCore.History.Save(imported)
                _session = imported
                RefreshChatList()
                Await RebuildChatDisplayAsync()
                SetStatus($"Imported {imported.Messages.Count} messages from {Path.GetFileName(dlg.FileName)}")
            Catch ex As Exception
                Localizer.Box("Import failed:" & vbCrLf & ex.Message, "Import", MessageBoxButtons.OK, MessageBoxIcon.Error)
            End Try
        End Using
    End Sub

    '════════════════════════════════════════════════════════════
    '  Delete / rename chat, clear history
    '════════════════════════════════════════════════════════════
    Private Sub BuildChatContextMenu()
        _chatContextMenu = New ContextMenuStrip() With {.BackColor = Color.FromArgb(45, 45, 48), .ForeColor = Color.FromArgb(220, 220, 220)}
        _miRenameChat = New ToolStripMenuItem("Rename…")
        AddHandler _miRenameChat.Click, AddressOf RenameSelectedChat
        _miDeleteChat = New ToolStripMenuItem("Delete this chat")
        AddHandler _miDeleteChat.Click, AddressOf DeleteSelectedChat
        Dim miClearAll As New ToolStripMenuItem("Clear all history…")
        AddHandler miClearAll.Click, AddressOf ClearAllHistory

        Dim miMove As New ToolStripMenuItem("Move to folder")
        _chatContextMenu.Items.Add(_miRenameChat)
        _chatContextMenu.Items.Add(miMove)
        _chatContextMenu.Items.Add(_miDeleteChat)
        AddHandler _chatContextMenu.Opening, Sub() BuildMoveMenu(miMove)
        _chatContextMenu.Items.Add(New ToolStripSeparator())
        _chatContextMenu.Items.Add(miClearAll)
        lstChats.ContextMenuStrip = _chatContextMenu
        AddHandler _chatContextMenu.Opening, Sub(s, e)
                                                 Dim has = lstChats.SelectedItem IsNot Nothing
                                                 _miDeleteChat.Enabled = has
                                                 _miRenameChat.Enabled = has
                                             End Sub
        ' Right-click selects the item under the mouse.
        AddHandler lstChats.MouseDown, Sub(s, e)
                                           If e.Button = MouseButtons.Right Then
                                               Dim i = lstChats.IndexFromPoint(e.Location)
                                               If i >= 0 Then lstChats.SelectedIndex = i
                                           End If
                                       End Sub
        AddHandler lstChats.KeyDown, Sub(s, e)
                                         If e.KeyCode = Keys.Delete Then DeleteSelectedChat(Nothing, EventArgs.Empty)
                                         If e.KeyCode = Keys.F2 Then RenameSelectedChat(Nothing, EventArgs.Empty)
                                     End Sub
    End Sub

    Private Sub BuildFileMenuExtras()
        Dim idx = menuFile.DropDownItems.IndexOf(miExit)
        If idx < 0 Then Return
        Dim miClear As New ToolStripMenuItem("Clear All History…")
        AddHandler miClear.Click, AddressOf ClearAllHistory
        menuFile.DropDownItems.Insert(idx, New ToolStripSeparator())
        menuFile.DropDownItems.Insert(idx + 1, miClear)
        Dim miBackup As New ToolStripMenuItem(Localizer.T("Back up everything (with API keys)…"))
        AddHandler miBackup.Click, Sub() BackupEverything()
        Dim miRestore As New ToolStripMenuItem(Localizer.T("Restore from backup…"))
        AddHandler miRestore.Click, Sub() RestoreBackup()
        menuFile.DropDownItems.Insert(idx, New ToolStripSeparator())
        menuFile.DropDownItems.Insert(idx + 1, miBackup)
        menuFile.DropDownItems.Insert(idx + 2, miRestore)
        ' 📤📥 the models, LoRAs and profiles (with their download links) as a small file: to set up another PC the same way
        Dim miExportSetup As New ToolStripMenuItem(Localizer.T("📤 Export my setup (models, LoRAs, profiles)…"))
        AddHandler miExportSetup.Click, Sub() SetupForm.ExportSetup(Me)
        Dim miImportSetup As New ToolStripMenuItem(Localizer.T("📥 Import a setup…"))
        AddHandler miImportSetup.Click, Sub() SetupForm.ImportSetup(Me)
        menuFile.DropDownItems.Insert(idx + 3, miExportSetup)
        menuFile.DropDownItems.Insert(idx + 4, miImportSetup)
    End Sub

    Private Sub RenameSelectedChat(sender As Object, e As EventArgs)
        Dim item = TryCast(lstChats.SelectedItem, ChatListItem)
        If item Is Nothing Then Return
        Dim name = Microsoft.VisualBasic.Interaction.InputBox("New name for this chat:", "Rename chat", item.Session.Title)
        If String.IsNullOrWhiteSpace(name) Then Return
        item.Session.Title = name.Trim()
        AppCore.History.Save(item.Session)
        RefreshChatList()
    End Sub

    Private Sub DeleteSelectedChat(sender As Object, e As EventArgs)
        Dim item = TryCast(lstChats.SelectedItem, ChatListItem)
        If item Is Nothing Then Return
        If Localizer.Box("Delete this conversation?" & vbCrLf & vbCrLf & item.Session.Title,
                           "Confirm Delete", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) <> DialogResult.Yes Then Return
        AppCore.History.Delete(item.Session.Id)
        If _session IsNot Nothing AndAlso _session.Id = item.Session.Id Then
            _session = New ChatSession()
            txtInput.Clear()
            ClearAttachments()
            ShowEmptyState()
        End If
        RefreshChatList()
        SetStatus("Chat deleted")
    End Sub

    Private Sub ClearAllHistory(sender As Object, e As EventArgs)
        Dim all = AppCore.History.ListAll()
        If all.Count = 0 Then
            Localizer.Box("No saved conversations to delete.")
            Return
        End If
        If Localizer.Box($"Delete ALL {all.Count} saved conversations?" & vbCrLf & vbCrLf & "This cannot be undone.",
                           "Confirm", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) <> DialogResult.Yes Then Return
        For Each s In all
            AppCore.History.Delete(s.Id)
        Next
        _session = New ChatSession()
        txtInput.Clear()
        ClearAttachments()
        RefreshChatList()
        ShowEmptyState()
        SetStatus($"Deleted {all.Count} chats")
    End Sub

    '════════════════════════════════════════════════════════════
    '  Attachments
    '════════════════════════════════════════════════════════════
    Private Sub btnAttachDoc_Click(sender As Object, e As EventArgs) Handles btnAttachDoc.Click
        Using dlg As New OpenFileDialog()
            dlg.Filter = "Documents|*.txt;*.md;*.pdf;*.csv;*.json;*.xml;*.log;*.vb;*.cs;*.py;*.js|Sound (voice to copy)|*.mp3;*.wav;*.m4a;*.ogg;*.opus;*.flac;*.aac;*.wma|All files|*.*"
            dlg.Multiselect = True
            If dlg.ShowDialog() <> DialogResult.OK Then Return
            AttachFiles(dlg.FileNames)
        End Using
    End Sub

    Private Sub btnAttachImage_Click(sender As Object, e As EventArgs) Handles btnAttachImage.Click
        Using dlg As New OpenFileDialog()
            ' (a ZIP of pictures too: the same change can then be made to each)
            dlg.Filter = ImageTools.DialogFilter(Localizer.T("Pictures or a ZIP of pictures")).Replace("|*.*|*.*", ";*.zip|*.*|*.*")
            dlg.Multiselect = True
            If dlg.ShowDialog() <> DialogResult.OK Then Return
            AttachFiles(dlg.FileNames)
        End Using
    End Sub

    Private Sub btnAttachAny_Click(sender As Object, e As EventArgs) Handles btnAttachAny.Click
        Using dlg As New OpenFileDialog()
            dlg.Title = "Attach any file"
            dlg.Filter = "All files (*.*)|*.*"
            dlg.Multiselect = True
            If dlg.ShowDialog() <> DialogResult.OK Then Return
            AttachFiles(dlg.FileNames)
        End Using
    End Sub

    Private Sub AttachFiles(paths As String())
        Dim added = 0
        Dim skipped As New List(Of String)
        For Each f In paths
            Try
                ' 🖼🖼 a ZIP or a folder with pictures: its pictures (the same change can then be made to each)
                If Directory.Exists(f) OrElse BatchPictures.ZipHasPictures(f) Then
                    If Directory.Exists(f) AndAlso Not BatchPictures.FolderHasPictures(f) Then Continue For
                    SetStatus("Reading the pictures…")
                    Dim got = BatchPictures.CopyPictures(f, BatchPictures.NewFolder())
                    If got.Files.Count = 0 Then
                        skipped.Add(Path.GetFileName(f.TrimEnd("\"c)) & " (" & Localizer.T("no pictures in it") & ")")
                        Continue For
                    End If
                    Dim note = $"[Attached {If(Directory.Exists(f), "folder", "ZIP")} {Path.GetFileName(f.TrimEnd("\"c))}: {got.Files.Count} pictures" &
                               If(got.Skipped > 0, $" ({got.Skipped} other files left out)", "") & "]"
                    AddAttachment(New AttachmentItem With {.Path = f.TrimEnd("\"c), .IsImage = False, .PictureFiles = got.Files, .Text = note})
                    added += 1
                    Continue For
                End If
                If ChatAgent.IsAudioFile(f) Then
                    ' a voice recording (to copy the voice), kept with the conversation
                    AddAttachment(New AttachmentItem With {.Path = ChatAgent.KeepChatAudio(f), .IsAudio = True})
                    added += 1
                    Continue For
                End If
                Dim content = DocumentService.ExtractAnyFile(f)
                Select Case content.Kind
                    Case ContentKind.Image
                        Dim pic As New AttachmentItem With {.Path = f, .IsImage = True, .Base64 = content.Base64}
                        AddAttachment(pic)
                        ' 📄 a photo of a page, and a chat model that can't see pictures: the text in it is read instead
                        Dim sel = AppCore.Library.FindByName(cmbModels.SelectedItem?.ToString())
                        ' (not for many pictures at once: those are usually to be changed, not read)
                        If sel IsNot Nothing AndAlso Not sel.IsVision AndAlso ScanReader.IsAvailable() AndAlso
                           _pendingAttachments.Where(Function(a) a.IsImage).Count() <= 2 Then pic.Reading = ReadPictureTextAsync(pic)
                    Case ContentKind.Text
                        If content.NeedsOcr Then
                            ' 📄 a scanned PDF: its pages are read with Windows text recognition, in the background
                            Dim scan As New AttachmentItem With {.Path = f, .IsImage = False, .Text = ""}
                            AddAttachment(scan)
                            If ScanReader.IsAvailable() Then
                                scan.Reading = ReadScanAsync(scan)
                            Else
                                scan.Text = "[This PDF is scanned (pictures of pages), and Windows text recognition is not available on this PC, so its text could not be read.]"
                            End If
                        Else
                            AddAttachment(New AttachmentItem With {.Path = f, .IsImage = False, .Text = content.Text})
                        End If
                    Case ContentKind.Binary
                        AddAttachment(New AttachmentItem With {.Path = f, .IsImage = False, .Text = content.Description})
                End Select
                added += 1
            Catch ex As Exception
                skipped.Add(Path.GetFileName(f) & " (" & ex.Message & ")")
            End Try
        Next
        If added > 0 Then SetStatus($"Attached {added} file(s)")
        If skipped.Count > 0 Then
            Localizer.Box("Could not attach:" & vbCrLf & String.Join(vbCrLf, skipped), "Attach", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End If
        Dim selected = AppCore.Library.FindByName(cmbModels.SelectedItem?.ToString())
        If Settings.Backend = BackendKind.BuiltIn AndAlso selected IsNot Nothing AndAlso Not selected.IsVision AndAlso
           _pendingAttachments.Any(Function(a) a.IsImage) Then
            SetStatus("Note: the selected model has no vision support — pick a 👁 model to read images")
        End If
    End Sub

    ''' <summary>The chip of an attachment shows what is going on ("reading page 3/12…").</summary>
    Private Sub ShowChipNote(item As AttachmentItem, note As String)
        If item.Chip Is Nothing OrElse item.Chip.IsDisposed Then Return
        item.Chip.Text = "  " & If(item.IsImage, "🖼 ", "📄 ") & Path.GetFileName(item.Path) & If(String.IsNullOrEmpty(note), "", "  · " & note) & "  ✕  "
    End Sub

    Private Async Function ReadScanAsync(item As AttachmentItem) As Task
        Try
            ShowChipNote(item, Localizer.T("reading the scan…"))
            Dim text = Await ScanReader.ReadPdfAsync(item.Path,
                Sub(i, n) Me.Post(Sub() ShowChipNote(item, String.Format(Localizer.T("reading page {0}/{1}…"), i, n))), CancellationToken.None)
            item.Text = If(String.IsNullOrWhiteSpace(text),
                           "[This PDF is scanned (pictures of pages) and no text could be read from them.]",
                           "[Text read from the scanned pages]" & vbCrLf & text)
            ShowChipNote(item, Localizer.T("scan read ✔"))
        Catch ex As Exception
            FailureLog.Write("(reading a scanned PDF) " & Path.GetFileName(item.Path), "", ex)
            item.Text = "[This PDF is scanned and its text could not be read: " & ex.Message & "]"
            ShowChipNote(item, "⚠")
        End Try
    End Function

    Private Async Function ReadPictureTextAsync(item As AttachmentItem) As Task
        Try
            ShowChipNote(item, Localizer.T("reading the text…"))
            Dim text = Await ScanReader.ReadImageAsync(item.Path, CancellationToken.None)
            ' (a photo without real text: nothing is added)
            item.Text = If(text.Count(Function(c) Char.IsLetter(c)) >= 40, text, "")
            ShowChipNote(item, If(item.Text = "", "", Localizer.T("text read ✔")))
        Catch ex As Exception
            FailureLog.Write("(reading the text in a picture) " & Path.GetFileName(item.Path), "", ex)
            ShowChipNote(item, "")
        End Try
    End Function

    Private Sub AddAttachment(item As AttachmentItem)
        Dim chip As New Label() With {
            .Text = "  " & If(item.PictureFiles IsNot Nothing, "📦 ", If(item.IsImage, "🖼 ", If(item.IsAudio, "🎙 ", "📄 "))) &
                    If(item.IsAudio, Path.GetFileName(item.Path).Substring(23), Path.GetFileName(item.Path)) &
                    If(item.PictureFiles IsNot Nothing, $" · {item.PictureFiles.Count} {Localizer.T("pictures")}", "") & "  ✕  ",
            .AutoSize = True, .Padding = New Padding(6, 4, 6, 4), .Margin = New Padding(2),
            .BackColor = Theme.CControl, .ForeColor = Theme.CText,
            .Font = New Font("Segoe UI", 8.5!), .Cursor = Cursors.Hand
        }
        AddHandler chip.Click, Sub()
                                   flpAttachments.Controls.Remove(chip)
                                   _pendingAttachments.Remove(item)
                                   If _pendingAttachments.Count = 0 Then flpAttachments.Height = 0
                               End Sub
        item.Chip = chip
        _pendingAttachments.Add(item)
        flpAttachments.Controls.Add(chip)
        flpAttachments.Height = 34
    End Sub

    Private Sub ClearAttachments()
        _pendingAttachments.Clear()
        flpAttachments.Controls.Clear()
        flpAttachments.Height = 0
    End Sub

    '════════════════════════════════════════════════════════════
    '  Menus: models, settings, LAN
    '════════════════════════════════════════════════════════════
    Private Sub OpenModelManager()
        Using f As New ModelManagerForm()
            If f.ShowDialog(Me) = DialogResult.OK AndAlso Not String.IsNullOrEmpty(f.ModelToUse) Then
                Settings.LastModel = f.ModelToUse
                AppCore.SaveSettings()
            End If
        End Using
        _modelsDirty = True
    End Sub

    Private Sub miModelManager_Click(sender As Object, e As EventArgs) Handles miModelManager.Click, btnGetModels.Click
        If Settings.Backend <> BackendKind.BuiltIn Then
            If Localizer.Box(Me, "Downloaded models are used by the built-in engine, but you are using " &
                               AppCore.Backend.DisplayName & "." & vbCrLf & vbCrLf & "Switch to the built-in engine?",
                               "Model Manager", MessageBoxButtons.YesNo, MessageBoxIcon.Question) = DialogResult.Yes Then
                Settings.Backend = BackendKind.BuiltIn
                AppCore.SaveSettings()
                AppCore.ResetBackend()
                PrepareEngineInBackground()
            End If
        End If
        OpenModelManager()
    End Sub

    Private Sub miOpenModels_Click(sender As Object, e As EventArgs) Handles miOpenModels.Click
        ModelManagerForm.OpenFolder(AppCore.Library.Folder)
    End Sub

    Private Async Sub miUnload_Click(sender As Object, e As EventArgs) Handles miUnload.Click
        Await AppCore.Engine.StopAsync()
        SetStatus("Model unloaded — VRAM freed")
    End Sub

    Private Async Sub miSettings_Click(sender As Object, e As EventArgs) Handles miSettings.Click
        Using f As New SettingsForm()
            If f.ShowDialog(Me) <> DialogResult.OK Then Return
        End Using
        RegisterQuickAskHotkey()
        ApplyFeatures()
        _isFirstConnectionCheck = True
        Await RefreshModelsKeepSelectionAsync()
        Await CheckConnectionNowAsync()
        PrepareEngineInBackground()
    End Sub

    Private Sub OpenCompare()
        Dim models = cmbModels.Items.Cast(Of Object)().Select(Function(o) o.ToString()).ToList()
        If models.Count < 2 Then
            Localizer.Box(Me, "Download at least two models to compare them.", "Compare models")
            Return
        End If
        Dim f As New CompareForm(models)
        f.Show(Me)
    End Sub

    Private Sub miEngineLog_Click(sender As Object, e As EventArgs) Handles miEngineLog.Click
        Dim f As New EngineLogForm()
        f.Show(Me)
    End Sub

    Private Sub miLan_Click(sender As Object, e As EventArgs) Handles miLan.Click, btnLan.Click
        Using f As New LanForm()
            f.ShowDialog(Me)
        End Using
    End Sub

    Private Async Function StartLanAsync() As Task
        Try
            If AppCore.Lan Is Nothing Then AppCore.Lan = New LanServer()
            Await AppCore.Lan.StartAsync(Settings.LanPort)
            SetStatus("Sharing on network: " & String.Join("  ", LanServer.LocalUrls(Settings.LanPort).Take(1)))
        Catch ex As Exception
            SetStatus("LAN sharing could not start: " & ex.Message)
        End Try
    End Function

    '════════════════════════════════════════════════════════════
    '  Misc
    '════════════════════════════════════════════════════════════
    Private Sub miExit_Click(sender As Object, e As EventArgs) Handles miExit.Click
        Close()
    End Sub

    Private Sub miTips_Click(sender As Object, e As EventArgs) Handles miTips.Click
        Localizer.Box(Me,
            "Ctrl+Enter  send" & vbCrLf &
            "Esc  stop the answer" & vbCrLf &
            "Ctrl+V  paste text, screenshots or copied files" & vbCrLf &
            "Drag files onto the window to attach them (.gguf files are imported as models)" & vbCrLf &
            "Ctrl+M  Model Manager     Ctrl+,  Settings" & vbCrLf &
            "F2 / Del on a chat  rename / delete" & vbCrLf & vbCrLf &
            "Speed tips:" & vbCrLf &
            "• Green models in the Model Manager run fully on the GPU (fastest)." & vbCrLf &
            "• MoE models (⚡) stay fast even when bigger than your VRAM." & vbCrLf &
            "• Settings → KV cache q8_0 lets you use a longer context with less VRAM." & vbCrLf &
            "• Tools → Share on network lets your phone use this PC's GPU.",
            "Tips & shortcuts", MessageBoxButtons.OK, MessageBoxIcon.Information)
    End Sub

    Private Sub miAbout_Click(sender As Object, e As EventArgs) Handles miAbout.Click
        Using f As New AboutForm()
            f.ShowDialog(Me)
        End Using
    End Sub

    Private Sub SetStatus(text As String)
        If IsDisposed Then Return
        If InvokeRequired Then
            Try
                Me.Post(Sub() SetStatus(text))
            Catch
            End Try
            Return
        End If
        ' (the bottom-left corner shows only what is loaded; the last message stays in its tooltip)
        lblStatus.ToolTipText = Localizer.T(text)
    End Sub

    Private _dot As ToolStripStatusLabel
    Private _blink As Boolean

    ''' <summary>
    ''' The bottom-left corner: which kind of model is loaded right now, with a dot: green when loaded, red when the
    ''' last load or job failed, green and grey blinking while loading, grey when nothing is loaded.
    ''' </summary>
    Private Sub ShowLoadedMode()
        If _dot Is Nothing Then
            _dot = New ToolStripStatusLabel("●") With {.Margin = New Padding(6, 3, 0, 2), .Font = New Font(statusStrip.Font.FontFamily, 11.0!, FontStyle.Bold)}
            statusStrip.Items.Insert(statusStrip.Items.IndexOf(lblStatus), _dot)
            lblStatus.TextAlign = ContentAlignment.MiddleLeft
        End If
        Dim t As String
        Dim kind As Integer        ' 0 nothing, 1 loaded, 2 loading, 3 failed
        If MediaStudio.IsBusy Then
            t = If(MediaStudio.CurrentIsVideo, "Video model", "Picture model")
            kind = If(MediaStudio.IsLoading, 2, 1)
        ElseIf AudioStudio.IsBusy Then
            t = If(AudioStudio.CurrentIsMusic, "Music model", "Voice model")
            kind = If(AudioStudio.IsLoading, 2, 1)
        ElseIf MediaStudio.LastFailed OrElse AudioStudio.LastFailed Then
            t = "Failed" : kind = 3
        ElseIf Settings.Backend <> BackendKind.BuiltIn Then
            t = "LLM (server)" : kind = If(_lastOnlineState, 1, 3)
        Else
            Select Case AppCore.Engine.State
                Case EngineState.Ready : t = "LLM" : kind = 1
                Case EngineState.Loading, EngineState.Installing : t = "LLM" : kind = 2
                Case EngineState.Error : t = "LLM failed to load" : kind = 3
                Case Else : t = "No model loaded" : kind = 0
            End Select
        End If
        _blink = Not _blink
        Dim c As Color
        Select Case kind
            Case 1 : c = Color.FromArgb(34, 197, 94)
            Case 2 : c = If(_blink, Color.FromArgb(34, 197, 94), Color.Gray)
            Case 3 : c = Color.FromArgb(239, 68, 68)
            Case Else : c = Color.Gray
        End Select
        If _dot.ForeColor <> c Then _dot.ForeColor = c
        t = Localizer.T(t)
        If lblStatus.Text <> t Then lblStatus.Text = t
        ' 🧠 the chat view gives memory back while a picture, video or song is made, and while the window is minimized
        Try
            Dim low = MediaStudio.IsBusy OrElse AudioStudio.IsBusy OrElse WindowState = FormWindowState.Minimized
            Dim want = If(low, Microsoft.Web.WebView2.Core.CoreWebView2MemoryUsageTargetLevel.Low, Microsoft.Web.WebView2.Core.CoreWebView2MemoryUsageTargetLevel.Normal)
            If webChat.CoreWebView2 IsNot Nothing AndAlso webChat.CoreWebView2.MemoryUsageTargetLevel <> want Then webChat.CoreWebView2.MemoryUsageTargetLevel = want
        Catch
        End Try
    End Sub

    Private Shared Function FirstLine(s As String) As String
        If s Is Nothing Then Return ""
        Dim i = s.IndexOfAny({ChrW(13), ChrW(10)})
        Return If(i > 0, s.Substring(0, i), s)
    End Function

    Private Shared Function Truncate(s As String, n As Integer) As String
        If s.Length <= n Then Return s
        Return s.Substring(0, n) & "…"
    End Function

    Private Shared Function SafeFileName(s As String) As String
        For Each c In Path.GetInvalidFileNameChars()
            s = s.Replace(c, "_")
        Next
        Return s
    End Function

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If HandleCloseToTray(e) Then Return
        If AppCore.Downloads.ActiveCount > 0 AndAlso e.CloseReason = CloseReason.UserClosing Then
            If Localizer.Box(Me, "Downloads are still running. They will resume next time you open the app." & vbCrLf & vbCrLf &
                               "Close anyway?", "Downloads running", MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then
                e.Cancel = True
                Return
            End If
        End If
        ' the slow part of closing runs with a small progress window (the app looked frozen before)
        If Not _closingDone AndAlso e.CloseReason = CloseReason.UserClosing Then
            e.Cancel = True
            CloseWithProgress()
            Return
        End If
        Try
            If _session IsNot Nothing AndAlso _session.Messages.Count > 0 Then AppCore.History.Save(_session)
            _cts?.Cancel()
            _flushTimer?.Stop()
            _connTimer?.Stop()
            _statusTimer?.Stop()
        Catch
        End Try
        MyBase.OnFormClosing(e)
    End Sub

    Private _closingDone As Boolean
    Private _closing As Boolean

    ''' <summary>
    ''' Closing used to freeze the window while models and jobs stopped. Now the window hides, a small "Closing…" window
    ''' shows each step, the slow parts run in the background, and the app closes when they are done.
    ''' </summary>
    Private Async Sub CloseWithProgress()
        If _closing Then Return
        _closing = True
        Dim f As New ClosingForm()
        f.Show()
        Hide()
        Dim stepAt = 0
        Dim total = 7
        Dim say = Sub(t As String)
                      stepAt += 1
                      f.Step(t, stepAt * 100 \ (total + 1))
                  End Sub
        Try
            say("Saving the chat…")
            Try
                If _session IsNot Nothing AndAlso _session.Messages.Count > 0 Then AppCore.History.Save(_session)
                AppCore.SaveSettings()
            Catch
            End Try
            say("Stopping the answer in progress…")
            _cts?.Cancel()
            _flushTimer?.Stop() : _connTimer?.Stop() : _statusTimer?.Stop()
            say("Stopping picture, video and sound jobs…")
            Await Task.Run(Sub()
                               Try : MediaStudio.Cancel() : Catch : End Try
                               Try : AudioStudio.Cancel() : Catch : End Try
                               Try : Voice.StopSpeaking() : Catch : End Try
                           End Sub)
            say("Pausing downloads (they resume next time)…")
            Await Task.Run(Sub()
                               Try
                                   For Each j In AppCore.Downloads.Jobs()
                                       j.Cts?.Cancel()
                                   Next
                               Catch
                               End Try
                           End Sub)
            say("Closing the phone connection…")
            Await Task.Run(Sub()
                               Try : AppCore.Lan?.StopAsync().Wait(3000) : Catch : End Try
                           End Sub)
            say("Unloading the chat model…")
            Await Task.Run(Sub()
                               Try : AppCore.Engine.StopAsync().Wait(5000) : Catch : End Try
                               Try : Knowledge.StopEmbedder() : Catch : End Try
                           End Sub)
            say("Done")
        Catch
        End Try
        _closingDone = True
        _reallyExit = True
        Close()
        f.Close()
    End Sub

    Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
        DisposeTray()
        AppCore.Shutdown()
        MyBase.OnFormClosed(e)
    End Sub

    Private Class ChatListItem
        Public Property Session As ChatSession
        Public Property Snippet As String

        Public Sub New(s As ChatSession, Optional snippet As String = Nothing)
            Me.Session = s
            Me.Snippet = snippet
        End Sub

        Public Overrides Function ToString() As String
            If Not String.IsNullOrEmpty(Snippet) Then
                Return "🔍 " & If(Session.Title, "Untitled") & " — " & Snippet
            End If
            Return If(Session.Title, "Untitled") & "  ·  " & Session.UpdatedAt.ToString("MMM d, HH:mm")
        End Function
    End Class
End Class
