# SweetVoice

A floating Windows subtitle overlay that translates live audio from games, Discord, browsers, meetings, or your microphone — without joining calls as a bot and without needing any API keys.

Speech recognition runs locally on your **GPU (Vulkan — NVIDIA, AMD, or Intel)** with automatic CPU fallback using Whisper (`ggml-base-q5_1`), bundled right inside a single portable executable.

![Overlay screenshot](docs/overlay.png)

## Download

Download **`SweetVoice.exe`** from the [latest release](https://github.com/nocternuss/SweetVoice/releases/latest) and run it directly on Windows 10 or 11 (x64).

> **Windows SmartScreen / Smart App Control note:** SweetVoice is an open-source build currently awaiting code-signing approval. On Windows 11 with Smart App Control enabled or SmartScreen, verify `SHA256.txt` or build from source below.

> **Why is `SweetVoice.exe` ~125 MB?**
> Everything is packed into one standalone file so it runs on a fresh PC with zero setup:
> - `~57 MB` — quantized Whisper AI model (`ggml-base-q5_1.bin`)
> - `~50 MB` — self-contained .NET 10 + WPF runtime
> - `~18 MB` — `whisper.cpp` Vulkan GPU + CPU engines and VC++ runtime DLLs

## What it does

- **4 Adaptive Overlay Layouts (`Feed`, `Cinema`, `Island`, `Netflix`):** switch instantly between full transcript feed, minimal 2-line cinema glass, **Dynamic Island** (collapses smoothly into a compact glass pill after 4.5s of silence and expands on speech or hover), and **Pure Netflix / Gaming mode** (zero outer box — centered floating subtitles directly over games or movies).
- **Quick-Control Capsule & 7-Bar Live Waveform:** adjust font size, opacity, Whisper model tier, Eco GPU mode, and `+EN` mixing directly from the overlay without opening Settings, backed by a zero-idle-CPU delta-gated 7-bar audio waveform.
- **Persistent Speaker Voice Profiles:** click any speaker label (`S1`, `S2`) to rename them (e.g. `Baptiste`) — their 6D vocal-tract signature (`F0` + `ZCR` + 4 spectral formants) is saved locally so future sessions recognize and label them automatically.
- **Live Voice Reply TTS & Virtual Cable Routing:** type or speak a reply and have it translated and spoken aloud to your Speakers or **VB-Audio Virtual Cable** (straight into Discord voice chat).
- **Vulkan GPU acceleration + Low-GPU Eco mode + 3 local model tiers:** runs Whisper on NVIDIA, AMD, or Intel GPUs (with automatic CPU fallback and 90-second idle VRAM release). Switch between built-in **Base (57 MB)**, compressed **Small (~157 MB)**, or compressed **Large v3 Turbo (~473 MB, GPU)** with 1-click download and 1-click delete.
- **Strict language lock + optional `+EN` toggle:** locks tightly onto the selected language (no cross-language drift), with a 1-click toggle to also understand mixed English words.
- **16-sentence conversation memory & personal glossary:** keeps rolling context across turns, supports custom word overrides (`[fr>tr] term = translation`), and handles everyday spoken Turkish, French, and English slang & profanity naturally without censorship.
- **Zero-jump live streaming (`LocalAgreement-2`), sentence stitching & dual-channel capture:** stabilizes live words without flickering backwards, merges short mid-sentence pauses, and captures System + Mic simultaneously with acoustic bleed & lexical echo filtering.
- **Windows 11 Acrylic glass, 3-Card Quick Start & productivity tools:** native DWM Acrylic blur, 1-click presets (`Gaming / Discord`, `YouTube / Video`, `Meeting / Call`), click-a-word dictionary with Anki `.csv` export, one-click meeting brief, optional offline translation via local Ollama (`gemma3:4b`), and direct in-app SHA-256 verified auto-updates.

<p align="center">
  <img src="docs/island.png" alt="Dynamic Island mode" width="660" />
</p>

<p align="center">
  <img src="docs/netflix.png" alt="Pure Netflix / Gaming subtitle mode" width="660" />
</p>

<p align="center">
  <img src="docs/settings.png" alt="Live & Audio Quick Start" width="660" />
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
| `Alt+R` | Toggle & focus Quick-Reply translator |
| `Alt+C` | Copy latest translated line |
| `Alt+S` | Open Notes & generate Meeting Brief |
| `Alt+T` | Speak latest reply aloud (TTS) |

## Optional cloud & offline engines

Local Whisper runs completely free and offline. Open **Engines & AI** to enable local offline translation via Ollama (`gemma3:4b`), or add an optional cloud key for Deepgram Nova-3, Soniox Realtime, Groq, DeepL, or Gemini (encrypted locally with Windows DPAPI).

## Building from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download) on Windows x64.

```powershell
# Run the test suite
dotnet run --project Checks/Checks.csproj -c Release

# Build a single-file executable (place ggml-base-q5_1.bin in work/ to embed it)
dotnet publish work/CanliCeviri.csproj -c Release -r win-x64 --self-contained true -p:SelfContained=true -o publish
```

Released under the [MIT License](LICENSE). See [SECURITY.md](SECURITY.md) for code signing & security details.

## Code Signing

Free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org).
See [PRIVACY.md](PRIVACY.md) and [SECURITY.md](SECURITY.md) for privacy and security details.
