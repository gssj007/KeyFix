# Changelog

## 1.0.0 — 2026-12-05

### Added

- Physical-position Persian ⇄ English keyboard layout conversion based on real Windows layout tables (`ToUnicodeEx`, `MapVirtualKeyEx`) with built-in fallback tables.
- Smart Fix / Force Persian / Force English / Undo global hotkeys, configurable and conflict-checked.
- Selected-text fixing with UI Automation, guarded clipboard fallback, and Unicode `SendInput` replacement.
- Last-word and last-line fixing from an in-memory typing buffer; automatic line mode in CMD, conhost, PowerShell console hosts and Windows Terminal.
- Terminal-safe replacement: no Enter is ever sent; multi-line text is rejected.
- Undo with input-sequence safety; immediate Backspace undo for automatic fixes.
- Clipboard snapshot/restore with a dedicated STA worker and clipboard sequence guard.
- Conservative auto-detection modes: Alert Only, Suggest toast, Auto Fix (off by default) with confidence threshold.
- Local 20k Persian + 20k English frequency dictionaries, technical-term allow-list, ignore words, password protection and excluded applications.
- Modern Persian RTL WPF UI: main status window, live conversion tester, settings, suggestion toast.
- System Tray app with Persian menu, single instance, auto-start, run-as-administrator relaunch.
- Full Persian documentation, prior-art review, third-party notices.
- 80 xUnit tests plus end-to-end manual test harness and evidence.
- Build script, self-contained single-file win-x64 publish, portable ZIP, Inno Setup installer with clean uninstall.

### Notes

- Auto-fix is intentionally conservative and disabled by default.
- Single-file compression is disabled to keep tray memory around 56 MB private; the executable is larger (~146 MB).
- Admin/elevated-target fixes require running KeyFix as administrator.
- The installer and executable are unsigned; code signing is recommended before public distribution.
