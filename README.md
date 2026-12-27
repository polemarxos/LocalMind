<p align="center"><img src="docs/brand/social-preview.png" alt="LocalMind" width="760"></p>

# LocalMind

LocalMind is a Windows app for running AI on your own PC. It does chat, pictures, short videos, songs and voice,
and it works without internet once the models are downloaded. You don't need an account or a cloud service, and
you don't have to install Python or anything else.

You download one exe, pick a setup that suits your graphics card, and that's it.

## Screenshots

<p align="center">
  <img src="docs/screenshots/chat.png" alt="LocalMind chat window" width="820"><br>
  <em>The chat: write, explain, summarize, or make a picture, a video or a song.</em>
</p>

<p align="center">
  <img src="docs/screenshots/model-manager.png" alt="LocalMind Model Manager" width="820"><br>
  <em>The Model Manager: models from Hugging Face, with what fits on your graphics card.</em>
</p>

## What it does

**Chat.** Runs GGUF models with [llama.cpp](https://github.com/ggml-org/llama.cpp). The Model Manager lists
thousands of models from Hugging Face and by default shows only the ones that fit in your VRAM. Chat supports
attachments (images, a ZIP or folder of pictures, PDFs, text), documents with page citations, web search, thinking models, personas, folders
and search. You can also press Ctrl+Alt+Space from anywhere for a quick question.

**Pictures and video.** These use [stable-diffusion.cpp](https://github.com/leejet/stable-diffusion.cpp), with
models like Z-Image, FLUX.2 klein, Qwen-Image, Krea 2 and Wan 2.x. You can edit pictures, upscale them, use LoRAs,
and turn a picture into a video. Longer videos are made by extending and merging clips.

**Music and voice.** Songs with vocals, speech in many languages (Greek included) and voice cloning from a short
recording. A song can be sung in a cloned voice. Songs export to MP3 or MP4. VoxCPM2 is the recommended voice model in
the 8, 12 and 16 GB setups.
No recording is needed for plain speech: "say this: Good morning" (or "πες αυτό: Καλημέρα") makes up a
voice and keeps it the same from the first word to the last, and you can save it by name to use again.
Cues in brackets such as `[whisper]`, `[sad]` or `[pause]` set the tone. When they change in the middle of a text and
VoxCPM2 is downloaded, each part gets its own tone while the voice stays the same; with Fish S2 Pro alone, the first
cue sets the tone for the whole text.
Type `[` in the chat box for a list of cues: who speaks (`[woman]`, `[old man]`…), tones (`[whisper]`, `[sad]`…) and
breaks (`[pause]`). A voice cue at the start, or "say in a woman's voice: …", chooses who speaks.
**🎵 Music mode / 🗣 Voice mode** (next to 🖼 Picture mode) send the message straight to the music or voice model,
without the chat model: for music the first line is the style and the rest the lyrics; for voice the text is spoken
exactly as written.

**From the chat.** You can ask for something like "make a picture of a lighthouse, then a video from it". The
AI runs each step and unloads the chat model in between so the GPU has room. Every result shows up in the chat as
soon as it's ready, along with the total time it took. Before several steps run, a small window lists them so you
can untick any you don't want.

**🔍 Zoom by words.** Attach a photo and write what to zoom in on: "zoom in on the moon", "ζούμαρε τον άνθρωπο με
το μαύρο σακάκι", "enhance the license plate". A vision model (Qwen2.5-VL, the same files the picture edit model
uses) finds it and marks it on the photo; the real part of the photo is cut out, enlarged 4× or 8× and cleaned with
4x-Nomos8kSC, and faces are repaired with CodeFormer. When it can't find it, or you write "I'll show you", a window
opens where you drag a frame around it with the mouse ("show me first" lets you check its frame before it zooms).
"No, the left one" corrects the last zoom. Every zoom first passes through the picture edit model, which draws in
fine detail, so small faces, letters and numbers may not be exactly as they were.

**Many pictures at once.** Attach several pictures, a ZIP of pictures or a whole folder, and say what to do with
them: "remove the background from all of them", "make them black and white", "put them on a beach". The same
change is made to each picture, one after another, and the results appear side by side in the chat as they come,
with a **📦 Save all as ZIP** button (each file keeps its picture's name). Removing the background (of one picture too, or of one made earlier in the chat) uses BiRefNet on
the processor: the full model (cleaner hair and edges) on PCs with 16 GB of RAM or more, the small one on others.
Any other change goes to the picture edit model. Phone photos stored sideways are turned upright first.

**🎬🎵 Music videos.** Attach a song and write "make a music video for this song" (or "φτιάξε μουσικό βίντεο
για αυτό το τραγούδι"), and attach pictures for its heroes and places if you like. LocalMind finds the tempo and
beats, listens to the words, has the chat model write a short story about the song in scenes on the beat (about 7 s
each, at most 40), makes every scene a picture and then a clip with your video model, and cuts the clips to the
music under the whole song. You choose at the start: automatically, or the story first (change any scene, picture
or the look before it starts). Add "with lyrics" for the words in the picture, "vertical" for phones,
"automatically" or "show me the story first" to skip the question. A 3–4 minute song takes about an hour.
A picture of a person gives the hero's look; the story takes them to other places that fit the song. Short clips
are slowed or played back and forth to fill their scene, so the video always lasts as long as the song.
**🎤 Lip sync:** write that the hero sings ("she sings it") and attach a picture of the singer. With a MiniMax H3
reference model, the voice is taken out of the song and the singer's lips move with the words in the sung scenes.

**🔍 Enlarging pictures with real detail.** When you ask for a bigger picture ("10 MP") or press Library → Enlarge,
4x-Nomos8kSC enlarges it and SeedVR2 then cleans it at its final size and gives it sharp detail (7B Sharp on
graphics cards with 11 GB or more, 3B on smaller ones, downloaded the first time). Without a graphics card only
4x-Nomos8kSC is used. Videos are still enlarged with Real-ESRGAN.
To enlarge a photo you have, attach it and write "upscale this photo", "enlarge the picture 2x", "μεγέθυνε την
εικόνα" or "κάν' την 20 MP" (4× by default, at most 16 MP unless you ask for megapixels). "Zoom in on the moon"
or "μεγέθυνε το φεγγάρι" is still a zoom on that part. Add "enhance", "improve" or "βελτίωσε" ("enhance image and enlarge to 12 MP") and
the picture edit model goes over it first.

You can name your saved profiles in the message, and ask for more than one of a kind. For example: "a picture of
a castle with the Krea 2 profile, the same prompt with Qwen 2.1, and a 4-second video for each picture". That
makes two pictures, one with each profile, then a video from each of them. The caption under every result says
which profile made it.

Under every result there are buttons to make it again. **📝 Prompt** shows the exact prompt, model, size, steps,
seed and LoRAs it was made with, so you can copy them or send them to the chat to change and send again. Videos
can be made again with a new seed or with **📌 Keep seed**.

**Saving results.** Under every picture, video and song there are buttons to save it straight to your Downloads
folder (songs as MP3, MP4 or WAV) or somewhere else. Any answer can be exported too: ask it to summarize a document
you attached, then press Export and save the summary as PDF, Word, LibreOffice Writer or RTF. Tables in an answer
go to Excel, LibreOffice Calc or CSV. Word, Writer and RTF use [pandoc](https://pandoc.org), which is downloaded the
first time you need it.

**Characters and the Library.** Save a character with a look and a voice, then call it in the chat with
`@name`. Typing `@` shows a list of your characters, locations and voices to pick from. In a video, each
character speaks with their own voice where the video model supports it (MiniMax H3 takes one reference voice per
video). Everything you generate goes to the Library, together with the prompt that made it.

**LoRAs.** Browse and download LoRAs from Civitai, with their trigger words read for you. The gallery has a
⭐ Recommended list for action video. LoRAs start at strength 1.

**Setups.** File → Export my setup saves the list of your models, LoRAs and profiles with their download links.
On another PC, File → Import a setup shows that list (what's already there, what's too big for that graphics card)
and downloads the rest.

**Phone and other PCs.** Turn on Share on network and scan the QR code to use the chat from your phone. There's
also an OpenAI-compatible `/v1` API, so other apps on your network can use your GPU.

**Backup.** File → Backup saves your chats, settings, characters and API keys into one file. Models and LoRAs
are not included, only their download links. When you restore the backup on another PC, they download again
by themselves.

## First start

The first time you run it, LocalMind suggests a set of models for your PC before the main window opens:

- It picks 8, 12 or 16 GB setups based on your VRAM and RAM.
- On AMD and Intel cards it uses Vulkan builds and models that run well there. NVIDIA cards get CUDA 12, or CUDA 13
  on RTX 50 cards.
- You choose **Standard** (the default) or **Uncensored**. Uncensored asks you to confirm you're 18 or older.
- All of it downloads from Hugging Face, so you don't need a Civitai account.

If you want to pick models yourself, press **Set up myself** to go straight to the Model Manager. If you close
the window, LocalMind exits and shows it again next time.

## Requirements

- Windows 10 or 11, 64-bit
- [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) (already part of Windows 11)
- A GPU with 8 GB of VRAM or more for pictures and video. Chat works on smaller cards, and on the CPU if you
  stick to small models.
- Plenty of disk space. One model is usually somewhere between 2 and 30 GB.

## Getting started

1. From [Releases](https://github.com/polemarxos/LocalMind/releases) download `LocalMind-x64-Setup-x.y.z.exe` and run it (only for you, no administrator needed; pick a drive with room for the models). Or take `LocalMind-win-x64.zip` and unzip it into a folder of its own.
2. Put it in its own folder, for example `D:\LocalMind`, and run it.
3. Choose a setup and wait for the downloads. A small progress bar at the bottom of the window shows how far
   along they are.
4. Pick a model from the toolbar and type. Ctrl+Enter sends.

LocalMind updates itself at the start, refreshes the model list on its own and tells you when an engine has a new version.

## Updates

At the start LocalMind only checks for a new version of itself, so it opens quickly. The engines are checked
after the window opens and then every 6 hours: when one has a new version, a notice in the chat offers **Update now**
(a 🔄 button at the top stays until you install it). The model list is refreshed in the background.

**Help → Check for updates** opens a window straight away with everything it checks: LocalMind, each engine (chat,
pictures and video, speech, FFmpeg, document export), the model list and your downloaded models. Each line shows
whether it's being checked, downloading (with a percentage), up to date, updated (old → new version) or failed.
Every line has a **changelog ↗** link. When an engine was just updated, the list of what changed in it is shown
under the list, read from GitHub. **Update now** in the notice opens the same window.

The picture and video engine is built for CUDA 13 by GitHub Actions every day from the newest stable-diffusion.cpp
release, so you never have to compile anything. A new engine is tested the first time it's used. If it fails,
LocalMind goes back to the version that worked.

**Models → 🔄 Model updates** checks whether the models and LoRAs you downloaded have a newer version on
Hugging Face or Civitai. It shows what it found and lets you choose. An update replaces the old file, so it
doesn't take twice the space. **Models → 🧹 Disk space** lists your models by size and when you last used them,
so you can delete the ones you don't need.

**Help → About** shows the version of LocalMind and of each engine, with links to GitHub, the changelog and the
page for reporting a problem. **Copy details** copies all of this for a bug report.

## If something goes wrong

When a step fails, LocalMind stops the rest of the request and writes what happened to `Data\Logs\failures.log`.
**Help → Copy diagnostics** copies your PC details, the engine versions and the last few failures, ready to paste
into a bug report. It leaves out API keys and chats.

Engine files that go missing (antivirus software sometimes removes them) are reinstalled at the next start. If a
new engine version fails on your PC, LocalMind goes back to the last version that worked. To avoid surprises
altogether, tick *Stay on the engine versions that work on this PC* in Settings.

## Phone access

Go to Tools → Share on network, tick the box and scan the code. Firewall notes and API examples are in
[docs/LAN-SHARING.md](docs/LAN-SHARING.md).

## Building

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download). Then run:

```bat
build.bat
```

That gives you a single `publish\LocalMind.exe`. `LocalMind.slnx` opens in Visual Studio 2026 as well.

| Path | Contents |
|---|---|
| `src/LocalMind/` | The app (VB.NET, WinForms, .NET 10) |
| `src/LocalMind/Resources/` | Model catalogs, setups, translations, phone web page |
| `setups/` | The recommended 8, 12 and 16 GB setups |
| `tests/LocalMind.Harness/` | Console tests for the engine, catalog, downloads and LAN server ([how to run](tests/README.md)) |
| `tools/build_catalog.py` | Rebuilds the model catalog from Hugging Face |
| `docs/` | [Architecture](docs/ARCHITECTURE.md), [LAN sharing](docs/LAN-SHARING.md) |

## Where files go

Everything is stored next to the exe, so you can move the folder to another PC or a USB stick:

```
LocalMind\
├─ LocalMind.exe
├─ Engine\    llama.cpp, stable-diffusion.cpp, whisper.cpp, FFmpeg — downloaded automatically
├─ Models\    your models (you can move this in Settings)
├─ Outputs\   pictures, videos and songs
└─ Data\      settings, chats, characters, profiles
```

If the folder isn't writable (for example under `C:\Program Files`), LocalMind uses `%AppData%\LocalMind` and
`%LocalAppData%\LocalMind` instead. A normal folder on a drive with lots of free space is the better choice.

## Releases

Releases are built by GitHub Actions. Run **Actions → Build → Run workflow** with a version like `v2.27.0`, or
push a tag with that name. Changes are listed in [CHANGELOG.md](CHANGELOG.md).
