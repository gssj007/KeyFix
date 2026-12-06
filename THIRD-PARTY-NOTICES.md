# Third-party notices

KeyFix application code is licensed under the MIT License (see `LICENSE`).
The following components, data and fonts are used or redistributed. Full license
texts are included in the `licenses` folder and in the installed documentation.

## Vazirmatn font

- Files: `src/KeyFix.App/Resources/Fonts/Vazirmatn-*.ttf`
- Copyright: 2015 The Vazirmatn Project Authors (https://github.com/rastikerdar/vazirmatn)
- License: SIL Open Font License, Version 1.1
- Full text: `licenses/Vazirmatn-OFL.txt`

The font is embedded only for the KeyFix user interface.

## FrequencyWords word-frequency lists

- Files: derived from `fa_50k.txt` and `en_50k.txt` in
  https://github.com/hermitdave/FrequencyWords
- Copyright: Copyright (c) 2016 Hermit Dave
- License: MIT (repository license); the lists are derived from the
  OpenSubtitles 2018 corpus and are used here only as local word-frequency data.
- Full text: `licenses/FrequencyWords-MIT.txt`
- Modifications by KeyFix: the top 20,000 entries per language were filtered,
  de-duplicated, normalized and embedded as UTF-8 text resources.

No sentence, subtitle or user text from the corpus is redistributed; only
individual word forms and frequency counts are used locally for scoring.

## .NET 8 runtime and Windows Desktop Runtime

KeyFix is published as a self-contained .NET 8 application. The .NET runtime and
Windows Desktop runtime are redistributed under the MIT License and their
respective notices:

- https://github.com/dotnet/runtime/blob/main/LICENSE.TXT
- https://github.com/dotnet/wpf/blob/main/LICENSE.TXT
- https://github.com/dotnet/winforms/blob/main/LICENSE.TXT
- Full MIT text: `licenses/dotnet-MIT.txt`

## Inno Setup

The installer is generated with Inno Setup 6.7.3
(https://jrsoftware.org/isinfo.php). Inno Setup is a build tool and is not linked
into the KeyFix application. The generated setup contains Inno Setup's standard
loader/runtime.

Inno Setup 6.7.3's compiler reports **"Non-commercial use only"**; this build is
provided for non-commercial/open-source use. If you distribute KeyFix
commercially, purchase an Inno Setup commercial license or rebuild the setup with
a licensed/compatible installer tool. See the Inno Setup license:
https://jrsoftware.org/files/is/license.txt

## Windows APIs

KeyFix uses documented Win32 APIs (`SetWindowsHookEx`, `ToUnicodeEx`,
`SendInput`, `UI Automation`, `Shell_NotifyIcon` via the .NET WinForms wrapper,
and related APIs) provided by Microsoft Windows. No Microsoft code is copied
into this repository; API declarations are original declarations of public
interfaces.

## Prior-art review

The following open-source projects were reviewed for architecture and known
limitations before implementation:

- https://github.com/kterfan/KeyMagic (MIT, Python)
- https://github.com/DigitalVisage/KeyFlip (MIT, C#/.NET 8)
- https://github.com/mkovich/TypeAssist (MIT per README / NOASSERTION reported by
  GitHub API, C#)
- https://github.com/miladateight/KeyFix (MIT, C#/.NET 8)

No source code was copied from these projects. See
`docs/PRIOR-ART.fa.md` for the review and differences. KeyFix is an independent
implementation and is not affiliated with any of these projects, including the
project that uses the same display name.

## Dictionaries and technical word list

The technical allow-list in `src/KeyFix.Core/Resources/tech_terms.txt` was
written for KeyFix. User-provided ignore words and excluded applications remain
on the local machine and are not distributed.
