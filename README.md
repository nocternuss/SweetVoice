# CanliCeviri v4.0 — Real-Time Live Voice Translation Overlay

**Zero API key required.** Download `CanliCeviri.exe` from [Releases](https://github.com/nocternuss/CanliCeviri/releases/latest) and run it on any Windows 10/11 (x64) PC — embedded Whisper AI (`ggml-base-q5_1`), VC++ runtimes, and .NET runtime are bundled inside the single file.

## Highlights in v4.0.0
- **Zero-API Out-of-the-Box:** Runs embedded Whisper AI directly from RAM + fast hedged translation with zero API keys, zero downloads, and zero runtime installs.
- **Whisper AI Fixes:** Fixed `DisposeAsync` crash (`Cannot dispose while processing`), added sliding-window live partial previews (~1.1s while speaking), and eliminated random 3rd-language drift.
- **Universal English Awareness:** Clean 17-language source picker (removed messy `EN+FR` / `EN/FR Fast` options). English words/slang are understood in every selected language; selecting **English** activates the dedicated Enhanced EN pipeline.
- **Custom Names & Terms:** Comma-separated names/terms box injected into Deepgram Nova-3 `keyterm` (including live mid-stream `Configure`), Soniox context, Whisper/Groq/Gemini prompts, and MT casing protection.
- **TingDong-Inspired Pitch-Black Carbon UI:**
  - Dual modes: **Feed Mode** & **Cinema / Minimal Mode** (auto-hiding toolbar).
  - Click speaker pill (`S1 · FR`) to rename inline (`Lucas · FR`).
  - Click-to-copy row + right-click options + searchable History drawer.
  - Quick Audio Source switcher (System / App / **Microphone**) in header.
  - **Translation on Top** / **Original on Top** toggle, 3 theme presets (**Carbon**, **Cinema Glass**, **High Contrast**), and screen-edge snapping.
  - Eliminated 20 FPS `DropShadowEffect` CPU burn + delta-gated visualizer updates.
- **GitHub Releases Auto-Updater:** Checks `releases/latest` non-blockingly on startup and offers 1-click update with PE header & size validation.
- **Optional Pro / Cloud Speed Boost:** Deepgram Nova-3, Soniox Realtime, Groq Whisper v3 Turbo, DeepL, and Gemini 3.5 Flash-Lite remain available under the collapsed optional section (keys stored with Windows DPAPI encryption).
