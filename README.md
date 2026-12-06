# KeyFix

Offline Windows keyboard-layout fixer for Persian and English.

Select wrong-layout text and press **Ctrl+Alt+Space**, or simply type and let KeyFix fix the last word/line. Everything runs locally; no network, no telemetry, no permanent keystroke logging.

- Persian ⇄ English conversion by physical Windows key positions
- CMD / PowerShell / Windows Terminal aware (line mode, never sends Enter)
- UIAutomation selection capture + safe Unicode SendInput replacement
- Clipboard preservation, undo safety, password-field protection
- Optional conservative auto-detect (off by default)
- Persian RTL WPF UI, tray app, settings, auto-start
- .NET 8, WPF, Windows 10/11 x64

**Documentation (Persian):** [README.fa.md](README.fa.md) · [Install](docs/INSTALL.fa.md) · [Architecture](docs/ARCHITECTURE.fa.md) · [Limitations](docs/LIMITATIONS.fa.md) · [Test report](docs/TEST-REPORT.fa.md) · [Build](docs/BUILD.fa.md)

**Build:**

```powershell
.\build.ps1
```

**Test:**

```powershell
dotnet test tests\KeyFix.Tests\KeyFix.Tests.csproj
```

**License:** MIT for the application code. Third-party data/font notices are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

KeyFix is an independent implementation and is not affiliated with any other project using the same name. No code was copied from the reviewed prior-art projects.
