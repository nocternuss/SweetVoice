# SweetVoice

A floating Windows subtitle overlay that translates live audio from games, Discord, browsers, meetings, or your microphone — without joining calls as a bot and without needing any API keys.

Speech recognition runs locally on your **GPU (Vulkan — NVIDIA, AMD, or Intel)** with automatic CPU fallback using Whisper (`ggml-base-q5_1`), bundled right inside a single portable executable.

![Overlay screenshot](docs/overlay.png)

## Download

Download **`SweetVoice.exe`** from the [latest release](https://github.com/nocternuss/SweetVoice/releases/latest) and run it directly on Windows 10 or 11 (x64).

> **Windows SmartScreen note:** SweetVoice is an open-source build without a paid code-signing certificate, so Windows Defender SmartScreen may show *"Windows protected your PC"* on first launch. Click **More info → Run anyway**, verify `SHA256.txt`, or build from source below.

> **Why is `SweetVoice.exe` ~149 MB?**
> Everything is packed into one standalone file so it runs on a fresh PC with zero setup:
> - `~57 MB` — quantized Whisper AI model (`ggml-base-q5_1.bin`)
> - `~50 MB` — self-contained .NET 10 + WPF runtime
> - `~42 MB` — `whisper.cpp` Vulkan GPU + CPU engines and VC++ runtime DLLs

## What it does

- **Vulkan GPU acceleration + 3 local model tiers:** automatically runs Whisper on NVIDIA, AMD, or Intel GPUs (with automatic CPU fallback). Switch between built-in **Base (57 MB)**, **Small (181 MB)**, or **Large v3 Turbo (547 MB, GPU)** inside Settings — with 1-click download and 1-click delete.
- **Zero-jump live streaming (`LocalAgreement-2`):** stabilizes rolling partial words so captions glide forward without flickering backwards.
- **Smart sentence stitching:** merges mid-sentence pauses from the same speaker into one natural, fluent translation instead of two broken fragments.
- **Multi-speaker audio & 6D voice fingerprinting:** 110–3600 Hz speech-band VAD skips explosions, bass thumps, and keyboard clicks; RMS-blended AGC protects quiet voices; 6D pitch + formant clustering separates speakers (`S1`–`S4`) even offline.
- **Dual-channel capture (System + Mic) with echo suppression:** translate Discord, Zoom, Meet, a browser, or a game AND your own mic (`You` label) together, with rolling acoustic bleed gating and lexical echo filtering.
- **Windows 11 Acrylic glass & quick presets:** hardware-composited DWM Acrylic blur, smooth row entrance animations, 1-click app-audio lock (lock directly onto Discord or a browser), and built-in presets (*Gaming / Discord*, *YouTube / Media*, *Meeting / Call*).
- **Click-a-word dictionary, Anki export, Quick Reply & Meeting Brief:** click any word in the original line for an instant popup + save to Vocabulary (`.csv` Anki export), reply in your language with auto-clipboard copy, or generate a structured meeting brief offline.

<p align="center">
  <img src="docs/settings.png" alt="Engines & Local AI Models" width="660" />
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

Local Whisper runs completely free and offline. If you want cloud streaming or LLM refinement, open **Engines & AI → Pro / Cloud Speed Boost** and add a key for Deepgram Nova-3, Soniox Realtime, Groq, DeepL, or Gemini. Keys are encrypted locally with Windows DPAPI (`%APPDATA%\SweetVoice\settings.json`).

## Building from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download) on Windows x64.

```powershell
# Run the test suite
dotnet run --project Checks/Checks.csproj -c Release

# Build a single-file executable (place ggml-base-q5_1.bin in work/ to embed it)
dotnet publish work/CanliCeviri.csproj -c Release -r win-x64 --self-contained true -p:SelfContained=true -o publish
```