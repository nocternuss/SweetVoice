# CanliCeviri

A floating Windows subtitle overlay that translates live audio from games, Discord, browsers, or your microphone.

It works without any API keys or extra installers. Speech recognition runs locally on your CPU using Whisper (`ggml-base-q5_1`), which is bundled inside the executable.

![Overlay screenshot](docs/overlay.png)

## Download

Grab `CanliCeviri.exe` from the [latest release](https://github.com/nocternuss/CanliCeviri/releases/latest) and run it directly on Windows 10 or 11 (x64).

> **Why is the `.exe` ~112 MB?**
> Everything is packed into one standalone file so it runs on a fresh PC with zero setup:
> - `~57 MB` — quantized Whisper AI model (`ggml-base-q5_1.bin`)
> - `~50 MB` — self-contained .NET 10 + WPF runtime
> - `~5 MB` — `whisper.cpp` and VC++ runtime DLLs

## What it does

- Captures all system audio, a single app (Discord, Chrome, Roblox, etc. via Windows process loopback), an output device, or your microphone.
- Translates across 17 source languages (Auto, English, French, Turkish, German, Spanish, Russian, Italian, Portuguese, Dutch, Swedish, Romanian, Hindi, Polish, Japanese, Korean, Arabic).
- Handles mixed English words inside non-English speech automatically. Selecting **English** switches to a dedicated English-only pipeline.
- Lets you add custom names or terms (friends' names, callouts, jargon) so speech recognition doesn't mangle them.
- Two overlay layouts: **Feed** (rolling conversation with speaker labels) and **Cinema** (auto-hiding minimal captions).
- Click any speaker tag (`S1 · FR`) to rename them for the session, click a line to copy it, or search the transcript drawer.
- Supports **Translation on top** or **Original on top**, screen-edge snapping, and 3 visual themes (Carbon, Cinema Glass, High Contrast).
- Checks GitHub Releases on startup and notifies you when a newer version is out.

<p align="center">
  <img src="docs/settings.png" alt="Settings window" width="440" />
</p>

## Hotkeys

| Key | Action |
| --- | --- |
| `F8` | Show / hide overlay |
| `F9` | Pause / resume |
| `F10` | Toggle click-through lock |

## Optional cloud engines

Local Whisper works offline out of the box (and you can optionally download `ggml-small-q5_1` inside Settings for better French/multilingual accuracy).

If you want lower streaming latency or speaker diarization, open **Pro / Cloud Speed Boost (Optional)** in Settings and add a key for any of:

- Deepgram Nova-3 (streaming + diarization + live keyterms)
- Soniox Realtime
- Groq Whisper v3 Turbo + Llama
- DeepL / Gemini

API keys are stored locally encrypted with Windows DPAPI (`%APPDATA%\CanliCeviri\settings.json`) and never leave your machine except to the provider you configure.

## Building from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download) on Windows x64.

```powershell
# Run the test suite
dotnet run --project Checks/Checks.csproj -c Release

# Build a single-file executable (put ggml-base-q5_1.bin in work/ to embed it)
dotnet publish work/CanliCeviri.csproj -c Release -r win-x64 --self-contained true -p:SelfContained=true -o publish
```
