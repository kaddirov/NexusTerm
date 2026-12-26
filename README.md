# NexusTerm

A Windows terminal multiplexer and remote connection manager built with WPF and .NET 8 (C# 12). It covers SSH, SFTP, RDP, and local shells in a single tabbed app, with a built-in importer for MobaXterm `.mobaconf` files.

![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)
![.NET 8.0](https://img.shields.io/badge/.NET-8.0-purple.svg)
![Windows 10/11](https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D6.svg)

## What it does

- **SSH & local shells**: `xterm.js` hosted in WebView2 with native ConPTY. Tabs share a single WebView2 environment to keep memory usage down, and `CachedTabControl` keeps processes and scrollback alive when you switch tabs. Supports PowerShell 7+, Windows PowerShell, cmd.exe, and WSL.
- **SFTP browser**: Dual-pane file manager with remote editing, drag-and-drop, recursive transfers, in-place search, and `sudo` elevation without passing passwords in command arguments.
- **RDP**: Windows Remote Desktop sessions with multi-monitor, audio, and drive redirection.
- **Session management**: Folders, tags, search/filter, duplicate, quick connect, and `.mobaconf` import from MobaXterm.
- **UI**: Windows 11 Mica backdrop and 11 switchable themes.

## Security notes

- Credentials are encrypted with Windows DPAPI (`CryptProtectData`) plus a per-user `entropy.bin` protected by DPAPI and NTFS ACLs.
- Passwords are kept short-lived in memory with defensive copies where needed.
- Config export/import uses AES-256-GCM with PBKDF2-HMAC-SHA256 (600,000 iterations).
- Session and credential operations are written to an HMAC-signed audit log.

## Project layout

```
NexusTerm/
├── src/
│   ├── Domain/              # Entities, value objects, enums (no external deps)
│   ├── Application/         # Use cases, interfaces, DTOs
│   ├── Infrastructure/      # DPAPI vault, SSH.NET, ConPTY, P/Invoke, JSON repos, AES-GCM
│   └── Presentation/        # WPF UI, MVVM, WebView2/xterm.js, themes
├── tests/
│   └── NexusTerm.Domain.UnitTests/
└── docs/
    └── architecture/        # ADRs
```

## Getting started

Requires Windows 10 (1903+) or 11, the [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), and the Edge WebView2 Runtime (already installed on Windows 11).

```powershell
dotnet restore
dotnet build -c Release
dotnet test
dotnet run --project src/Presentation/NexusTerm.Presentation.csproj
```

### Release build

`installer.iss` (Inno Setup) packages the Release `win-x64` output from `src\Presentation\bin\Release\net8.0-windows\win-x64\` together with `prerequisites\windowsdesktop-runtime-8-win-x64.exe`, outputting the installer to `dist\`:

```powershell
dotnet publish src\Presentation\NexusTerm.Presentation.csproj -p:PublishProfile=win-x64
```

`src\Presentation\Properties\PublishProfiles\win-x64.pubxml` configures:
- Compressed single-file self-contained exe (~64 MB instead of ~155 MB uncompressed)
- Only `en` and `fr` satellite resources (-14 MB)
- No PDBs or XML doc files in the output

Do not enable `PublishTrimmed` or NativeAOT. WPF's BAML/XAML reflection breaks at runtime with both.

## Conventions

- `TreatWarningsAsErrors` is on across all projects.
- Static analysis runs through `SonarAnalyzer.CSharp`.
- Formatting is defined in `.editorconfig` (4 spaces, CRLF).

## License

[MIT](LICENSE)
