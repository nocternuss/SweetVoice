# Security & Code Signing Policy

## Supported Versions
Only the latest release on [GitHub Releases](https://github.com/nocternuss/SweetVoice/releases/latest) is supported.

## Reporting a Vulnerability
Please open a GitHub Security Advisory on `nocternuss/SweetVoice` or contact the maintainer directly.

## Code Signing Policy (SignPath Foundation)
Free code signing for open-source releases is intended to be provided by SignPath.io, using a certificate by SignPath Foundation.
- Build artifacts are produced reproducibly from this public repository via GitHub Actions (`windows-latest`).
- No telemetry or user credentials leave the device unless the user explicitly configures optional third-party API keys (stored locally encrypted with Windows DPAPI).