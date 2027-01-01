# Privacy Policy — SweetVoice

SweetVoice processes speech locally on your device using embedded Whisper AI (`whisper.cpp`) and does not collect, sell, or transmit telemetry or analytics.

- **Local Audio & Subtitles:** Captured audio is processed in memory for real-time transcription and is never uploaded or saved by SweetVoice.
- **Online Translation:** Unless Offline Translation (local Ollama) is enabled, transcribed text lines are sent to the configured translation endpoint solely to return the subtitle translation.
- **Optional Third-Party API Keys:** If you voluntarily enter your own API keys (Deepgram, Soniox, Groq, DeepL, or Gemini), they are stored locally encrypted with Windows DPAPI (`%APPDATA%\SweetVoice\settings.json`) and sent only to the provider you selected.
- **Updates:** Optional update checks query the public GitHub Releases API (`nocternuss/SweetVoice`).