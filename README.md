# SweetVoice

A floating Windows subtitle overlay that translates live audio from games, Discord, browsers, meetings, or your microphone — without joining calls as a bot and without needing any API keys.

Speech recognition runs locally on your CPU using Whisper (`ggml-base-q5_1`), bundled right inside the executable.

![Overlay screenshot](docs/overlay.png)

## Download

Download **`SweetVoice-v1-win-x64.zip`** from the [latest release](https://github.com/nocternuss/SweetVoice/releases/latest), unzip it, and run `SweetVoice.exe` on Windows 10 or 11 (x64).

> **Windows SmartScreen note:** SweetVoice is an open-source build without a paid code-signing certificate, so Windows Defender SmartScreen may show *"Windows protected your PC"* on first launch. Click **More info → Run anyway**, verify the hash against `SHA256.txt` on the release page, or build it yourself from source below.

> **Why is the archive ~104 MB (`SweetVoice.exe` ~112 MB)?**
> Everything runs out of one unzipped folder on a fresh PC with zero setup and no self-extracting SFX packer:
> - `~57 MB` — quantized Whisper AI model (`ggml-base-q5_1.bin`)
> - `~50 MB` — self-contained .NET 10 + WPF runtime
> - `~5 MB` — `whisper.cpp` and VC++ runtime DLLs

## What it does

- **Multi-speaker audio pipeline:** RMS-blended transient-immune AGC prevents loud voices or game explosions from crushing quieter talkers; spectral speech gating skips pure bass/static noise; local pitch clustering separates speakers (`S1`, `S2`) even offline without API keys.
- **Dual-channel capture (System + Mic):** listen to Discord, Zoom, Meet, a browser, or a game AND your own microphone at the same time — with echo-leak gating and your lines labeled `You`.
- **Click-a-word dictionary & Anki export:** click any word in the original subtitle line for an instant translation popup, save it to your Vocabulary tab, and export to Anki (`.csv`).
- **Quick-reply translator:** open the reply bar at the bottom of the overlay, type in your language, press Enter — it translates into the conversation language and copies straight to your clipboard.
- **One-click meeting brief:** click `Summarize` in the Notes drawer for a structured summary (uses Groq/Gemini if configured, or builds a clean local brief offline).
- **17 source languages + automatic English handling:** mixed English words inside French, Turkish, German, etc. are understood naturally. Picking **English** uses a dedicated English-only pipeline.
- **Custom names & terms:** add friends' names or jargon so speech recognition gets them right.
- **Clean overlay modes:** switch between **Feed** and **Cinema** (auto-hiding minimal captions), click any speaker label to rename them, toggle translation-on-top, snap to screen edges, or switch between Carbon, Cinema Glass, and High Contrast themes.
- **Auto-update check:** checks GitHub Releases on startup and notifies you when a new build is out.

<p align="center">
  <img src="docs/settings.png" alt="Settings window" width="660" />
</p>

<p align="center">
  <img src="docs/appearance.png" alt="Appearance preview" width="660" />
</p>

## Hotkeys

| Key | Action |
| --- | --- |
| `F8` | Show / hide overlay |
| `F9` | Pause / resume |
| `F10` | Toggle click-through lock |

## Optional cloud engines

Local Whisper runs completely free and offline (you can also download `ggml-small-q5_1` inside Settings → Engines & AI for higher accuracy).

If you want faster streaming or cloud diarization, open **Engines & AI → Pro / Cloud Speed Boost** and add a key for Deepgram Nova-3, Soniox Realtime, Groq, DeepL, or Gemini. Keys are stored locally encrypted with Windows DPAPI (`%APPDATA%\SweetVoice\settings.json`).

## Building from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download) on Windows x64.

```powershell
# Run the test suite
dotnet run --project Checks/Checks.csproj -c Release

# Build a single-file executable (place ggml-base-q5_1.bin in work/ to embed it)
dotnet publish work/CanliCeviri.csproj -c Release -r win-x64 --self-contained true -p:SelfContained=true -p:PublishSingleFile=false -o publish
```
