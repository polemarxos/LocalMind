# Changelog

## 2.37.4

### Fixed
- **Noise in voice clips.** Raising quiet clips to normal loudness also raised the voice model's own hiss. New voices
  and one-voice-many-tones clips now get noise reduction (and the rumble under 70 Hz removed) before the volume is
  raised.

### Changed
- **VoxCPM2 now uses its full-precision model** (BF16, 2.9 GB instead of the 1.6 GB Q8): a cleaner voice. It is
  downloaded once when VoxCPM2 is next used; the old Q8 file can be deleted from Models\Audio.

## 2.37.3

### Fixed
- **One voice, many tones came out quiet and breathy.** The shared voice was made from the first part's own words,
  so a sad opening made it sad and soft, and every part copied that. It is now made from a neutral sentence at normal
  volume, so the voice stays clear and steady and each part's tone comes only from its [cue].
- **Voice clips were very quiet** (about −40 LUFS). New voices and one-voice-many-tones clips are now brought to normal
  speech loudness (−16 LUFS); quiet parts like whispers stay quieter than the rest.

## 2.37.2

### Fixed
- **Recommended models still showed Fish Audio S2 Pro.** The setups LocalMind downloads from GitHub were older than
  the ones built in, so VoxCPM2 (and the SeedVR2 enlarger from 2.30.2) never showed. They are now the same, the
  newer of the two is always used, and a test keeps them the same.

## 2.37.1

### Fixed
- **Voice mode had the same microphone icon as the talk buttons.** It now has a speaker icon 🔊.

## 2.37.0

### Added
- **🎵 Music mode and 🗣 Voice mode** next to 🖼 Picture mode. The message goes straight to the music or voice
  model, with no chat model in between (faster, nothing rewritten, the chat model never has to load).
  - 🎵 The first line is the style, the lines after it the lyrics (or "style: … lyrics: …"); no lyrics makes an
    instrumental. A recording attached sings the lyrics.
  - 🗣 The message is spoken exactly as written, [cues] included. "@Name" first uses a saved voice, a recording
    attached is copied, otherwise a new voice is made ([woman], [old man]… choose who speaks).
  - One mode at a time; a mode whose model is not downloaded offers the Model Manager.


## 2.36.0

### Added
- **[ list in the chat box.** Typing "[" opens a list of speech cues, like "@" does for characters: 🧑 who speaks
  ([woman], [man], [old man], [girl], [deep male voice]…), 🎭 tones ([whisper], [sad], [angry], [laughing]…) and
  ⏸ breaks ([pause], [sigh]…). Typing narrows it (in English or Greek), Enter or a click writes the cue.
- **Choose who speaks.** A cue like [woman] or [old man] at the start makes the new voice a woman or an old man
  (with VoxCPM2); "say in a woman's voice: …" or "πες με γυναικεία φωνή: …" does the same. With a recording or a
  saved voice (also in the @ list), that voice is used instead.


## 2.35.0

### Changed
- **VoxCPM2 is the recommended voice model** in the 8, 12 and 16 GB setups (instead of Fish Audio S2 Pro). It copies
  voices, makes new ones, speaks Greek, and keeps one voice while [cues] change its tone. It fits in 8 GB.
- **Greek texts get one voice with many tones too** (VoxCPM2), as English already did.

### Fixed
- **VoxCPM2 no longer reads [cues] aloud.** A text like "[whisper] Hello" now reaches it as "(whisper)Hello", the
  style form it understands; [pause] is left out.


## 2.34.0

### Added
- **🎭 One voice, many tones.** A text whose [cues] change the tone in the middle ("[sad] … [whisper] … [deep,
  firm voice] …") is now spoken part by part in ONE voice with VoxCPM2: a calm new voice is made first (or your
  saved voice is used), every part copies it with its cues as the style, and [pause] becomes a short silence.
  Fish S2 Pro follows only the first cue of a text, and a copied voice there cancels the cues, so it could not do
  both. Needs VoxCPM2 (⬇ Get models → Voice); without it the text is read by S2 Pro as before, with a tip. Greek
  text stays on the voice models that speak Greek.


## 2.33.2

### Changed
- **Shorter ways to make speech.** A message that starts with "say:", "say this:", "read this:", "πες:", "πες αυτό:"
  or "διάβασε αυτό:" (or "say this" with the words on the next line) is now spoken aloud as a voice clip — no
  recording needed. Questions like "can you say why…" still get a normal answer.


## 2.33.1

### Fixed
- **Fish S2 Pro kept one tone and ignored the [cues].** A story with [sad], [whisper], [low voice]… was made in short
  pieces, and every piece after the first copied the first piece's voice — its mood included. S2 Pro now makes the
  whole text in one go (up to about 1,400 letters), so each cue changes the tone where it stands and the voice stays
  the same. Longer texts are still split, and the voice they copy no longer carries the cues as spoken words.


## 2.33.0

### Added
- **🗣 Speech without a voice sample.** "say in a new voice: …", "read this aloud: …", "a voice clip saying …",
  "πες με φωνή: …", "διάβασε φωναχτά: …" now make a voice clip with Fish Audio S2 Pro (or your other voice model)
  without asking for a recording. The new voice is kept as "Last new voice", or under a name ("… and save the voice
  as Anna"), so later messages can use it again.

### Fixed
- **One voice from start to end.** With no saved voice, Fish S2 Pro made up a new voice for every sentence, so a clip
  or a reply read aloud changed voice halfway. Now one seed is used for the whole text and the sentences after the
  first copy the first sentence's voice.
- **"Voice clip" no longer starts a video.**


## 2.32.0

### Added
- **🎤 Music videos with lip sync.** Write that the hero sings ("make a music video for this song, she sings it",
  "φτιάξε μουσικό βίντεο, να τραγουδάει") and attach a picture of the singer: with a MiniMax H3 reference (Ref2VA)
  model and its merges, the singer's lips move with the song's words.
  - The singing voice is first taken out of the song (Kim Vocal 2, 67 MB, downloaded the first time, runs on the
    processor), so the lips follow the singer and not the drums.
  - The story marks the sung scenes (close or medium shots, never more than two in a row); in "story first" you can
    tick or untick them in the new 🎤 column.
  - Each sung scene is made at its full length (2–15 s) with its part of the voice as `<Audio 1>`, so nothing is
    slowed or played back; the song itself is still what you hear.
  - Sung scenes take about three times longer to make than the others.


## 2.31.2

### Fixed
- **Music videos stopped long before the song ended.** MiniMax H3 clips carry their own sound, which runs longer than
  their 2.3 s of picture, so each clip was taken as long enough for its scene and not stretched: a 4:43 song got
  1:33 of video and then a black screen. A clip's length is now counted from its frames, each scene is checked after
  it is made and fitted again if short, and the finished video is held on its last picture if it is still shorter
  than the song.

### Changed
- **Music videos from one photo: more variety.** A photo of a person now gives only the hero's look (face, hair,
  clothes); the story is asked to take them to different places and moments that fit the song, and to keep some
  scenes without them, instead of repeating the photo's background in every scene.

## 2.31.1

### Changed
- **Music videos with MiniMax H3 (Ref2VA and its merges): your pictures go straight into the clips.** The person in
  your photo is put into each of her scenes as a reference (same face and clothes), and the other scenes are made from
  words, with no picture model at all: faster, and the faces stay the same.
- **"She sings and dances" is shown.** The story used to keep everybody from singing; now what you ask for is in
  several scenes (singing-like movement, not lip-sync).

- **Music videos are made faster: first every scene's picture, then every clip.** Switching between the picture and the
  video model for each scene loaded both from the disk again every time.
- **The time estimate learns your PC's real speed** from the last music video.

## 2.31.0

### Added
- **🎬🎵 Music videos from a song.** Attach a song (or use one LocalMind made) and write "make a music video for this
  song" / "φτιάξε μουσικό βίντεο για αυτό το τραγούδι", with pictures if you like. LocalMind listens to it (tempo,
  beats, loud and quiet parts, the words), the chat model writes a short story about it in scenes that change on the
  beat, your pictures give its heroes and places, every scene is a picture made into a clip, and the clips are cut
  to the music under the whole song. At the start you choose: made automatically, or the story shown first (every
  scene can be changed). "with lyrics" writes the words in the picture, "vertical" makes it upright for phones.

## 2.30.4

### Fixed
- **Pasted pictures (Ctrl+V) work with zoom, enlarging and background removal.** They had no file, so the request
  went to the picture edit model instead ("zoom into the selected area" changed the picture). They are now kept as a
  file, at full size.
- **"Zoom the selected area" opens the area window** so you mark it yourself ("selected area", "the area I select",
  "επιλεγμένη περιοχή", "η περιοχή που θα διαλέξω").

## 2.30.3

### Fixed
- **"Enhance image and enlarge to 12 MP" goes over the picture with AI first.** With "enhance", "improve", "fix",
  "more detail", "βελτίωσε", "καθάρισε"… the picture edit model (Qwen Image Edit) adds detail first, then 4x-Nomos8kSC
  and SeedVR2 enlarge it. "Upscale image" alone only enlarges.
- **SeedVR2 runs show in the diagnostics** (last picture job), like the other engine jobs.

## 2.30.2

### Changed
- **Recommended models: SeedVR2 instead of Real-ESRGAN 4×.** The 16 GB and 12 GB sets have SeedVR2 7B Sharp, the 8 GB
  set SeedVR2 3B, each with 4x-Nomos8kSC: the models that enlarge pictures (chat and Library → Enlarge 4×). The
  updated set is offered at the next start. Real-ESRGAN stays in "All models" for videos.

## 2.30.1

### Fixed
- **"Upscale / enlarge this photo" enlarges the whole picture** with 4x-Nomos8kSC and SeedVR2 instead of going to
  the zoom. 4× by default (at most 16 MP), or "2x", "4x", "20 MP" as asked. "Zoom in on…" and a named part
  ("μεγέθυνε το φεγγάρι") stay a zoom.

## 2.30.0

### Removed
- **The separate photo restoration.** "Fix my photo" and similar requests go to the picture edit model again
  (Qwen-Image Edit 2511), which restores photos better. The files it downloaded are in the `Restore` folder
  inside the models folder and can be deleted.

### Changed
- **ONNX Runtime is part of LocalMind again** (background removal, depth, faces): nothing is downloaded for it.
- **SeedVR2 stays** for enlarging pictures ("10 MP", Library → Enlarge 4×).

## 2.29.0

### Added
- **🩹 Restoring old photos (removed in 2.30.0).** "Fix my photo", "διόρθωσε την παλιά φωτογραφία", "χρωμάτισέ την": PastTint's
  restoration is now part of LocalMind. Scratches and tears are filled, tones corrected, faces repaired and
  black-and-white or faded photos coloured. "2x" / "4x" enlarges too, "keep it black and white" leaves the colours
  out. Works for one photo, many photos or a ZIP; the restored photo keeps its camera data.
- **🔍 SeedVR2 for enlarging pictures.** A "10 MP" picture and Library → Enlarge now use 4x-Nomos8kSC and then
  SeedVR2 at the final size (7B Sharp from 11 GB of graphics memory, 3B below), for real, sharp detail instead of
  Real-ESRGAN. Videos still use Real-ESRGAN.

### Changed
- **ONNX Runtime with DirectML.** Background removal, depth, faces and restoration use ONNX Runtime 1.24.4 with
  DirectML, downloaded the first time one of them is used.

### Fixed
- **Library buttons show "&" correctly** ("✨ Sharper & smoother" showed an underscore).
- **Restored and enlarged pictures show what made them** in the Library.

### Removed
- **Unused code** (old update check, unused helpers and imports): no change in what LocalMind does.

## 2.28.1

### Changed
- **Every zoom uses maximum detail.** The picture edit model draws fine detail into the zoomed part first, then
  4x-Nomos8kSC enlarges and cleans it. Before, only "with maximum detail" did this, and a plain zoom of a far-away
  subject looked smeared instead of sharper.

## 2.28.0

### Added
- **🔍 Zoom by words.** Attach a photo and write what to zoom in on, in Greek or English ("ζούμαρε το φεγγάρι",
  "zoom in on the man in the black jacket"). Qwen2.5-VL finds it (the files the picture edit model already uses), the
  real part of the photo is cut out with a margin, enlarged and cleaned with 4x-Nomos8kSC (twice for small parts, at
  most 4096 pixels), and faces are repaired with CodeFormer. The answer shows the photo with the area marked next to
  the zoom. "8x" / "2x" sets the zoom; "with maximum detail" adds a pass with the picture edit model.
- **Area window.** When the vision model doesn't find it, or you write "I'll show you" / "θα σου δείξω", a window
  opens where you drag a frame around what to zoom with the mouse. "Show me first" / "δείξε μου πρώτα" shows the
  area it found, to keep or change. "No, the left one" / "όχι, τον αριστερό" corrects the last zoom.

### Changed
- **Faster start.** The start screen only checks for a new LocalMind. The AI engines are checked after the window
  opens and every 6 hours: a notice in the chat offers **Update now** (and a 🔄 button at the top stays until they are
  installed). The model list is refreshed in the background.

## 2.27.1

### Fixed
- **"Remove the background" always uses the background model (BiRefNet)**, never the picture edit model: also for one
  attached picture, for a picture made earlier in the chat ("now remove the background"), and with typing slips
  like "backround", "backgound" or "bg". It gives a see-through PNG and keeps the picture itself unchanged.

## 2.27.0

### Added
- **Many pictures at once.** Attach several pictures, a ZIP of pictures or a folder, and ask for one change for all of
  them ("remove the background from all of them", "βγάλε το φόντο από όλες", "make them black and white"). Each
  picture is done in turn, with a progress line and the time left. The results show side by side in the answer as
  they come, each with small save buttons, and **📦 Save all as ZIP** saves them together, named after their pictures.
  A picture that fails is listed and the others go on; Stop keeps what is done.
- **Better background removal.** The full BiRefNet model (1024) is used on PCs with 16 GB of RAM or more: cleaner hair
  and edges, and small things next to the subject are no longer kept. When there isn't enough free memory, the chat
  model is unloaded first; otherwise the small model (512) does it. It also works from the Library's ✂ button.

### Fixed
- Phone photos stored sideways are turned upright before their background is removed or they are changed.

## 2.26.93

### Added
- **Installer**: `LocalMind-x64-Setup-2.26.93.exe` puts LocalMind in its own folder (only for you, no administrator needed; you can pick another drive for the models), with a Start menu entry and an uninstaller that asks before deleting your models, chats and pictures. The zip is still there; both update themselves.

### Changed
- Updates download `LocalMind-win-x64.zip` by its exact name, so the installer in the same release is never taken for the app.

## 2.26.92

### Fixed
- **Save image as… still opened a second save window** (when the picture was saved to Downloads). A right-click on a
  picture, video or sound in the chat is now noticed by LocalMind, and a save started from that menu goes only where
  the first window says.

## 2.26.91

### Fixed
- **Save image as… still opened two save windows.** When the chat view has already asked where to save, the file is
  now saved there and LocalMind doesn't ask again; the menu item replacement also covers every "Save … as" entry.

## 2.26.90

### Fixed
- **Right-click → Save image as… opened two save windows.** The chat view asked for a place by itself, then LocalMind
  asked again. On pictures, videos and sounds in the chat, the menu item now opens only LocalMind's save window
  (with its formats).

## 2.26.89

### Fixed
- **"A 10 MP picture" came out at 4 MP (1984×1984).** Pictures are made at up to 4 MP — beyond what the models were
  trained for they come out broken and slow — and a bigger size asked for (up to 64 MP) is now reached by enlarging
  the result: with the AI upscaler (Real-ESRGAN) when it is installed, then scaled to the exact size. The answer
  says how it was made ("Made at 1984×1984 and enlarged with Real-ESRGAN 4× to 3168×3168 (10 MP)").

## 2.26.88

### Changed
- **Screenshots in the README.** The chat window and the Model Manager.

## 2.26.87

### Fixed
- **Black videos with LoRAs and "Reduce system RAM usage".** With the model's weights read from the disk
  (--params-backend disk), the engine now and then made black videos when LoRAs were used. When a job uses LoRAs,
  the weights now wait in RAM instead (as with the setting off), which works; jobs without LoRAs still read them from
  the disk.

## 2.26.86

### Fixed
- **Chat view memory counted for all apps.** Diagnostics and the memory lines counted every WebView2 process on the
  PC (Widgets, Teams, Outlook…) as LocalMind's chat view; only the ones LocalMind started are counted now.
- **Low-RAM mode for the chat only when RAM is short.** Automatic low-RAM mode stays on for pictures and video on
  16 GB cards (it stops video generation from stalling), but for the chat it now turns on only on PCs with less than
  24 GB of RAM — with enough RAM the chat keeps its conversation memory at full precision. Settings and Diagnostics
  show both ("pictures & video on, chat off").
- **Diagnostics shows recent problems.** Failures from the last 2 days and program errors from the last 7 days; older
  ones (usually fixed already) are counted, not listed.

## 2.26.85

### Removed
- **Reading answers aloud.** The 🔊 Read button under answers and Tools → Read answers aloud are gone. The voice
  settings stay, for voice chat answers.

### Fixed
- **Crash after closing voice chat.** A reply that arrived after the voice chat window was closed could close
  LocalMind.

## 2.26.84

### Fixed
- **Save files (ZIP): no more file1.txt with "dotnet run".** Commands to type (a few lines in a shell block or a
  block without a language, like "dotnet run" or "pip install …") are left out, and when an answer names its files,
  blocks without a name (examples, commands) are no longer added as file1, file2….

## 2.26.83

### Fixed
- **Song progress for YuE2.** The engine reports "frames generated: 4167" with no total, so the progress stayed at
  2%. LocalMind now remembers how many frames the last song of the same length had with that model and shows
  "Composing… 4167 / ~4305 frames" with the percentage from it; for the very first song the time estimate is used,
  and a song length you ask for gives the total right away.

## 2.26.82

### New
- **📦 Save files (ZIP).** Under every answer with code there is a "Save files (ZIP)" button: all its code blocks
  are saved as files in one ZIP, named by the path written before each one ("`src/main.py`", "**index.html**",
  "```js title=app.js") with their folders, else file1.py, file2.js… by language. When you ask for an app, a
  program, a website or a script, the AI is told to write every file complete, each in its own block with its path.

## 2.26.81

### Fixed
- **Composing stuck at 2% until the song was done.** The engine redraws its progress counter on one line, which
  LocalMind only received when the song had finished. Its output is now read as it comes, counter redraws included,
  and progress bars count too. When an engine prints no counter at all, the progress is estimated from how long that
  model took for a song of the same length last time ("Composing… about 3 min left").

### Changed
- **12 GB setup, version 2.** Chat with Huihui Qwen3.8 27B abliterated (instead of Qwen3.8 9B heretic), and models
  that don't fully fit the graphics card are offered too.

## 2.26.80

### Fixed
- **Song progress: time jumping back, percentage jumping around.** The time shown while composing rounded the
  minutes (1:29 → 2:30 → 2:00); it now counts up steadily. A song is made in stages, each with its own counter: the
  stage is now shown ("Composing (stage 2)… 300/1500 frames") and the percentage never goes back down.
- **Deprecated engine option.** Newer picture & video engines are given "--attn-type off,diffusion=flash" instead
  of the deprecated "--diffusion-fa"; an older engine (after going back to it) still gets the option it knows.

## 2.26.79

### New
- **↩ Previous engine version, by hand.** In the Updates window, the chat engine (llama.cpp — it also makes songs
  and speech) and the picture & video engine get a "↩ previous version" link when the version before the current
  one worked on this PC. It puts that version back, for a new one that works but is worse (slower songs, different
  results); the new version isn't installed again, the next newer one is.
- **Last song/voice job in Diagnostics.** Model, song length, how long it took, the engine version and settings,
  and the engine's last lines — to see why a song suddenly takes much longer.

## 2.26.78

### Changed
- **LoRAs on 8-bit MiniMax H3 video models again.** The engine bug that turned these videos black with any LoRA is
  fixed in stable-diffusion.cpp master-1236, so LocalMind no longer leaves the LoRAs out for INT8 / ConvRot H3 models.

## 2.26.77

### New
- **Start screen with every update.** LocalMind no longer opens before it has checked and installed its updates. The
  start screen lists LocalMind, Chat, Pictures & video, Speech, FFmpeg, the model list and the interface, each with
  what it is doing and its own progress bar ("Downloading sd master-1239… 45% · 54 MB of 120 MB · 8.1 MB/s · 8 s
  left"), and a bar for the whole start. Without an internet connection the checks are skipped and LocalMind opens
  at once. When an engine was updated, the Updates window with what changed opens once LocalMind is open. The
  "Show the loading screen at start" setting is gone (it is always shown).
- **Edits keep the picture's shape, and its size when asked.** An edited picture comes out in the shape of the one
  edited (no longer squeezed into a square). Say "keep the same resolution" (or "original size", "ίδια ανάλυση")
  and it comes out at exactly the original size; very large photos are made at about 2.4 MP and then scaled to it.
- **16 GB setup, version 8.** Edits with Qwen-Image Edit 2511 and the Qwen_Snofs LoRA (instead of Noct Q V4), and
  the recommended MiniMax H3 LoRAs (Motion Combat Reasoning, Motion Repair V2, SuperHuman) are downloaded and put on
  the video profile at strength 1. Civitai mature content is off by default.

## 2.26.76

### Changed
- **Updates are always on.** The update choices in Settings (check at start, install by themselves, keep the engines
  up to date, stay on working engine versions) are gone: LocalMind, its AI engines and the model list always check
  and update by themselves at every start and every 6 hours. A new engine that fails is still replaced by the version
  that worked.

## 2.26.75

### Changed
- **Updates while LocalMind stays open.** The automatic update round ran only once, shortly after LocalMind started;
  left open (or in the tray) for days, a new engine waited for the next start. It now also runs every 6 hours, when
  the AI is idle.

## 2.26.74

### Fixed
- **"v1.9.2 is out" for whisper.cpp when v1.9.6 is installed.** An older release is no longer shown as a newer one,
  and for the engines LocalMind builds itself (pictures & video, speech) any release of the project counts, not only
  ones with a Windows download.
- **Model list count** shows all saved models (it showed only the chat models that fit the list's filter), and a
  refresh that Hugging Face only partly answered no longer replaces a much longer saved list.

## 2.26.73

### Changed
- **Connection problems said plainly in the Updates window.** "An attempt was made to access a socket in a way
  forbidden by its access permissions" now reads "Blocked by a firewall — allow LocalMind.exe to connect to the
  internet"; no internet and servers that don't answer are said the same way.

## 2.26.72

### Fixed
- **"v1.1.1 is out" for llama.cpp.** The newest version is now looked for among the project's releases of the same
  kind as the one installed (llama.cpp's b-numbers) that have a Windows build, not whatever GitHub marks as latest.
- **Model list: 0 models.** Asking Hugging Face for thousands of models at every Check for updates got refused, and
  the list was then counted as empty. The list is now asked for at most every 6 hours; when Hugging Face is busy the
  saved list is kept ("kept the saved list of 10060 models").
- **Dates in the Updates window** follow LocalMind's language (no Greek month names in English).

## 2.26.71

### Fixed
- **"GitHub API rate limit" / "403 (rate limit exceeded)" in Check for updates.** Without an account GitHub allows
  60 questions an hour, and every check — at every start too — used several. Now each answer is kept: asked again
  within 2 minutes it is used as it is, and after that GitHub is asked only "has it changed?", which doesn't count
  towards the limit. If the limit is reached anyway, the last answer is used; only when there is none the line shows
  ⏳ with the time it will be checked again, instead of a failure.

## 2.26.70

### New
- **When each engine came out, and when a newer one is out.** In the Updates window every engine line shows when its
  version was released ("released today", "3 days ago"). When the project has put out a newer version that isn't
  installed yet, the line is marked ● and says so ("master-1240 is out (today) — its CUDA 13 build follows within a
  day").
- **Update history.** Updates window → History lists every update LocalMind installed (itself and each engine,
  including the ones installed at start) with its date and the old → new version. Kept in Data\Logs\updates.log.

### Changed
- **New CUDA 13 engines within a day.** The CUDA 13 build of stable-diffusion.cpp and whisper.cpp is now checked
  every day instead of every Monday, and built only when the project has a version not built yet.

## 2.26.69

### Changed
- **README updated.** Profiles by name and several pictures/videos per message, the 📝 Prompt button, video seeds,
  `@` suggestions and character voices, recommended LoRAs, the Updates window with changelogs, weekly CUDA 13
  engine builds, model updates, disk space and the new About window.

## 2.26.68

### New
- **Profiles by name in the chat, and several of a kind.** "…use the Krea 2 profile, and make one with the same
  prompt using the Qwen 2.1 profile. For each picture, make a 4 s video" now makes two pictures (one with each
  profile, the second with the first one's prompt) and then two videos, each from its own picture. Picture and video
  profiles named in a message are used for their steps in the order named; the step window shows them
  ("🖼 Picture · 🧩 Krea 2", "🎬 Video · from picture 2"), and each result's caption names its profile. A profile
  name is no longer mistaken for a persona.
- **New About window.** App icon, name and version, what LocalMind is, the components with their versions, links to
  GitHub, the changelog and issue reporting, and "Copy details".

### Fixed
- **Empty box under "Thinking…".** The answer's text box is hidden while it has nothing in it (the thinking shown,
  the picture still being made).

## 2.26.67

### Changed
- **Updates window keeps its list.** When the check ends, the same list stays (no switch to another layout): the
  title says the outcome, and every line — LocalMind, Chat, Pictures & video, Speech, FFmpeg and now Document export
  (pandoc) — gets a "changelog ↗" link, whether it was updated or not. Under the list, what changed in each engine
  that was just updated. The daily round's notice uses the same window.

### Fixed
- **Updates window opens in the middle of LocalMind's window.**
- **"Pictures & video" showed as "Pictures _video"** in some windows (the & was taken as a keyboard shortcut).

## 2.26.66

### Changed
- **Check for updates opens at once.** The Updates window now appears straight away with a list of what is being
  checked — LocalMind, Chat, Pictures & video, Speech, FFmpeg, the model list and your downloaded models — each line
  showing its state as it happens: waiting, checking, downloading with its percentage, ✓ up to date (with the
  version), ⬆ updated (old → new version), skipped or ⚠ failed (with the reason). When everything is checked, the same
  window shows the versions, release notes and what changed. It can be closed: the check goes on in the background.

## 2.26.65

### New
- **📝 Prompt button under every result.** Pictures, videos, songs and speech in the chat get a "📝 Prompt" button. It
  shows the prompt that was sent to the model (a song's style and lyrics, the words of speech, a negative prompt), the
  model, size, steps, seed, LoRAs and the pictures and voices used. "Copy prompt" copies it; "Use in chat" puts it in
  the chat box to change and send again.

## 2.26.64

### Changed
- **Updates window with what changed.** Help → Check for updates (and the notice when the daily check installs a new
  engine) now opens a window with LocalMind's version and a changelog link, and every engine with its version and a
  link to its release notes. An engine that was just updated shows "updated from …", a "what changed" link (the
  GitHub comparison of the two versions) and the list of its changes, read from GitHub.
- **Simpler About.** The version, a link to github.com/polemarxos/LocalMind and the engine versions.

## 2.26.63

### Changed
- **One "Check for updates" in Help.** It now does what "Update everything now" did (LocalMind, the engines, the
  model list and your models' updates), and its answer lists LocalMind's version, every engine with its version
  (marked when it was just updated), the model list and how many model updates are waiting.
- **About shows every engine and its version** (chat, pictures & video, speech to text, FFmpeg, document export),
  with ✓ when it has worked on this PC.

### Fixed
- **Disk space ticked Real-ESRGAN as unused.** Upscalers and tools (background removal) aren't in profiles; they now
  show as used by 🔍 Upscale / 🛠 tool, so "Tick the unused ones" leaves them alone.

## 2.26.62

### Added
- **🔄 Model updates.** Once a week (or Models → Model updates → Check now) LocalMind compares your downloaded models
  with their sites: a file its maker changed on Hugging Face, or a newer version of a model or LoRA on Civitai. A
  button in the toolbar shows how many there are; the list lets you tick which to update, skip (not offered again) or
  leave for later. Each new file is downloaded and checked first; only then is the old one deleted, and profiles and
  LoRA settings move to the new version. A chat model that is loaded is replaced at the next start. Where each file
  came from and its fingerprint are kept in Data\model-files.json from now on; files downloaded before are matched
  by size at the first check. Settings → Chat: "Look for updated versions of my downloaded models once a week".
- **🧹 Disk space** (Models menu). Every downloaded model — chat, picture / video, voice / music, LoRA — with the
  space deleting it frees, which profiles use it and when it was last used, biggest first. "Tick the unused ones" and
  delete; files other models still need are kept.
- **Told when an engine updates.** When the daily round installs a new engine version, a message says which one
  changed (from → to), and the status bar keeps it.

### Changed
- **16 GB setup offered again** (version 7): people with an older 16 GB setup are asked whether they want the new one
  (PRISM DMAD-PDMD video, the video-prompt persona).

## 2.26.61

### Changed
- **No LoRAs with 8-bit MiniMax H3 models.** With INT8 (ConvRot) MiniMax H3 models, every LoRA turns the video black
  in the current engine — at any strength, merged or applied while running — while the same LoRAs work with GGUF
  MiniMax H3 models. The video is now made without the LoRAs, and the answer says so and suggests a GGUF model. The
  "applied while running" setting from 2.26.59 is removed again, since it didn't help.

## 2.26.60

### Added
- **Diagnostics show the last picture/video job, even one that "worked".** A black or wrong result isn't a failure, so
  it never reached the error log. Copy diagnostics now has a "Last picture/video job" section: when it ran, the
  command, the engine's lines about LoRAs, its warnings and errors, and its last lines.

## 2.26.59

### Fixed
- **Black videos with LoRAs on 8-bit models.** With INT8 models (like the MiniMax H3 Singularity merges), LoRAs are
  now applied while the model runs, instead of being merged into its 8-bit weights first — the merge gave black
  videos with every LoRA tried. Newer engines call this "forward", older ones "at_runtime"; LocalMind uses the name
  the installed engine knows.

## 2.26.58

### Fixed
- **New picture/video engine failed to save videos with sound** ("WebM audio encoding requires FFmpeg"). Newer
  stable-diffusion.cpp builds write videos with sound through FFmpeg: the engine is now told where LocalMind's FFmpeg
  is. Engine builds that were skipped because of this get another chance at the next start.

### Added
- **Engine versions in Settings → Built-in engine.** One line for each installed engine (chat, pictures & video,
  speech to text, FFmpeg, document export) with its version, and ✓ when it has worked on this PC.

## 2.26.57

### Changed
- **One voice per video.** The video model takes one reference voice, so LocalMind now sends only the voice of whoever
  speaks first in the prompt. The answer names the characters whose voices could not be used.

### Removed
- **The black-result check and retry** (from 2.26.56). Its retry also used an option this engine build doesn't have
  ("--lora-apply-mode forward"), which made the video fail.

## 2.26.56

### Fixed
- **Black videos and pictures with LoRAs.** A result that comes out all black while LoRAs are on is now noticed. It is
  made once more with the LoRAs applied while the model runs, instead of merged into its 8-bit weights
  (--lora-apply-mode forward). If it is still black, LocalMind says which LoRAs were on and suggests lower strengths,
  instead of showing a black video. Both cases go to the error log.
- **"For model" showed (any) for MiniMax H3 and LTX-2.5 LoRAs.** The list now has both, and a Civitai LoRA whose family
  was missing gets it from its base model.
- **Read trigger words again.** It now also asks Civitai for LoRAs that came from there, and reads all LoRAs when none
  is selected. When a LoRA has no trigger words (most video LoRAs, including the three recommended ones), it says so:
  they work without any.

## 2.26.55

### Changed
- **Recommended LoRAs install at strength 1.** Like every other LoRA; change it in My LoRAs or in a profile.

## 2.26.54

### Added
- **Make a video again, with a new seed or the same one.** Under every video in the chat:
  - 🔁 **Again, new seed** makes the same video again (same prompt, model, size, length, LoRAs, pictures and voices)
    with a different seed. It comes as a new answer, with its seed shown under it;
  - 📌 **Keep seed** makes the next videos use this video's seed, so changing a few words keeps similar motion and
    framing. Press it again (or use the Pictures menu) to release it. Videos keep their own seed, apart from pictures.
  A video's reference voices are now kept next to it, so it can be made again with them.

## 2.26.53

### Fixed
- **Each character's lines in their own voice.** With two characters talking in one video, MiniMax H3 often gave
  both lines to one voice. The prompt is now written in MiniMax H3's own reference format:
  - each character is a <Subject n> from their picture, and each speaker gets an ID: (S1), (S2);
  - each voice is "the voice-timbre reference for <Subject 1> (S1)";
  - each spoken line becomes "<Subject 1> (S1) says: <d>[English] Your time has come.</d>", with its language
    (Greek, Russian, Japanese, Korean, Chinese and Arabic lines are tagged too).
  Works with "says", "responds", "replies", "shouts", "whispers", "asks" and their Greek forms, or "Name: …".

### Changed
- **16 GB first-time setup.** The video model is now Singularity × 10Eros Max PRISM DMAD-PDMD (INT8, 8 steps, about
  20.3 GB), and the setup adds the "🎭 Elite AI Video-Generation Prompt Writer" persona. The Standard and AMD / Intel
  choices stay as they were.

## 2.26.52

### Added
- **⭐ Recommended LoRAs for action videos.** In Civitai → LoRAs (from My LoRAs → Find on Civitai, or Models → Video),
  choose "⭐ Recommended (action video)" in the sort list. It shows three MiniMax H3 LoRAs that work well together, and
  each one installs at the strength its maker suggests for using them together:
  - BUNNY General Motion Continuity Repair V2: smoother, unbroken fast motion (0.5; 0.9 when used alone);
  - MiniMax H3 Motion Combat Reasoning: combat, action and motion (0.65);
  - BUNNY Superhuman: explosive force, impacts and destruction (0.6).

## 2.26.51

### Added
- **@ in the chat shows your characters and voices.** Typing @ opens a list of your 🎭 characters, 📍 locations and
  🎙 saved voices (a character's own voice is shown next to it). Typing narrows it; ↑ ↓ choose, Enter or Tab writes
  the name, Esc closes it.

### Fixed
- **Each character speaks with their own voice in videos.**
  - "@Anna using @Grandpa" (or "with @Grandpa's voice", "voice @Grandpa") now gives that voice to Anna. Before, the
    voice went to nobody in particular, so the model could give it to anyone.
  - A voice asked for nobody in particular goes to the only character without a voice of their own.
  - The video model is told who is in which reference picture ("Anna is the person in <Picture 2>"), as well as who
    speaks with which voice.
  - When no downloaded video model can take voices, the answer says so instead of leaving them out without a word.
- **Singularity × 10Eros Max merges run at 8 steps.** PRISM, PikaFlex and Turbo all come from the 8-step 10Eros Max
  Turbo, so they now use 8 steps and guidance 1. They also take reference pictures and voices now, since Singularity V2
  is a Ref2VA model.
- **Distilled models whose file names give their steps.** 14 models named like "…-4step-…" or "…8-steps…" ran at 20
  to 28 steps; they now use the steps in their names (Lightning, Turbo, Hyper and distilled ones also guidance 1).

### Changed
- **Catalog check of steps.** Building the model catalog now compares each model's steps with what its Hugging Face
  page and file names say, and lists the clear differences (tools/check_steps.py).

## 2.26.50

### Fixed
- **Characters window: Close works.** The window opens beside the chat, and Close did nothing there. Close and Esc now
  close it.
- **Characters window: nothing cut off at the bottom.** The right side now scrolls, so the voice and LoRA lists and the
  "Voice from MP3/WAV…" button can always be reached.

## 2.26.49

### Fixed
- **PRISM DMAD-PDMD runs at 8 steps.** It was a version of "Singularity × 10Eros Max PRISM", so it used that model's
  20 steps. Its maker says to use 8 steps without a Turbo LoRA, so it is now its own model in the video list:
  "Singularity × 10Eros Max PRISM DMAD-PDMD · MiniMax H3 (NSFW, 8 steps)". A copy you already downloaded is used as it
  is.

## 2.26.48

### Changed
- **Search finds models by file name.** Typing part of a file name in the model list (for example `PRISM_DMAD`) now
  finds the model that has it as a version, and so does the Hugging Face repo name. A file that is a version of a model
  is picked in that model's Variant column, not shown as its own row.

## 2.26.47

### Fixed
- **Long videos stopping near the end with "RAM weight capacity exceeded".** When the video model's weights are read
  from the disk to save RAM, the engine no longer also memory-maps the model file. Every block read through the map
  stayed in RAM, so free RAM slowly drained during the job until the engine refused to go on (seen with MiniMax H3 at
  segment 52 of 54).

### Changed
- **The failure log shows memory during the job.** While the picture/video engine runs, LocalMind checks memory every
  2 seconds. A failure now logs the lowest free RAM, the lowest free RAM + page file and the engine's highest RAM use
  ("During:"), next to the memory after it stopped ("After:"), which often looked fine because the engine had already
  closed.

## 2.26.46

### Changed
- **The AI plans the steps.** When a message may ask for pictures, videos, songs or voice, the chat model first
  plans the steps in order ("🧭 Planning the steps…"): it reads order, sizes and "from that picture" in any language
  better than word matching. The word matching stays as a safety net:
  - when the plan can't be read, or the model sees nothing to make where the words clearly ask for something, the
    words decide;
  - a step the words clearly ask for that the plan left out is added in its place;
  - a planned step the message gives no hint of is shown unticked in the step window ("not sure you asked for
    this"), and left out on the phone and in voice conversation.

  Checked with a small model (Qwen3 1.7B) on all 27 test messages: every plan came out right.

## 2.26.45

### Fixed
- **"A picture, then a 0.2mp 6sec video from it, and a song" made the song first and no video.** The decimal point in
  "0.2mp" was read as the end of a sentence, so the video request was missed. A number like 0.2 or 2.5 no longer
  ends a sentence. The first step is now always the one asked for first (a "song first" rule jumped the queue).
- **The model gets the plan in order.** It is told the numbered steps ("1. a picture, 2. a video, 3. a song — do
  step 1 now"), and after each one which step is next, instead of guessing which step comes first.

## 2.26.44

### Changed
- **Video models stay on the graphics card when they fit.** Before, a video model's weights were always kept in RAM
  or read from the disk, even when the card had room. Now they stay on the card when the model, the frames (by size
  and length) and the engine's working memory fit, and only move out when they don't.
- **Picture and video models that fit on the card are no longer kept mapped in RAM** after loading.
- **Memory by program.** Copy diagnostics lists how much memory the chat engine, the picture/video engine, the voice
  engine, LocalMind and the chat view each hold, and every failure-log entry records the same at the moment it failed.

## 2.26.43

### Changed
- **Less RAM for pictures and videos.**
  - In low-RAM mode the engine no longer loads the next block's weights ahead while the current one runs, so two
    blocks are never in memory at once (a little slower).
  - After a RAM shortage, the retry keeps a bigger graphics-memory margin instead of dropping it: a full graphics
    card makes the driver borrow system RAM, which is what runs out.
  - While a picture, video, song or voice is being made, the chat view uses as little memory as it can.
  - LocalMind tidies its own memory before each job.

## 2.26.42

### Fixed
- **"RAM weight capacity exceeded … 0 bytes available" is explained.** The engine stops when less than 1 GB of
  Windows' memory for programs (RAM plus the page file) is free; with a small page file that happens even while RAM
  looks free. The error now says so in plain words, with the free memory at that moment and how to let Windows
  manage the page file.

### Changed
- **A clearer failure log.** Each entry records the memory at that moment (RAM, RAM + page file, graphics memory).
  Copy diagnostics starts with the last failures, newest first, shows RAM + page file (with a warning when the page
  file is small), and shortens old program errors to three lines each.
- Error messages in the chat show their first lines (what happened) and their last lines (the engine's).

## 2.26.41

### Fixed
- **"[stopped]" on the phone after a few seconds.** When the phone's connection dropped (screen off, another app,
  Wi-Fi power saving), LocalMind stopped the answer. Now the answer goes on and is saved in the chat, and the phone
  picks it up by itself ("📶 Connection lost — the answer keeps going on the PC…"). Only the phone's ⏹ Stop stops an
  answer. A small sign of life every 10 seconds keeps the connection from looking idle while the model loads or
  thinks.
- **Long Greek documents could be cut into parts too big for the model.** The size of each part now comes from the
  model's own token count (Greek takes about one token per letter, twice the old guess). A part that is still too
  big is read in two halves instead of failing. The passages that answer your question are kept word for word when
  the notes are put together.
- **Crashes in Copy diagnostics showed as "���" on Greek Windows.** They are read as Unicode now.

## 2.26.40

### Fixed
- **Long documents were cut off after the first pages.** Attachments kept only their first 16,000 characters, so a
  book was summarized from its beginning. The whole document is kept now. When it doesn't fit in what the chat model
  reads at once, it is read in parts that fit ("📄 Reading the document: part 3/9…"), with notes taken on each part
  for your request, and the answer is written from the notes of all of it. Documents attached to earlier messages
  aren't sent again in full. Scanned PDFs are read up to 500 pages (was 60).

## 2.26.39

### Added
- **Scanned documents are read.** A PDF made of page pictures (a scan) is read with the text recognition built into
  Windows, offline: the attachment shows "reading page 3/12…", and Send waits for it, so "summarize this" works on
  scans too. Photos of pages are read the same way when the chat model can't see pictures. Greek is read when the
  Greek language is installed in Windows.
- **🔁 More like this** under every picture: 4 more with the same prompt, model, size and LoRAs, each with a new seed.
- **📌 Keep seed** under every picture: the next pictures use its seed, so changing a few words keeps the same
  composition. Press it again, or use the Pictures menu, to release it.

## 2.26.38

### Changed
- **The Read button shows when it's reading.** It turns into a highlighted ⏹ Stop reading while the answer is read,
  and back to 🔊 Read when it's done. Read on another answer reads that one instead.

## 2.26.37

### Fixed
- **Greek answers were read letter by letter.** LocalMind now finds the Greek Windows voice (Windows 10/11 installs
  it as a newer "OneCore" voice that wasn't looked at). Without a Greek voice it says how to add one, instead of
  spelling. AI voices without Greek hand Greek answers to one that has it, or to the Windows Greek voice.
- **Random crashes in voice conversation.** The Windows voice now runs on one thread of its own, each turn runs on
  the conversation window's thread, and the microphone's memory is freed only after it stops reading it. Errors
  are logged instead of closing LocalMind.

### Changed
- **Emoji are not read aloud.** With Windows voices they set the mood of their sentence (😄 brighter, 😢 slower and
  lower, 😠 firmer, 😮 higher, 🤔 calmer).
- **Copy diagnostics includes LocalMind's error log and recent crashes from the Windows event log.**

## 2.26.36

### Changed
- **Shorter update notes.** The update window lists one plain line per change (for every version you skipped), and
  the release notes on GitHub do the same, with the full details here.

## 2.26.35

### Added
- **File → 📤 Export my setup / 📥 Import a setup.** Export saves your chat, picture, video, music and voice models,
  your LoRAs, profiles, personas and settings as a small file, with the download link of each, not the models
  themselves. API keys, PINs and folders are never in it. Import opens such a file, from this PC or another, and
  lists everything in it:
  - ✔ what is already on this PC;
  - the size of each download;
  - ⚠ what is too big for this graphics card (left unticked).

  Untick what you don't want and press Download selected: the models download in the background, and the profiles,
  personas and settings are added. (Export was under Models before, and import was hidden in the recommended-models
  window.)

## 2.26.34

### Fixed
- **A new llama.cpp version was blamed for a failure that wasn't its fault.** The first start right after an engine
  update can fail for a moment (graphics memory not yet free after a picture or video, or Windows Security scanning
  the new files). LocalMind now tries the new version once more, after the graphics memory is free, and goes back to
  the previous version only if it fails twice. Versions skipped by the old rule get another chance.
- **The failure log now says why a new engine version failed** (the end of its own error output), not only that it
  did.
- **"CUDA (driver)" showed "—" on some PCs.** The CUDA version is now worked out from the driver version, which
  nvidia-smi gives quickly. The slow full nvidia-smi output is only used as a fallback, with more time. Copy
  diagnostics shows the driver version too.

## 2.26.33

### Added
- **Buttons under every picture, video and song in the chat.** ⬇ saves straight to your Downloads folder (pictures
  and videos as they are, songs and voice clips as MP3, MP4 with a waveform, or WAV); 💾 Save as… lets you pick the
  folder and format. A short note says where the file went. On the phone, ⬇ Download saves the file to the phone.
- **💾 Export on every answer.** Save an answer (a summary of a document you attached, a plan, a table…) as:
  - PDF, laid out as a clean, light page with its pictures and formulas;
  - Word (.docx), LibreOffice / OpenOffice Writer (.odt) or Rich Text (.rtf), through pandoc, which is downloaded
    the first time (about 40 MB);
  - Excel (.xlsx), LibreOffice / OpenOffice Calc (.ods) or CSV: the tables of the answer, one sheet each, with
    numbers as numbers and a bold header row (an answer without a table goes one line per row);
  - a web page (pictures included), Markdown or plain text.

  The file is named after your question. Answers that are mostly a table start on Excel in the save window.

### Changed
- The separate "💾 Export (MP3 / MP4)…" link under songs is replaced by the new buttons (in older chats too).

## 2.26.32

### Added
- **The steps are shown before they run.** When a message asks for several things (a picture, then a video, then a
  song), a small window lists them first. Untick any you don't want, or press Cancel. It starts by itself after 8
  seconds. Turn it off in Settings → AI tools.
- **A failed step stops the whole request**, and the failure is written to `Data\Logs\failures.log`: what you asked,
  the step, the error and the end of the engine's own output. The chat says which steps were not run.
- **Help → Copy diagnostics** copies your PC, graphics driver, engine versions (with which of their programs exist)
  and the last failures, ready to paste in a message. No API keys or chats. **Help → Open the failure log** opens
  the log.
- **The engines are checked at every start.** If llama-server, llama-tts, sd-cli or whisper-cli has gone missing,
  that engine is installed again before you need it. If it keeps going missing, LocalMind says that an antivirus
  program is removing it and where to allow it.
- **Going back to an engine version that works.** After an update, the previous engine build is kept when it worked
  on this PC. If the new build fails while running, LocalMind goes back to the previous one and tries again. That
  version is skipped by automatic updates until a newer one comes out. If the previous build fails too, the problem
  is something else (the model, memory), so nothing is swapped.
- **Settings → Stay on the engine versions that work on this PC**: automatic updates leave the engines alone; Help
  → Update everything now still updates them.
- Every build now runs quick tests: a list of real chat messages and the steps each must give
  (`tests/prompts.json`), and the engine rollback. A failure stops the release.

### Fixed
- "Make an image of a cat, then a video from that image" could start with the video. The order now follows where the
  picture and the video are asked for.

### Removed
- The unused code-signing setup (SignPath) and its documentation.

## 2.26.31

### Fixed
- **"This engine build has no llama-tts" when making a song or a cloned voice.** Every current llama.cpp build
  includes llama-tts.exe (checked for CUDA 12, CUDA 13, Vulkan and CPU), so when it's missing it was removed after the
  install, by an antivirus program or an older, unfinished install. LocalMind now installs the AI engine again by
  itself and carries on. If the file is still missing after that, the message says to allow it in Windows Security →
  Protection history.

## 2.26.30

### Fixed
- **"Generate a video from that image" also made a new picture.** The words "generate … image" were read as a second
  request for a picture. A picture named only as the source ("from that image", "using the last picture", "από αυτή
  την εικόνα") no longer counts as a request; "make an image of a cat, then a video from that image" still makes both.

## 2.26.29

### Fixed
- **Pictures failed with "workspace capacity check" / "diffusion output shape [] does not match input"** (seen with
  Krea 2). When the engine runs out of graphics memory, LocalMind now tries again with less: first without the VRAM
  budget, with the model weights kept outside the GPU and a tiled decode, then also at the model's own picture size.
- **The chat made pictures far bigger than asked.** The AI sometimes asked for 2 megapixels on its own (1408×1408),
  which needs much more graphics memory. A size is now only used when your own words ask for one (megapixels, HD,
  4K, 1920×1080, "high resolution", "bigger picture" and so on); otherwise the model's own size is used.

## 2.26.28

### Changed
- Rewrote the README to cover the current features: first-start setups, Standard/Uncensored, backup, characters,
  Library and song export.

## 2.26.27

### Changed
- **RTX 50 cards use the CUDA 13 engine by default** when the engine is set to Automatic, for both chat and
  pictures/video. CUDA 12 is only used when the graphics driver is known to be too old for CUDA 13 (it needs driver
  580 or newer).

## 2.26.26

### Fixed
- **Closing the first-start window left LocalMind stuck on the loading screen.** The first setup now shows before the
  app loads, with the loading screen hidden. Closing it with X closes LocalMind cleanly, and the window shows again at
  the next start. If the main window is ever closed while loading, the loading screen now closes too.

## 2.26.25

### Changed
- **The first setup comes before the app.** At the first start only the recommended-models window shows. LocalMind
  opens after one of two choices:
  - **Download selected:** the recommended models.
  - **🛠 Set up myself:** opens the Model Manager to pick models yourself.

  Closing the window with X asks whether to close LocalMind. The window then shows again at the next start, so the
  recommended setup is never lost.

## 2.26.24

### Added
- **Recommended setup for 12 GB graphics cards.** It covers 10–14 GB cards, such as the RTX 3060 12 GB, 4070, 5070
  and RX 7700 XT. Before, these cards got the 16 GB setup, whose models didn't fit. Uncensored editions:
  - Chat: Qwen3.8 9B heretic · Q8_0.
  - Pictures: KREA2 SNOFS Merge v16 · Q4_K_M.
  - Editing: Noct Q V4 · INT8.
  - Video: 10Eros Max Turbo · Q4_K_M.
  - Music: YuE2 · BF16.
  - Voice: Fish Audio S2 Pro.

  Standard editions:
  - Chat: Qwen3.5 9B (official) · Q8_0.
  - Pictures: Krea 2 Turbo · Q5_K_S.
  - Editing: Qwen-Image 2.1 · INT8 (Q8_0 on AMD).
  - Video: HyperFlow H3 Flash · Q4_K_M.

  It brings the same profiles and settings, and everything comes from Hugging Face.
- Which setup a PC gets:
  - **8 GB setup:** under 10 GB of VRAM, or less than 24 GB of RAM.
  - **12 GB setup:** 10–14 GB.
  - **16 GB setup:** 14 GB and up.

  The window's tier list also has "12 GB graphics card".

## 2.26.23

### Added
- **Standard content has its own profiles**, separate from the uncensored ones:
  - Krea 2 Turbo (pictures)
  - Qwen-Image 2.1 edit (editing)
  - HyperFlow H3 Flash (video)
  - YuE2 songs (music)
  - Fish Audio voice (voice)

  They become the chat's defaults when Standard is chosen. The uncensored profiles are only added with Uncensored.

### Fixed
- In the recommended-models window, the editing model is listed as **Editing** instead of Picture.

## 2.26.22

### Added
- **Choose Standard or Uncensored models.** The first-start window, and the recommended-models window, now start
  with a choice:
  - **🛡 Standard** (the default): official models that don't make explicit content.
  - **🔞 Uncensored (18+):** asks "Are you 18 or older?" first.

  The model list switches at once, and the profiles follow. Standard editions:

  | | NVIDIA 16 GB | AMD 16 GB | 8 GB |
  |---|---|---|---|
  | Chat | Qwen3.8 27B (official) · UD-IQ3_S | same | Qwen3.5 9B (official) · Q4_K_M |
  | Pictures | Krea 2 Turbo · INT8 | Krea 2 Turbo · Q8_0 | Krea 2 Turbo · Q4_K_M |
  | Editing | Qwen-Image 2.1 · INT8 | Qwen-Image 2.1 · Q8_0 | Qwen-Image 2.1 · Q6_K |
  | Video | HyperFlow H3 Flash · Q6_K | same | HyperFlow H3 Flash · Q3_K_M |

  Music, voice and upscaling are the same in both.
- **Settings → General → Content** switches between Standard and Uncensored at any time. It also decides whether
  NSFW models are shown in Model Manager and whether Civitai browsing uses civitai.com or civitai.red.

## 2.26.21

### Changed
- **The recommended setups no longer need a Civitai key.** Everything downloads from Hugging Face:
  - **Noct Q V4** (editing) now comes from its creator's own Hugging Face page (Noctaluna). It is a new built-in
    model, "Noct Q V4 · Qwen Image 2.1 (uncensored)", INT8.
  - **Pictures on 16 GB:** KREA2 Edit SNOFS Merge **v16 INT8** on NVIDIA, **v15 Q6_K** on AMD / Intel (from
    Fronyax's Hugging Face). These replace SNOFS Krea 2 Turbo v1.6 from Civitai.
  - **8 GB:** pictures stay KREA2 Edit SNOFS Merge v16 Q4_K_M, and editing is Noct Q V4 INT8 from Hugging Face.
    On AMD it runs, but slower than on NVIDIA.
- The INT8 editions of KREA2 Edit SNOFS Merge v15 and v16 are now in the picture model list.

## 2.26.20

### Added
- **Overall progress bar** in the chat: a thin bar above the work text, such as "Decoding video… (97%)". It shows
  how much of the whole request is done across all its steps, e.g. the picture and then the video.
- **Closing window.** Closing LocalMind used to freeze the window while models and jobs stopped. Now the window
  hides at once, and a small "Closing LocalMind…" window shows each step with a bar:
  1. saving the chat;
  2. stopping jobs;
  3. pausing downloads;
  4. closing the phone connection;
  5. unloading the chat model.
- **A persona always writes the prompt** for pictures, videos and songs. If you name one, it's used. Otherwise the
  chat model picks one, and if it doesn't, LocalMind does: a saved prompt-writer persona for that kind (e.g. your
  "Cinematic Scene Prompt Writer" for videos), or an expert prompt-writer role.

### Changed
- The recommended setups no longer add personas.

## 2.26.19

### Added
- Two more picture upscalers:
  - **4x Remacri:** natural skin, hair and fabric for photos.
  - **4x NMKD Siax:** cleans JPEG blocks and noise from old or compressed pictures.

### Fixed
- In the recommended-models window:
  - Models from Civitai now show their size and count in the total.
  - Noct Q is listed as **Editing**.
  - The edition a setup names, such as Q4_K_M, is the one downloaded, unless the PC can't run it at all. Before, a
    smaller edition could be chosen instead.

## 2.26.18

### Changed
- **16 GB setup updated.** The picture model is now SNOFS Merged · Krea 2 Turbo v1.6 (INT8, from Civitai). On
  AMD / Intel cards, its GGUF edition (KREA2 Edit SNOFS Merge v16 · Q4_K_M) is used instead.
- **New 8 GB setup (for 32 GB RAM).** Same profiles, personas and settings as the 16 GB one, with smaller editions
  that also run well on AMD / Intel:
  - Chat: Qwen3.8 9B heretic uncensored · Q4_K_M.
  - Pictures: KREA2 Edit SNOFS Merge v16 · Q4_K_M.
  - Editing: Noct Q v1.0 · Q4_K_M.
  - Video: 10Eros Max Turbo · Q3_K_M.
  - Music: YuE2 · Q8.
  - Voice: Fish Audio S2 Pro.
  - Also Real-ESRGAN 4×.

## 2.26.17

### Fixed
- **Civitai downloads failed with a working API key.** Civitai's download links pass through several addresses,
  e.g. civitai.com on to civitai.red for NSFW models, and Windows dropped the key on the way. LocalMind now
  follows those addresses itself and signs in on each one, as a header or as a token. If Civitai still refuses, the
  message says what Civitai answered.
- **"Make a picture, then a video of it" stopped after the picture.** Only the picture tool was offered for the first
  step, so the model said it "can only make images". Now:
  - The model is told that the next step comes right after.
  - Each step asked for that hasn't run yet is required next: picture, then video, song or voice.
  - If the model still answers in words, the step runs anyway, with the video made from the picture.
  - What the model said in between, such as "I can't make videos", is no longer shown.
- **"720p", "1080p", "4k"** in a message now set the video or picture size. In "a picture, then a 6 s video at
  720p", the length and size go to the video, not the picture.

## 2.26.16

### Changed
- **New recommended setup for 16 GB graphics cards (with 32 GB RAM).** It is the setup you made and offers to
  download:
  - Chat: Huihui Qwen3.8 27B abliterated (UD-IQ3_S).
  - Pictures: KREA2 Edit SNOFS Merge v15 (Q6_K).
  - Editing: Noct Q V4 (Qwen Image 2.1, from Civitai).
  - Video: Singularity V2 × 10Eros Max Turbo (INT8 HQ beta 7).
  - Music: YuE2 BF16.
  - Voice: Fish Audio S2 Pro.
  - Also Real-ESRGAN 4×.

  It also brings your five profiles, which become the chat's defaults, your two personas and your settings. Users
  of the old 16 GB setup are offered the new one.
- **AMD and Intel graphics cards** get editions that run well on them, because the INT8 ConvRot files are only fast
  on NVIDIA:
  - Video: 10Eros Max Turbo Q4_K_M instead.
  - Editing: Noct Q v1.0 Q6_K (GGUF) instead.

  The profiles follow automatically, and the engine (CUDA for NVIDIA, Vulkan for AMD/Intel) is picked as before.
- PCs with a 12 GB+ card but less than 24 GB of RAM get the 8 GB setup, because the 16 GB setup's video model needs
  the RAM.
- Civitai models can now be part of a setup. They are downloaded from their Civitai version, so **Export my setup**
  and backups include them. When a setup has one and no Civitai API key is saved, LocalMind asks for the key first.

## 2.26.15

### Changed
- The bottom-left corner shows a coloured dot before what is loaded:
  - **green** when it is loaded;
  - **green and grey blinking** while it loads;
  - **red** when loading or the last picture, video or sound job failed;
  - **grey** when nothing is loaded.
- Less memory:
  - The chat view gives memory back while a picture, video or song is made, and while the window is minimized.
  - Songs and videos in a chat no longer load in full until you play them, which matters in long chats.
  - Music and voice models that fit on the graphics card don't keep a memory-mapped copy in RAM.
  - With "Reduce system RAM usage", the chat model leaves 1.5 GB of graphics memory free instead of 1 GB, so
    Windows doesn't spill into system RAM.
  - LocalMind itself returns unused memory sooner.

## 2.26.14

### Changed — less RAM and graphics memory
- **Chat model (llama.cpp):**
  - The prompt cache it kept in system RAM between messages was up to 8 GB. It is now limited to 1 GB with
    "Reduce system RAM usage", or 2 GB otherwise.
  - A model that fits on the graphics card no longer keeps a memory-mapped copy in RAM after loading.
  - With "Reduce system RAM usage" on NVIDIA cards, the conversation memory (KV cache) uses 8 bits instead of 16,
    which is half the size. Your own KV-cache setting still wins.
- **Pictures and videos (stable-diffusion.cpp):**
  - Video VAE decoding, the biggest jump in graphics memory, now always works in tiles and a few frames at a time.
    Pictures do this when the model is close to the card's size.
  - A little graphics memory is kept free. When it runs out, Windows silently moves the overflow into system RAM,
    which fills the RAM and makes everything crawl.
  - Encoded prompts are no longer cached in memory.
  - An older engine that doesn't know one of these options gets the run again without it.
- **Before a picture, video or sound job,** the document-search helper is closed too. It starts again by itself
  when needed.

## 2.26.13

### Changed
- **Download** in the menu of a song, video or voice player in the chat now opens the export window. **Save image
  as…** on a picture does too. For sound, you choose MP3, MP4 (with a waveform) or the original WAV.

## 2.26.12

### Added
- Each answer in the chat shows the **total time** it took, under the answer next to the model and tok/s (e.g.
  "⏱ 7m 42s"). The total covers thinking, searching and every picture, video or song made for that message.

## 2.26.11

### Changed
- The bottom-left corner of the window now shows only what is loaded: **LLM**, **Picture model**,
  **Video model**, **Music model**, **Voice model** or **No model loaded**. Progress messages stay under the answer
  in the chat, and the last one is in the corner's tooltip.

### Fixed
- **"RAM weight capacity exceeded" in "make a picture, then a video".** The chat model could stay in system RAM
  while the picture or video model loaded, and big video models then ran out of RAM.
  - The chat model is now always unloaded before a picture, video, music or voice job, unless you chose "keep
    loaded". It loads again by itself for your next message.
  - LocalMind waits until Windows has really freed the RAM and graphics memory before the next model starts.
  - If the engine still reports too little RAM, LocalMind frees memory, waits and tries once more.

## 2.26.10

### Fixed
- **"LoRA has no diffusion or text-encoder targets".** Some trainers save LoRA layer names the picture / video engine
  doesn't recognize, and one such LoRA stopped the whole picture or video. LocalMind now checks every LoRA before
  a run:
  - A LoRA whose names are only written differently is renamed once. The weights don't change, and the original
    file is kept in `Loras\_original`.
  - A LoRA with nothing the model can use is left out. The picture or video is still made, with a note naming the
    LoRA.
  - If the engine still refuses a LoRA, LocalMind tries once more without your LoRAs.
- A model file with a large settings header could fail when LocalMind prepared it (a size calculation was wrong).

## 2.26.9

### Added
- **🌐 Browse Hugging Face** in Model Manager → Music and → Voice:
  - Search Hugging Face for other uploads and sizes of the music and voice-cloning models LocalMind runs.
  - Pick the model file, its audio file (mmproj) and which model it works like.
  - Press **Add and download**. The model joins the list, and your backup keeps it.
  - Repos without a model file + mmproj pair are made for another program; LocalMind says so.
- MiniMax Music 3 **Q4_K_M** (compact) and **Q6_K** (balanced) editions by mradermacher are back in the music list,
  next to ggml-org's Q8 and BF16.

## 2.26.8

### Changed
- Music models: the full-quality **BF16** editions of MiniMax Music 3 and YuE2 are back. Both come from ggml-org,
  next to the Q8 editions. The list now shows **MiniMax Music 3 · Q8 / BF16** and **YuE2 3B · Q8 / BF16**. A
  YuE2 BF16 you already downloaded is recognized again.

## 2.26.7

### Changed
- Downloads in the status bar are now a small progress bar with the percent. The name, speed and time left are in its
  tooltip. Click it to open the download list.

## 2.26.6

### Added
- **Downloads in the main window.** Downloads that keep going after you close the Model Manager now show in the
  status bar with name, percent, speed and time left (and "+N more"). Click it to open the download list.
- **Model Manager → Installed shows useful columns.** The old Speed, Reading, Load and Context columns were always
  empty. They are now:
  - **Steps:** the steps of each picture and video model, its fast-mode steps and its CFG.
  - **Output:** the picture size, or the video size, length and fps.
  - **Speed:** for picture, video, music and voice models, how long the last run took; for chat models, the
    tok/s seen in your real answers (or the speed test).
  - **Context:** the chat model's context size.

### Fixed
- In "make a picture, then a video of it", the picture now appears in the chat as soon as it is made, before the
  video starts. Results already made are kept if you press Stop or a later step fails.
- Before a picture, video or sound model starts, LocalMind now waits until the graphics card has really freed the
  memory of the model before it, either the chat model or the last picture. Before, the next model could start while
  the previous one was still releasing memory, leaving it less memory than it needed.

## 2.26.5

### Changed
- **Back up everything** never copies model or LoRA files. It keeps their download links instead.
  - Before saving, it looks up LoRAs added from a file on Civitai to get their links.
  - It lists any LoRA that still has no link, so you know to keep that file yourself.
- **Restore from backup** downloads the missing models and LoRAs **automatically** from their links. You no longer
  have to pick them in a list. You can follow the downloads in Get models → Downloads.

## 2.26.4

### Added
- **Where your LoRAs came from.** LoRAs you added from a file are now looked up on Civitai by their file
  fingerprint (SHA-256). When Civitai has the file, the **Source** column in Model Manager → Installed shows the
  Civitai model and version. LocalMind also fills in:
  - the base model;
  - the trigger words, when the LoRA had none;
  - the download link, so **Export my setup** can include the LoRA.

  Each file is looked up once. LoRAs Civitai doesn't know show "(not on Civitai)". **Rescan** looks those up again.
  Double-click a LoRA to open its Civitai page.

## 2.26.3

### Added
- **Export songs and voice clips as MP3 or MP4.** Each song and voice clip in the chat now has an
  **Export (MP3 / MP4)…** button, and the Library has a new **Export…** button. Pick one of these formats in the
  save window:
  - MP3;
  - MP4 video with a moving waveform, ready for YouTube or social media;
  - the original WAV.

## 2.26.2

### Added
- **Back up everything (with API keys)** in the File menu saves one `.lmbackup` file with every setting (API keys,
  PINs and tokens included), profiles, LoRA settings, personas, characters and their pictures, saved voices,
  prompts, chats and documents. Models are not copied because they are too big. The backup lists them instead.
- **Restore from backup** in the File menu. LocalMind restarts and puts the backup back before it loads anything.
  Your current data is kept in a folder ending in `-before-restore`. After the restore, LocalMind offers to download
  any models from the backup that are missing on this PC.
- **Songs in a cloned voice.** You can ask "make a song about … by cloning this voice" and attach a recording.
  LocalMind now makes a song instead of only a spoken clip. The music models can't sing in someone else's voice, so
  it works like this:
  - the music model makes the backing track;
  - the voice model performs the lyrics in the copied voice, section by section;
  - the two are mixed into one song.

  When you don't give lyrics, the chat model writes them in the language you asked for and keeps names as you
  wrote them.

### Fixed
- While music, pictures or video were being made, the status bar said "Engine idle (no model loaded)". It now says
  the chat model was unloaded to make room and that your request is still running.
- The spinner under a finished answer no longer keeps turning at "Done (100%)".
- Music and voice progress now shows the time spent. Some models print no progress for minutes, which made the
  work look stuck at 2%.

## 2.26.1

### Added
- **Export my setup now saves everything needed to set up another PC the same way:**
  - chat, picture, video, music and voice models, and LoRAs downloaded from Civitai;
  - profiles and which ones the chat uses;
  - your own personas;
  - the settings for chat, engine, memory, pictures and voice.

  It never saves API keys, PINs, folders, the language or the theme. The recommended-models window can apply these
  settings and personas too.

### Changed
- Music models: only MiniMax Music 3 and YuE2 again. The four extra editions added in 2.26.0 are removed.

### Fixed
- Civitai models that only have preview **videos** (many MiniMax H3 models) now show a still picture in the list
  and on their page instead of an empty square.
- Downloads started in the Model Manager keep going after you close it. You can still cancel them in the Downloads
  list.

## 2.26.0

### Added
- **Recommended models.** At the first start LocalMind shows a ready-made set of models for your graphics card (8 GB
  or 16 GB), all ticked, with their sizes. Untick what you don't want and press **Download selected**.
  - Chat models get the size that fits your card; picture and video models get the largest edition that fits.
  - The set also brings ready-made profiles: pictures, editing, video, music and voice.
  - The lists live in the repository (setups/8gb.json, setups/16gb.json). When a newer version is published,
    LocalMind offers the new models once.
  - **Models → Recommended models…** opens the list at any time.
- **Models → Export my setup…** saves everything installed here (chat, picture, video, music and voice models,
  LoRAs) and your profiles in the same format, ready to become a recommended set.
- **Music and voice profiles.** A music profile has a model, a default style and words always added to the style;
  a voice profile has a voice model and a saved voice to speak with. Choose them in Profiles or Models → Select
  models for chat.
- **More music models:** MiniMax Music 3 compact (for 8–12 GB cards), balanced (12–16 GB) and full quality, and
  YuE2 3B full quality.
- **Delete any message**, answers included (🗑 under each answer).
- **Progress in the chat:** loading, drawing, composing and their percentage now show right under the answer being
  made, not only in the corner of the window.
- **Every picture type:** Characters and the chat accept WebP, AVIF, HEIC, TIFF, JPEG XL and more (they are turned
  into PNG), and the first frame of a short video (WebM, MP4…). Character pictures added before as WebP now show.

### Changed
- Menus: **Select models for chat** (formerly Pictures & video in chat) is in the Models menu, next to
  **Recommended models** and **Export my setup**. "Get picture & video models" is gone; **Get models** does that.
  Shorter, plainer names throughout.
- The status at the top no longer says "Engine idle" while a picture, video or song is being made. It says what is
  working, and "Ready (no chat model loaded)" when nothing is.

### Fixed
- **Coloured-noise videos from some INT8 models** (for example Singularity × 10Eros Max INT8). These files keep their
  quantization settings in the file's metadata, which the engine doesn't read, so their rotated (ConvRot) weights
  were taken as plain INT8. LocalMind now adds the settings in the form the engine reads, once, without
  downloading the file again.

## 2.25.0

### Added
- **Edit pictures from the chat.** Attach a photo or refer to a picture made earlier in the chat ("change the sky in
  that picture to orange") and it is changed instead of a new one being made. The new **✏ Edit profile** (Model
  Manager → Profiles) sets the default editing model with its LoRAs and prompts. You can also choose it in Tools →
  Pictures & video in chat.
- **Extend a video from the chat.** After "generate a 6 sec video of a bird flying", write "extend the video by 6
  seconds, the bird now flies to the moon". A new clip continues from the last frame of the video. Under it, **🔗
  Merge both into one video** joins them, and **💾 Export…** saves the merged video wherever you want.
- **🗑 Delete** on your messages (next to Edit and Copy) removes the message and its answer.

## 2.24.0

### Added
- **Profiles** (Model Manager → Profiles). A profile is one of your downloaded picture or video models, plus:
  - its LoRAs, each with its own strength;
  - trigger words;
  - a default prompt (used when you don't describe the picture), a positive prompt (always added) and a negative
    prompt.

  Mark one picture profile and one video profile as the chat's defaults, here or in Tools → Pictures & video in
  chat. Installed → **🧩 New profile** makes one for the selected model.
- **🧩 LoRA category** in the Model Manager: browse and install LoRAs from Civitai, then use them in profiles.
  **My LoRAs** (add files, edit trigger words) opens from the profile editor.
- **🖼 Library**: every picture, video, song and voice clip you made, with the prompt that made it (and the model,
  size, seed, negative prompt and lyrics). You can search the prompts and:
  - open a file, copy its prompt, put the prompt back in the chat, or attach the file to the chat;
  - enlarge a picture 4× or remove its background;
  - make a video sharper and smoother;
  - delete files.

  Songs and voice clips now save their prompts too.
- **🎭 Characters** (formerly Cast) with voices:
  - Give a character an MP3 / WAV / M4A file and its voice is cloned automatically.
  - **🎙 New voice from a file** saves a named voice you can use as @name.
  - In the chat: "@Anna using @Grandpa says: good morning". The video uses Anna's pictures and the voice, with a
    model that takes reference pictures and voices (MiniMax H3 Ref2VA, e.g. 10Eros Max Ref2VA).
- **Videos from pictures in the chat**: "make a video from that picture" uses the last picture made in the chat
  (even in an earlier answer), and an attached photo is used as before.
- **Length and size from the chat**: "a video of 3 seconds at 0.2 MP" now makes 3 seconds at about 0.2 megapixels
  (576×352). "A 2 MP picture" works too. The chat shows the size and length while the video is made.

### Removed
- The Pictures & video studio, the Music & voice studio and the Film maker. Pictures, videos, songs and voices are
  made from the chat, and the Library holds the results.

### Fixed
- **Reduce system RAM usage now really lowers RAM use.** The 2.23 version only stopped the RAM from being locked; the
  model was still copied into RAM, and the engine fills almost all free RAM with it. Now, when a model doesn't fit
  on the graphics card, its parts stay on the disk and are read when needed (Windows caches them and frees that
  cache by itself). It is on automatically for cards with 16 GB or less. If an engine build can't do this,
  LocalMind falls back to keeping the model in RAM.
- Library and Profiles: buttons are no longer cut off on small screens.
- Editing a sent message: Send now always does something. The new text appears at once, the old answer goes away
  and the new one is written. If an answer is still being written, the edit box says so.

## 2.23.1

### Added
- **Full CUDA 13 support.** With the GPU backend set to CUDA 13, everything runs on CUDA 13:
  - chat (llama.cpp);
  - pictures and video (stable-diffusion.cpp);
  - speech-to-text and subtitles (whisper.cpp).

  Those two projects only publish Windows CUDA 12 builds, so LocalMind now builds them for CUDA 13 itself, every
  week, from their latest releases. The builds support RTX 20xx through RTX 50 and include the CUDA runtime.
  LocalMind downloads them by itself. If a CUDA 13 build isn't available yet, it uses the CUDA 12 one, which runs
  on the same cards.
- Fast attention for pictures and video is now on with CUDA 13 too.

### Fixed
- Installing a GPU build of speech-to-text no longer removes the CPU build it falls back to.

## 2.23.0

### Added
- **Edit a message you sent.** Point at one of your messages and press **✏ Edit**. Change
  the text and press **Send** (or Enter; Shift+Enter for a new line, Esc to cancel). Everything after that message
  is dropped and the answer is written again. Pictures and files attached to the message stay with it. You can't
  edit while an answer is being written; press Stop first. **⧉ Copy** copies the message.
- **Change persona from the chat.** For example: "your persona is image prompt writer and generate me an image of a
  tree on a mountain. After you do that your persona is video prompt writer and, using that image, create an
  earthquake that destroys the mountain".
  - Each named persona writes the prompt for its own step. A saved persona is used when the name matches (for
    example "Simple Teacher"); otherwise a new role is made for it.
  - The steps run one after another: the picture first, then the video starts from that picture.
  - The chat shows who wrote each prompt (🎭 name: prompt).
  - "From now on your persona is …" switches the chat's persona. A new role is saved to the persona list.

- **Reduce system RAM usage** (Settings → Built-in engine). For pictures and video, the engine no longer locks a
  large block of RAM for the model, and the model file is read as needed. Recommended for 16 GB graphics cards,
  where that locked RAM can fill your memory and stall video generation. Automatic (the default) turns it on for
  cards with 16 GB or less; you can also set it on or off.

### Changed
- Switching the GPU backend (for example CUDA 12 → CUDA 13) removes the files of the previous backend once the new
  one is installed. The picture engine does the same.
- The CUDA 13 choice now says it is the best one for RTX 50 cards.

### Fixed
- Model descriptions no longer show "Your browser does not support the video tag." where a model page had videos.
  Stray indentation and blank lines are also cleaned up.
- Int8 MiniMax-H3 checkpoints (for example Singularity × 10Eros Max int8) that failed with "tensor … weight_scale
  has wrong shape: got [1, N, 1, 1], expected [N, 1, 1, 1]". LocalMind corrects the shapes in the file header
  (the file keeps its size) and tries again automatically.
- The last setting on a Settings page was cut off at the bottom.

## 2.22.1

### Changed
- **Deleting a model removes everything it used that nothing else needs.**
  - **Picture and video models:** the model file, its VAE / audio VAE, its text encoder, and its built-in and speed
    LoRAs (also for models installed from Civitai). It also removes unfinished `.part` downloads, repair markers and
    folders left empty. Files another installed model still needs are kept, and they go when you delete that one
    too.
  - **Chat models:** an imported model's vision projector and speed-up file are removed with it (downloaded ones
    already went with their folder).
  - **Voice / music:** both files, their unfinished downloads and the empty folder.


## 2.22.0

### Changed
- **One download list for everything.** Every download appears in the **Downloads** list at the bottom of the Model
  Manager, with an icon for its kind (💬 LLM, 🖼 picture, 🎬 video, 🎵 music, 🗣 voice, 🧩 LoRA). That covers:
  - models from the LocalMind lists and from Civitai;
  - downloads started in the Studio, in Music & voice and from the chat;
  - missing parts fetched when you press Generate.

  Each row shows its progress, speed and status, up to three run at a time, and Cancel / Retry / Clear finished work
  for all of them.
- The other download progress bars and counters are removed: the gallery's bar and "x downloading" line, the
  Music & Voice list's bar, the Studio's and the Music & voice window's download bars, and the main window's download
  counter. Those places now just say the model was added to the download list.


## 2.21.3

### Fixed
- **Asking for a picture or video cut the model's thinking off halfway.** LocalMind made the engine write the
  picture request from the very first word, which stopped a thinking model's reasoning in the middle. With
  **Think** on, the model now thinks to the end and then asks for the picture (or video). If it answers in words
  instead, the picture is still made. With Think off nothing changes.


## 2.21.2

### Fixed
- **Installed showed only chat models.** It now lists everything you downloaded: LLM, picture and video models
  (also the ones installed from Civitai), music and voice models, and LoRAs.
  - A **type** list at the top filters by kind. The total size and the free disk space count all of them.
  - **Delete** and **Open folder** work for every kind. "Use in chat" and "Speed test" are for LLMs, and **Open in
    the studio** is for picture / video models and LoRAs.
  - A model whose main file is downloaded but which still needs a part says "parts download when used". A file
    shared by several models is listed once.


## 2.21.1

### Changed
- **civitai.red shows every picture, NSFW included.** A model's card uses its first picture, whatever its rating.
  Its page now shows **all its pictures** in a row under the big one: click one to see it large, and click the big
  picture to open it full size. On civitai.com only the safe pictures are shown, and a card whose first picture is
  NSFW uses the first safe one instead of staying empty. In the LocalMind list, "Show NSFW" decides the same.
- Civitai key help, step 3: scroll down to "Security & apps" and click "Add API Key" (Civitai's current page).


## 2.21.0

### Changed
- **One "🔑 Civitai API key" button** replaces the key box. You find it at the top of Models → Picture / Video when
  the source is Civitai, in the Civitai window, and in Settings → Built-in engine. It shows ✔ when a key is saved.
  It opens a window that has:
  - what the key is for, and five numbered steps to get one;
  - **Open Civitai account settings**, which goes straight to the right page;
  - a box for the key, with 👁 to show or hide it and 📋 Paste;
  - **✓ Test key**, which asks Civitai whether the key works and shows the account name;
  - **Save** (it checks the key first), **Remove key** and **Cancel**;
  - a note that the key stays on this PC and is sent only to Civitai.
- When a Civitai download needs an account, this window opens by itself. Save the key and press Install again.


## 2.20.3

### Added
- **Save your Civitai API key.** Next to the "Civitai API key" box in Models → Picture / Video (Civitai source) and in
  the Civitai window there is a **💾 Save** button (Enter works too). The key is also in **Settings → Built-in engine**,
  under the Hugging Face token. Once saved it is used for every Civitai download.
- **"How do I get a key?"** explains step by step how to create a free key on civitai.com and can open the page:
  1. Sign in at civitai.com.
  2. Profile picture → Account settings.
  3. API Keys → "+ Add API key".
  4. Copy the key and paste it in LocalMind.


## 2.20.2

### Fixed
- **The LTX-2.5 list looked empty.** Its models have no example pictures on Hugging Face, so every card was a blank
  tile. Cards and model pages now show pictures made with that model family on Civitai (the same picture for a model
  every time). This also helps many MiniMax H3, FLUX and Qwen-Image uploads. The LTX-2.5 list holds 12 models, plus
  2 uncensored ones with "Show NSFW".


## 2.20.1

### Added
- **The original 10Eros Max files from TenStrip/10Eros-Max** are now file choices in the 10Eros models:
  - Turbo beta 7: INT8 HQ, INT8 HQ fix1, BF16, BF16 fix1.
  - Turbo-Hybrid beta 5 and beta 4: INT8 and BF16.
  - Hybrid beta 5: INT8 and BF16.
  - FL2VA beta 2 and Ref2VA / Turbo Ref2VA beta 2: BF16.
- New 10Eros models:
  - **10Eros Max Turbo v1.0 Hybrid**, the newest (INT8 HQ or BF16, 8 steps).
  - **10Eros Max Raw beta 7**: no built-in turbo, best sound.
  - **Singularity × 10Eros Max PRISM**, the most downloaded 10Eros merge (INT8, INT8 DMAD-PDMD, FP16).
  - **Singularity V2 × 10Eros Max PikaFlex** and **Singularity V2 × 10Eros Max Turbo**.
- More file choices: CornLogic's 10Eros INT8 test4, electroglyph's Turbo-Hybrid beta 3 GGUF, PinkCherry hybrid v1.8
  and v1.5 INT8.


## 2.20.0

### Changed
- **Picture and Video look like Civitai.** Models → Picture and Video are now galleries: a picture for every model,
  its page on the right (a large picture, size, whether it fits your GPU, description) and an Install button.
  - **Source** at the top: the LocalMind list (Hugging Face models, with LocalMind's settings), **Civitai**, or
    **Civitai.red** (everything, 18+).
  - With Civitai you choose models (checkpoints) or LoRAs. Video shows MiniMax H3 and LTX-2.5; Picture shows every
    picture type LocalMind runs.
  - Family, sort and search filters; "More…" loads the next page.
  - **Several installs at once**: press Install on one model, pick another and press Install again. The button reads
    "Cancel" while that model downloads, and the bottom line shows how many are downloading.
  - Installed models show ✔ and can be deleted from their page.
- The Civitai window of the studio and the LoRA list uses the same gallery.
- Music and Voice keep their short table.


## 2.19.0

### Added
- **Video models from Civitai: MiniMax H3 and LTX-2.5.** In Models → Video, "🌐 Browse Civitai" opens on all video
  checkpoints (DaSiWa MiniMax H3, Singularity × 10Eros Max, H3 Remix, Joy-LTX 2.5 and others). Install one with one
  click; it appears in the video list and the studio and uses the matching MiniMax H3 or LTX-2.5 parts.
  - Ref2VA models (people from pictures) are recognised, and turbo / 8-step versions get 8 steps.
  - LTX-2.5 dev and distilled versions get their own settings.
  - INT8 / ConvRot, GGUF and FP8 files are used. Formats the engine can't run (NVFP4, INT4, W4A8) are skipped.
- **Picture models from Civitai:** "All picture models" lists every type LocalMind runs: SDXL / Pony / Illustrious,
  SD 1.5, FLUX.1 (dev, Krea, schnell, Kontext), FLUX.2 klein, Z-Image, Qwen-Image (also 2.1), Krea 2 and Anima.

### Changed
- The Civitai browser's model list starts with "All picture models" and "All video models". Wan and LTX-2.3 video
  checkpoints are no longer listed.


## 2.18.2

### Fixed
- **Switching between Picture and Video several times listed the wrong models.** The kind of list could stay on
  Video after you went back to Picture (or the other way round). It now always matches the category you pick.

### Added
- **🌐 Browse Civitai** in Models → Picture and Video. It opens the Civitai browser: civitai.com, or civitai.red for
  the full catalogue (18+). Search checkpoints and LoRAs, see their pictures and install them with one click. They
  then appear in the list and in the studio.

### Changed
- "Recommend for my PC" is removed from the LLM list.


## 2.18.1

### Fixed
- **Model lists showed the wrong model.** After a list changed (a search, the GPU filter, Update list, or switching
  between LLM / Picture / Video / Music / Voice), the page on the right could still show an earlier model, and
  picking a file there could change a different row. The page now always shows the selected row's model, and a
  file you pick applies to that model.
- **"Update list" failed** with "Index was out of range… (Parameter 'index')". It happened while the list was being
  rebuilt; it is fixed.
- **The LLM list shows all its models by default**: every Qwen 3.8, Gemma 3 and Gemma 4 model (about 470). Before,
  it opened on "Best that fit my GPU", which hides models that don't fit fully, such as Qwen 3.8 27B on a 16 GB
  card. "Only models that fit my GPU" still narrows it.
- The file list on a model's page no longer gets a horizontal scrollbar that hides its rows.


## 2.18.0

### Changed
- **Simpler Model Manager.**
  - Two tabs: **Models** and **Installed**.
  - Models has one bar of categories: **LLM · Picture · Video · Music · Voice**.
  - The category and "Most popular" lists, and the picture/video type list, are gone. Each list has only the
    search box, "Best for my GPU" and two checkboxes, with plain text and no extra icons.
- **LLM list: every Qwen 3.8, Gemma 3 and Gemma 4 model** (official and community versions), about 470.
- Music and voice models have their own categories. The NSFW checkbox shows only where it applies.

### Fixed
- The "Available files" list on a chat model's page could show only its header and a scrollbar. It now fits the
  width.


## 2.17.2

### Fixed
- "The instance of CoreWebView2 is uninitialized" when a chat was clicked in the list while the chat view was still
  starting. The chat is now shown as soon as the view is ready, and nothing in the main window writes to the chat
  view before that.


## 2.17.1

### Changed
- **Chat model list: about 200 models instead of 3,300.**
  - The official Qwen and Gemma 3 / 4 releases are listed, from Qwen, Google, unsloth, ggml-org, LM Studio and
    bartowski's copies of them.
  - The well-known uncensored versions are listed too: abliterated, uncensored and heretic ones with 40,000+
    downloads, such as Huihui Qwen3.8 27B abliterated and Gemma 4 uncensored heretic.
  - Other community fine-tunes are no longer listed. Models you downloaded stay, and "Search all of Hugging
    Face" still finds anything.


## 2.17.0

### Changed
- **Shorter model lists: only the families worth using.**
  - Chat: **Qwen** and **Gemma 3 / Gemma 4** (with their fine-tunes), about 3,300 instead of 9,900.
  - Pictures: **FLUX** (FLUX.1, Kontext, FLUX.2), **Krea 2** and **Qwen-Image** (also Edit).
  - Video: **LTX-2.5** and **MiniMax H3**, with its fine-tunes (10Eros, PinkCherry, AfterMidnight, HyperFlow).
  - Kept as tools: the picture enlargers and the background remover.
  - Models you already downloaded always stay listed, whatever their family. "Search all of Hugging Face" still
    finds anything.
- The "⭐ Top … most popular" selector is gone.
- The Studio only offers tasks that a listed model can do. Talking character and Edit / restyle a video needed
  Wan, so they appear only if you already have such a model.


## 2.16.2

### Fixed
- **"prompt encoding failed" with 10Eros Max.** The 10Eros, PinkCherry and AfterMidnight MiniMax H3 models used the
  32B Sakura text encoder (14 GB). Together with the video model that is more than a 16 GB graphics card and
  32 GB of RAM can hold, so the prompt could not be read. They now use the compact 4B MiniMax H3 text encoder
  (the video model itself is what makes them uncensored). "MiniMax H3 Uncensored (Sakura encoder)" still uses the
  32B one, for PCs with lots of memory.
- When a model's files are larger than the free RAM, the engine now reads them from the disk as needed
  instead of failing to load them.
- A model whose main file is downloaded but which now needs another part (like the encoder above) is still
  used by the chat; the missing part downloads by itself when you generate.
- Error messages show the engine's real error lines, not only "generate failed". The full engine output of the
  last failed run is saved to `Data\engine-last.log`.


## 2.16.1

### Fixed
- **"generate failed: cannot load component" with 10Eros Max (MiniMax H3) and other community GGUF models.**
  Files made with the ComfyUI-GGUF converter store a few small tensors flattened, with their real shape written
  in a note that only ComfyUI reads, so the engine refused them. LocalMind now gives those tensors their real
  shape back. Only the file's header changes, in place, in under a second: nothing is downloaded or copied again.
  Already downloaded models are repaired by themselves the next time you press Generate.


## 2.16.0

### Added
- **Clone a voice from the chat.** Attach a recording (MP3, WAV, M4A, OGG, FLAC… or a video), or drop or paste it
  into the message box. Then write e.g. "clone this voice and say: Good morning everyone!" (Greek works too:
  "κλωνοποίησε τη φωνή και πες: …"). The answer is a player with the words spoken in that voice.
  - LocalMind takes a clean 15-second sample of the recording. For models that copy closer with the words of the
    recording (Qwen3-TTS), it writes them down by itself.
  - The voice is kept in your voice library as "Last chat voice". Give it a name ("…and save it as Maria") to
    keep it, then later ask "say … with Maria's voice" without attaching anything.
  - A recording attached earlier in the same conversation can be used again ("now say this in that voice").
  - Needs a voice model that can copy voices (Qwen3-TTS, Chatterbox or VoxCPM2) and 🎵 Music & voice switched on.


## 2.15.0

### Added
- **19 more uncensored video models (🔓 NSFW):**
  - **10Eros Max on MiniMax H3** (video with sound): 10Eros Max, Max Turbo (8 steps), Turbo Hybrid, Hybrid,
    Ref2VA (from pictures or your 🎭 cast) and Turbo Ref2VA.
  - **PinkCherry** on MiniMax H3 (also Ref2VA) and on LTX-2.3; **AfterMidnight** (MiniMax H3 Ref2VA with its NSFW LoRA).
  - **10Eros 1.5 and 10Eros v1 on LTX-2.3** (with a ⚡ DMD 8-step fast mode), LTX-2.3 NSFW motion.
  - **Wan 2.2:** SmoothMix, DaSiWa Midnight Flirt, Enhanced NSFW FastMove and Rapid AIO NSFW v10 (4 steps).
  - The MiniMax H3 ones use the uncensored Sakura text encoder.
- **Most popular only:** every model list (chat, pictures, video, music & voice) has a "⭐ Top 30 most popular"
  selector (15 / 30 / 50 / 100 / all), ranked by Hugging Face downloads. Typing a search still finds every model,
  and the models you installed are always listed.
- **Pictures, videos and music apart:** Models → 🎨 Pictures & video has three buttons: 🖼 Picture models,
  🎬 Video models and 🎵 Music & voice models (songs, read aloud, voice cloning), each with its own kinds.
- **Download many at once:** tick models in the picture, video and music lists (the ticks stay when you switch
  lists) and press Download once: they download at the same time (three at a time; a shared part is fetched once).
  One failing model does not stop the others. Chat models also download three at a time.
- **Default models for the chat:** choose which model is used when you ask the chat for a picture or a video
  (Tools → Pictures & video in chat, or "☆ Make default" in the Studio). "Automatic" picks the best one for your PC.

### Fixed
- The file list on a model's page could show no rows (only a scrollbar line). It now always shows its rows and fits
  the width.

## 2.14.4

### Fixed (full bug and visual check)
- **No more sudden closing:** an unexpected error is now logged to `Data\errors.log` and shown in a message, and
  LocalMind keeps running. Before, any unhandled error closed the app.
- Closing a window (Studio, Film editor, Cast, Music & voice, Civitai, Documents…) while it was still working could
  crash LocalMind when the next progress update arrived. Progress updates now go nowhere once a window is closed.
- The creations history and favourites could get corrupted when the PC and the phone searched them at the same time.
- Settings: all five tabs fit (two were hidden behind scroll arrows), and "Web & voice" no longer shows a double "&".
- List headers stay dark to the right of the last column. Progress bars use the app's colors instead of white.
- Share on network: a checkbox text was cut off.
- The buttons above the message box show only icons on narrow windows instead of overflowing.

## 2.14.3

### Changed
- LocalMind no longer loads the chat model into memory when it starts. The loading screen checks for updates,
  updates the model list and loads the interface. The model loads with your first message, or when you pick a model
  yourself. A refresh of the model list no longer loads a model either.

## 2.14.2

### Fixed
- "Jinja Exception: System message must be at the beginning" with some models (Qwen 3.5, Gemma, Mistral…). LocalMind now
  sends one system message at the start; notes added later (web results, document excerpts, search queries) go
  in front of the question they belong to.

## 2.14.1

### Fixed
- Chat: a plain request for a picture or a video ("make me a picture of…", "φτιάξε μου μια εικόνα…") stopped with
  "Accessed JObject values with invalid key value". The requested tool is now picked correctly.
- The model is really required to use the asked-for tool: the setting was always overwritten with "auto", so small
  models could still answer "I can't".

## 2.14.0

### Changed (same colors, a more professional look)
- Crisp monochrome Windows icons (Segoe Fluent Icons) instead of the colored emoji on buttons, toolbars, menus and
  tabs.
- Buttons have rounded corners, a thin border and clear hover and pressed states. Text is never cut off.
- Tabs are flat, with no white or boxy borders: the chosen tab has a soft highlight and an accent line.
- The Windows 11 interface font (Segoe UI Variable), with Segoe UI on Windows 10.
- Tidier toolbars: the Studio's Film editor and output-folder buttons sit beside the gallery, and the Model Manager's
  hint text is shorter (details in its tooltip).

## 2.13.0

### New
- **30 looks** (Settings → Appearance): dark and light themes. Each one changes the colors, the font and the contrast
  of every window and of the chat, with a live preview. Messages and questions now use the app's look instead of the
  white Windows box. Scrollbars are dark on dark looks.
- **Loading screen at start:** 1. checks for a LocalMind update and installs it (then starts the new version),
  2. updates the model list, 3. loads the interface, 4. loads your chat model. Each step shows its result. It can be
  turned off in Settings → Appearance.
- **New video models** that the engine can now run: 112 video models in total (48 before).
  - **MiniMax H3** (Hailuo, open weights): video with stereo sound, from text, a start picture, or a first and last
    picture. Light (4B encoder) and best (32B encoder) versions, an uncensored encoder, and **HyperFlow H3 Flash**
    (6 steps).
  - **H3 Ref2VA:** a new task, "🧩 Video from reference pictures", that puts the people, places and things of your
    pictures (or your 🎭 cast) into the video.
  - **LTX-2.5** distilled (8 steps) and dev, with sound.
  - **HunyuanVideo 1.5** text→video and picture→video at 480p and 720p (normal and fast CFG-distilled).
  - **LingBot-Video 1.3B** (tiny), and the community quantizations of all of these.

### Fixed
- The files list on a model page (Pictures & video) showed only one row and a white scrollbar on high-DPI screens.

## 2.12.0

### New
- **🎬 Film editor** (Studio → 🎬 Film editor, or right-click a result → 🎬 Add to film): put clips and pictures in
  order, choose how long each picture shows, the film size (wide, phone/tall, square), fades between clips, music
  (looped and faded out at the end) and voice-overs at any second. Export one MP4. Films can be saved and opened again.
- **🗣 Conversations:** in a talking-character video, write one line per speaker (`@Anna: Hello!` / `@Max: Hi!`).
  Each character speaks with their own picture and voice, and the pieces are joined with their sound.
- **🎭 Cast voices and LoRAs:** give a character a saved (cloned) voice and their own LoRA. The voice is used when they
  talk. The LoRA is added automatically whenever they appear and the model family matches.
- **📸 Make more pictures** of a cast member (other angles, expressions, light), made with a picture model that
  combines pictures.
- **📦 LoRA training set** for a cast member: every picture with a caption and a trigger word, ready for OneTrainer,
  kohya_ss, ai-toolkit or Civitai's online trainer.
- **🔍 History and ★ favourites:** search all your creations by prompt, model, task or @name, and show only favourites.
- **🌙 Overnight queue:** "Start when I'm away" waits until the PC has not been used for 5 minutes, then runs the queue.
  "💤 Sleep the PC when all is done" puts it to sleep afterwards. A notice appears on the PC (and on the phone page)
  when the jobs finish.
- **💬 Subtitles** (right-click a video): Whisper writes them with timings, either in the spoken language or straight
  into English. Other languages are translated by the chat model. They can be burned into the picture or added as a
  track that players can turn on and off. The .srt file is saved next to the video.
- **📱 Create from the phone:** a 🎨 button on the phone page makes pictures and videos on the PC (with @cast names),
  shows your creations with search and ★, and shows a notice when the PC finishes a job.

### Fixed
- Extending a video made the new part far too small (a rounding mistake in the size). It now keeps the video's shape
  at about the chosen size.

## 2.11.0

### New (Image & video studio)
- **📽 Storyboard:** write one shot per line (or write an idea and press ✨ Improve prompt to get the shots). LocalMind
  makes every shot and joins them into one video. Each shot starts from the last frame of the shot before, so the
  people and places carry on. With 🎭 Cast, a Wan VACE model gets the same cast sheet in every shot, and photo → video
  models start from an opening scene that has the cast in it.
- **🎯 Video between two pictures:** you choose the first and the last frame, and the model makes the motion in between
  (Wan 2.2 I2V A14B, or the new Wan 2.1 FLF2V 14B).
- **🗣 Talking character:** a picture plus words (spoken with the default voice or one of your cloned voices) or a
  recording. The new Wan 2.2 S2V 14B model moves the lips and face to match the voice. Long speech is made in
  5-second pieces and joined, and the voice is added as the sound.
- **⏩ Extend a video:** continues any video from its last frame (right-click a video in the gallery → Extend).
- **✨ Enhance a video:** twice the size (frame by frame with an AI enlarger such as Real-ESRGAN if one is downloaded,
  otherwise a sharp plain enlargement) and / or twice the frame rate for smoother motion. Keeps the sound.
- **✨ Improve prompt:** a chat model rewrites your idea for the chosen model: tags for SDXL / SD 1.5, sentences for
  FLUX / Qwen / Z-Image, motion and camera for video, or a list of shots for a storyboard. @Names stay as they are.

### New (chat)
- **🎭 Cast in the chat:** "make a picture of @Anna at @Old harbor" or "a video of @Max running" uses the saved look.
  The description is added to the prompt. Picture models that combine pictures get the cast pictures, and for videos
  an opening scene with the cast is made first and then animated.

### Notes
- Extending a video joins only the picture: the sound of the original is not kept.
- Sharpening frame by frame with an AI enlarger is slow on long videos. Without one, Enhance takes seconds.

## 2.10.0

### New
- **🎭 Cast — characters and locations** (Image & video studio → 🎭 Cast…): save the people and places of your
  story once (a name, a short description of what must stay the same, and 2–3 pictures), then reuse them in every
  picture and video so they look the same from shot to shot.
  - Tick who and where to use, or just write **@Name** in the prompt (e.g. “@Anna walks along @Old harbor at
    sunset”). The name is replaced with its description automatically.
  - **Describe from picture** writes the description for you with a chat model that can see pictures.
  - How the cast is used depends on the model:
    - Picture models that combine pictures (Qwen-Image Edit, FLUX.2 klein, Qwen-Image 2.1): the cast pictures are
      given as references.
    - Wan VACE video models: a reference sheet with the whole cast is used.
    - Photo → video models: LocalMind first makes the opening scene with the cast (using an installed
      picture model that can combine pictures), then animates it.
    - Text → video models: the descriptions keep the characters and places consistent.

## 2.9.1

### New
- **✔ Only models that fit my GPU** (Model Manager, both the chat and the Pictures & video tab): lists only models
  that run fully on your graphics card with the file size picked for them; works together with every other
  filter (category, uncensored, search…). On a PC without a graphics card it shows everything that runs.
- More polished Model Manager: cleaner header, flat tabs with a blue underline, taller rows and roomier columns,
  quieter grid lines, tidier downloads area.

## 2.9.0

### New
- **Model pages** (Model Manager → 🎨 Pictures & video): click a model to see, like on Civitai:
  - **Sample pictures** (from the Hugging Face model card, the base model, or the matching Civitai model); hover for
    the prompt and settings, click to enlarge.
  - **The settings LocalMind uses:** steps (and ⚡ fast-mode steps), CFG, sampler, flow shift, size, video length,
    CLIP skip / v-prediction, words added to the prompt, negative prompt.
  - **What the author recommends** (steps, CFG, sampler, CLIP skip — read from the description), trigger words,
    likes, downloads, license, base model, last update, description and links to Hugging Face and Civitai.
  - The model's files with size and how each runs on your PC — click one to choose it.
- **Steps column** in the list (click it to sort).
- **🔓 Show NSFW / uncensored** switch: uncensored picture and video models appear in every list and their sample
  pictures are shown unblurred (otherwise NSFW samples are blurred until you click them). Civitai lookups use
  civitai.red when it is on.
- **More uncensored models:** 1,159 picture & video models now (173 uncensored). Repos that hold several models
  (e.g. collections of FLUX.2 klein or Chroma merges) are split into one entry per model.

## 2.8.0

### New
- **Pictures & video models in the Model Manager:** a new **🎨 Pictures & video** tab lists every picture,
  picture-editing and video model, with what each can do (create, edit, text→video, photo→video, video editing),
  the best file for your PC (or pick one, e.g. INT8 ConvRot or a GGUF size), download size, how it runs on your PC
  and popularity. Click column titles to sort; filter by type, search, or show only uncensored or installed ones;
  tick models and download them in one go.
- **About 22× more picture and video models: 775** (was 35):
  - Community **GGUF** models from Hugging Face for FLUX.1, FLUX.2 klein, Qwen-Image (2512, 2.1, Edit), Z-Image,
    Krea 2, Chroma, Anima and Wan (2.1 / 2.2 text→video, photo→video, VACE; SkyReels, FusionX, Turbo…).
  - **INT8 ConvRot** models of all those families (e.g. Krea-2 Turbo/Raw, Qwen-Image-Edit-2511 Lightning,
    FLUX.1-dev, flux.1-krea-dev, Z-Image-Turbo, Chroma, Anima, krea2 fine-tunes…).
  - Hundreds of single-file **SDXL** (incl. Pony / Illustrious) and **SD 1.5** checkpoints.
  - New base models: **FLUX.1 dev**, **Wan 2.1 T2V 14B**, **Wan 2.1 I2V 14B 480P / 720P**.
  - Each community model uses the settings and shared parts of its family, so files like the VAE and text
    encoder are downloaded once. Copies of the same file uploaded by different people are shown once.
- The Studio's "★ Best for my GPU" keeps a short list (popular models); "All models" shows everything.

## 2.7.3

### New
- **28 ready-made personas** (pick them in the Persona box): Straight to the point, Ελληνικός βοηθός, Simple Teacher,
  Tutor, Writing Editor, Email Writer, Translator, Storyteller, Copywriter, Social Media Manager, Senior Programmer,
  Code Reviewer, Data & Excel Helper, PC & Windows Helper, Planner, Business Advisor, Brainstorm Partner,
  Devil's Advocate, Chef, Fitness Coach, Travel Planner, Language Partner, Game Master, Picture Prompt Writer,
  Video Prompt Writer, Song Lyricist, Frank & Unfiltered and more. Your own personas are kept; new built-in ones
  arrive with updates, and ones you delete don't come back.

### Fixes
- After an automatic update the status bar keeps saying the new version is installed (it said "Everything is up to date").
- Checked on Windows: an old LocalMind updates itself to the latest release within about a minute of starting,
  and shows 🔄 Restart to update.

## 2.7.2

### New
- Model Manager: **click a column title** (Model, Size, Abilities, Quant, Download, On this PC, Downloads, Updated)
  to sort the list by it; click again to reverse. An arrow shows the current order. Choosing an order in the
  list box (Most popular, Newest…) goes back to that order.
- **Updates are checked at every start** (about 15 seconds after LocalMind opens, when the AI is idle):
  LocalMind itself, the AI engines and the model list.

## 2.7.1

### New
- **14× more chat models:** about 9,900 models (was 689) from 36 sources on Hugging Face: the main quantizers
  (unsloth, bartowski, LM Studio, ggml-org), the AI labs (Qwen, Google, Mistral, IBM, NVIDIA…) and popular community
  uploaders (mradermacher, MaziyarPanahi, QuantFactory, DavidAU, TheDrummer, huihui-ai…), refreshed every day.
- **★ Best that fit my GPU** shows about 3× more picks (157 instead of 54 on a 16 GB card), still only from the main
  quantizers and labs; the **🔓 Uncensored** category has its own list of up to 200.
- **Ollama-style names** in the search box: type `Qwen3.8-27B-Uncensored:iq4_xs` (or `hf.co/user/model:Q4_K_M`) and
  that model is found with that file size picked (and ticked when it is the only match).
- Typing a name searches all models, not only the best ones for your GPU.

### Fixes
- Model Manager: the toolbar wraps instead of cutting off **⟳ Update list** at the default window size.
- Dark headers in the "Available files" list; the quant column shows its choices when clicked.

## 2.7.0

### New look
- **Cleaner, easier main window:**
  - Top bar holds only what the AI is (model, persona) and the big features (🎨 Pictures & video, 🎵 Music & voice, 📱 Use on phone).
  - Everything about the next message sits in one **message box**: 📎 Attach (document, picture or any file),
    📝 Prompts, and clear on/off options 💭 Think first, 🌐 Web search, 📚 My documents, 🖼 Picture mode.
  - Send turns into Stop while the AI writes; Talk, speak, retry and clear sit next to it.
  - Every button explains itself when you point at it.
- **Welcome screen:** three simple steps on first start; once a model is ready, one-click ideas
  (write, explain, summarize, make a picture, a video or a song).
- Modern dark theme everywhere: dark title bars, menus, drop-down lists and scrollbars; calmer status bar; tidy sidebar.
- The window fits small screens, and the top bar and message options shorten their names on narrow windows.

### Automatic updates for everything
- **LocalMind installs its own updates** in the background and uses them from the next start
  (or press 🔄 Restart to update). You can turn it off in Tools → Settings → Chat → Updates.
- The AI engines (llama.cpp, stable-diffusion.cpp, whisper.cpp, FFmpeg) and the model list are checked every day
  and updated when the AI is idle.
- Help → **Update everything now**.

## 2.6.1

### New
- **Uncensored pictures and video:** new **🔓 Uncensored** list in the Studio (next to *Best for my GPU* / *All models*):
  - Pictures: Chroma1-HD and Chroma1-Flash (FLUX-based), RealVisXL V5 (photo), Pony Diffusion V6 XL, NoobAI-XL 1.1 (anime),
    Realistic Vision V6 (SD 1.5, runs on 4 GB GPUs).
  - Video: Wan 2.2 I2V Uncensored (animate a photo; reuses your Wan 2.2 I2V files and adds a small LoRA),
    NSFW Wan 14B (text to video), Wan 2.2 VACE Fun Uncensored (video editing).
  - Pony and NoobAI add their quality tags to your prompt automatically; ⚡ Lightning/LCM fast mode on the SDXL and SD 1.5 ones.
- **Videos from the chat:** say *"generate me a video of…"* (or *"φτιάξε μου ένα βίντεο…"*) and the video appears in the chat,
  on the PC and on the phone (MP4). Attach a photo to animate it.
- **Pictures and videos are made when you plainly ask**, even with small chat models that used to answer *"I can't make images"*.
  Questions like *"how do I make a video in Premiere?"* still get a normal answer.

### Fixes
- Model Manager: the 🔓 Uncensored category was empty in *★ Best that fit my GPU* — it now shows the best uncensored chat models that fit your GPU.

## 2.6.0

### New
- **New LocalMind icon** (windows, taskbar, tray) and logo.
- **The AI uses tools by itself:** ask "draw me…", "make a song about…" or something that needs current information,
  and the chat model draws, composes or searches the web on its own (Settings → Chat → AI tools).
- **Voice conversation** (🎙 Talk): talk hands-free; the AI answers out loud and listens again.
- **Read answers in an AI voice** — your own cloned voice too (Settings → Web & voice → AI reading voice).
- **Saved voices:** keep cloned voices by name in the Music & voice studio and reuse them anywhere.
- **Video soundtrack:** right-click a video → add AI music or a voice-over → MP4.
- **Studio:**
  - New tasks: *Copy a pose*, *Copy layout / depth* (SDXL ControlNet Union with automatic depth, or editing models),
    *Sketch → picture*, *Restore an old photo / fix faces*, *Remove the background* (transparent PNG).
  - Make up to 4 variations at once; jobs queue up so you can keep adding.
  - Style presets (photo, cinematic, anime, watercolor…).
  - Every result remembers its settings: right-click → *Reuse these settings*.
  - 📝 *Describe picture* writes a prompt from a picture (needs a chat model that can see).
- **Phone page gets everything:** pictures in chat (🖼 picture mode, also edits a photo you send), songs and videos play,
  🎤 voice input, 🔊 read aloud. The AI's own tools work from the phone too.
- **Memory monitor** in the status bar: graphics memory, RAM and what is loaded; click to free memory.

### Fixes
- Files already on disk under a renamed Hugging Face folder are reused instead of downloaded again.
- Painted-area edits blend in smoothly; everything outside the painted area stays exactly as it was. The brush is faster.
- Before downloading a picture, video, voice or music model, LocalMind shows the graphics memory and RAM it needs
  and warns if this PC is too small. Civitai files that need an account are marked before you install them.
- The AI engines (llama.cpp, stable-diffusion.cpp, FFmpeg) update themselves every few days when idle
  (Settings → Chat → Updates).

## 2.5.0

### New
- **Choose what LocalMind does:** on first start (and in Settings → Chat → Extra abilities) pick *Chat only*,
  *Pictures & video* and/or *Music & voice*. Abilities that are off are hidden and download nothing.
- **Picture editing** in the studio — pick a task at the top:
  - *Edit a picture*: describe the change ("make it night", "remove the car"). New dedicated editors:
    **Qwen-Image Edit 2511** (GGUF + INT8 ConvRot) and **FLUX.1 Kontext**; FLUX.2 klein and Qwen-Image 2.1 edit too.
  - *Change part of a picture*: paint the area with a brush, only that part changes.
  - *Combine pictures*: up to 3 reference pictures ("the person from picture 1 in the room from picture 2").
  - *Restyle* and *Enlarge 4×* (Real-ESRGAN, 4x-UltraSharp, anime upscaler).
- **Video editing:** restyle or change your own video (MP4, MOV, MKV…) while keeping its motion, with
  **Wan VACE** 1.3B / 14B / Wan 2.2 VACE Fun A14B. Also **LTX-2.3** (video *with sound*). Save results as MP4.
- **⚡ Fast mode everywhere:** Lightning / Turbo / LCM / CausVid speed-up LoRAs are added automatically for SDXL,
  SD 1.5, Qwen-Image (2.1, 2512, Edit 2511), FLUX.1 Kontext and all Wan video models (4–8 steps instead of 20–50).
- **Your LoRAs:** 🧩 LoRAs in the studio. Add files or drop them in `Models\Loras`; the model family and
  **trigger words** are read from the file and can be edited; trigger words are added to your prompt automatically.
- **Civitai:** search civitai.com (or civitai.red, 18+) for LoRAs and checkpoints by model family, see previews,
  install with one click. LoRAs go to `Models\Loras` with their trigger words; checkpoints (SDXL / Pony /
  Illustrious, SD 1.5, FLUX, Z-Image, Qwen-Image, Krea 2, Anima) appear in the studio as ⭐ models.
  An optional Civitai API key enables downloads that need an account.
- **Music & voice studio** (🎵), using the same llama.cpp engine:
  - Speech in 23 languages including **Greek** (Chatterbox Multilingual), plus Qwen3-TTS, VoxCPM2 (voice design),
    Fish Audio S2 Pro and Chatterbox Turbo.
  - **Voice cloning** from a short recording (record with 🎤 or pick a file; Whisper can write the words for you).
  - **Songs with vocals** from a style and lyrics: YuE2 3B and MiniMax Music 3.
- Stable Diffusion 1.5 added (runs on 4 GB GPUs).
- 🖼 Image in chat: an attached photo is now edited (or restyled) instead of ignored; uses your LoRAs and ⚡ Fast.

## 2.4.0

### New
- **Image & video studio** (🎨 Create, or Tools → Image & video studio): make pictures and short videos on your own PC.
  15 model families: Z-Image Turbo / base, FLUX.2 klein 4B / 9B, Qwen-Image 2.1 / 2.1 Turbo / 2512, Krea 2 Turbo,
  Anima (anime), FLUX.1 schnell, Stable Diffusion XL, and video with Wan 2.2 TI2V 5B, Wan 2.1 T2V 1.3B and
  Wan 2.2 T2V / I2V A14B.
- Each model has several sizes: GGUF quants (Q2–Q8) and **INT8 ConvRot** builds, which are close to full quality
  and fast on NVIDIA RTX cards (20-series and newer).
- **Best for my GPU** (the default list) shows only models that fit your VRAM and picks the right size for each.
  *All models* shows everything, marked green / yellow / red.
- One click downloads the model with its VAE and text encoder into `Models\Images`. The image engine
  (stable-diffusion.cpp, CUDA / Vulkan / CPU) installs itself into `Engine\sd`.
- Text-to-image, image-to-image (with strength), reference image editing for models that support it,
  text-to-video and image-to-video. Results go to the `Outputs` folder and show in a gallery.
- **🖼 Image in chat:** turn on the 🖼 Image switch and your message becomes a picture right in the conversation.
  The chat model first turns your words (Greek too) into a detailed English prompt. An attached photo becomes the
  starting image. Choose the model in Tools → Image in chat.
- **Shares one graphics card:** before drawing, LocalMind waits for any running answer, unloads the chat model if both
  don't fit in VRAM, runs the image model, and reloads the chat model on your next text message. You can also choose
  to always unload it or to keep it loaded (Tools → Image in chat → Graphics card memory).
- INT8 ConvRot files that leave out the rotation group size are fixed automatically after download, so
  stable-diffusion.cpp can load them (ComfyUI's default, 256, is written in).

## 2.3.0

### New
- **Greek interface:** menus, windows, buttons, messages and the chat view are available in Greek
  (Settings → Chat → Interface language; "auto" follows Windows).
- **Compare models:** Tools → Compare models… asks 2–3 models the same question and shows the answers side by side,
  with speed, total time and time to the first word.
- **Faster generation:** speculative decoding gives the same answers, produced faster. Models that provide an
  MTP speed-up file download it automatically and use it. Other models use n-gram drafting, which needs no extra file.
  Can be changed in Settings → Built-in engine → Faster generation.

## 2.2.0

### New
- **Chat with your documents:** in Tools → My documents, add folders or files (PDF, Word, text, Markdown, HTML, code…)
  and press *Index now*. Turn on **📚 Docs** and answers use your files and cite them, for example "[1] report.pdf, p. 3".
  A small embedding model (EmbeddingGemma, 318 MB) is downloaded on first use. It understands meaning across
  languages, so a Greek question finds English notes.
- **Web search:** turn on **🌐 Web** for current information with linked sources. DuckDuckGo needs no key and falls back
  to Wikipedia automatically. Brave Search (free key) and SearXNG are also supported (Settings → Web & voice).
- **Voice input:** **🎤 Speak** records your microphone, and Whisper turns it into text offline. It uses large-v3-turbo
  on NVIDIA GPUs and small elsewhere, and the language is detected automatically, Greek included.
- **Read aloud:** 🔊 Read under each answer, or Tools → Read answers aloud. Uses Windows voices and switches
  to a Greek voice for Greek text.
- The phone page has 📚 and 🌐 switches too.

## 2.1.0

### New
- **Fully portable:** the engine goes in `Engine\`, models in `Models\`, and settings, chats, personas and prompts
  in `Data\`, all next to `LocalMind.exe`. Existing data is moved or copied there automatically.
- **Math rendering:** formulas display properly (KaTeX, embedded, works offline), in the desktop app and on the phone page.
- **Auto-update:** checks GitHub Releases daily (and from Help → Check for updates) and updates in one click.
- **Auto context size:** each model gets the largest context that fits in VRAM (minimum configurable).
  The chosen size is shown when the model loads.
- **Speed test:** Model Manager → Installed → ⚡ Speed test measures generation speed, reading speed, load time
  and context for each model.
- **Tray icon and quick-ask hotkey:** press Ctrl+Alt+Space (changeable) anywhere to ask a question in a small window.
  Minimizing (or optionally closing) the window keeps LocalMind in the tray.
- **Prompt library:** the 📝 Prompts button inserts saved prompts, and `{text}` is replaced by what you typed.
  Several useful prompts are included.
- **Chat folders:** filter the chat list by folder, and right-click a chat → Move to folder.

### Improved
- Release builds publish only `LocalMind.exe`.

## 2.0.0

### New
- **Built-in llama.cpp engine.** The app installs and updates the right build for
  the GPU (CUDA 12/13, Vulkan, ROCm, CPU) and runs it hidden on 127.0.0.1. The engine is shut down when the app
  closes, even after a crash.
- **Model Manager** (Ctrl+M):
  - about 700 GGUF models, refreshed from Hugging Face every day, with a built-in copy for offline use;
  - by default only the best models that fit in VRAM are shown;
  - automatic quantization choice;
  - a download queue that resumes and checks SHA-256;
  - a recommend button, search across all of Hugging Face, an installed-models tab and GGUF import.
- **LAN sharing:**
  - a mobile chat page with a QR code login and PIN;
  - an OpenAI-compatible `/v1` API;
  - brute-force lockout;
  - a button to add a firewall rule.
- **Settings window:** backend choice, engine variant, context size, GPU layers, KV-cache type, parallel chats,
  unload when idle, models folder, Hugging Face token.
- Paste images and files with Ctrl+V, drag and drop, Esc to stop, rename chats with F2, image thumbnails,
  a copy-answer button, and the model and tok/s under each answer.

### Improved
- Chat history is cached in memory instead of re-reading every file after each message.
- Opening a chat renders it in one script call.
- Streaming re-render rate adapts to answer length.
- highlight.js is embedded, so it works offline.
- Large images are downscaled, and old images are dropped from the context.
- Settings and history are saved atomically.

### Security
- Raw HTML in model output is no longer rendered in the chat view.
