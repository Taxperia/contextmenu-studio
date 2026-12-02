# ContextMenu Studio

<div align="center">

**A modern, professional context menu manager for Windows 10 and Windows 11**

Manage · Clean up · Customize — without touching the registry by hand

[![.NET](https://img.shields.io/badge/.NET-10-LTS-blue)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-lightgrey)](#requirements)
[![License: MIT](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)
[![Build](https://img.shields.io/badge/build-GitHub%20Actions-success)](.github/workflows)

</div>

---

ContextMenu Studio is an open source desktop application that lets you see, understand and
manage everything Windows shows when you right-click: classic menu entries, shell extension
handlers, the Send To folder and the New menu — across desktop, files, folders, drives,
This PC and the Recycle Bin.

Everything the app changes is backed up first, recorded in an undoable history, and applied
with the minimum privileges required (the app itself never runs as administrator).

> 🌍 README in other languages: [Türkçe](README_TR.md)

## Features

- **Menu Manager** — every context menu location scanned and listed in one place:
  files, folders, folder background/desktop, drives, This PC, Recycle Bin, Send To,
  New menu and per-extension entries. Enable/disable, rename, re-icon, "Shift-only",
  top/bottom positioning, safe delete, favorites, batch filters.
- **Menu Creator** — build your own entries without code: launch apps, open files/folders/URLs,
  run CMD/PowerShell/Python/Node commands and BAT/script files, run as administrator,
  custom arguments and working directory, pass the selected path, submenus, icons,
  multi-select behavior, per-extension targeting. Full validation before anything is applied.
- **Visual Editor** — drag & drop ordering for app-managed items with a faithful
  Windows 10/11 light/dark preview. The preview shows exactly what classic menus can
  render — nothing is simulated that Windows does not support.
- **Templates** — 40+ one-click entries (dev tools, file management, system tools, media
  tools) with automatic external dependency detection.
- **Clean Up & Analyze** — finds leftover entries from uninstalled programs, missing command
  targets, orphaned CLSIDs, missing handler DLLs, broken icons, duplicates and empty verbs.
  Nothing is ever deleted without your confirmation.
- **Profiles** — capture your whole menu setup and switch between scenarios
  (developer, gamer, designer, sysadmin, minimalist or your own). Switching touches only
  the entries the profile explicitly captured.
- **Backup & Restore** — automatic pre-change backups, manual backups, integrity
  verification (SHA-256), JSON and .reg export, retention pruning. Backups contain only
  the keys an operation touches — never unrelated system state.
- **Registry Editor** — a scoped, read-only-by-default editor for menu-related keys with
  HKCU/HKLM separation, 32/64-bit views, search, jump to Regedit, and per-key change history.
- **Windows 11 integration** — automatic version detection, documented classic-menu toggle,
  and detection of packaged (IExplorerCommand) modern menu providers. Modern entries are
  detected for information; the app is honest about what the registry can and cannot do.
- **7 languages** — English, Türkçe, Deutsch, Français, Español, Русский, 简体中文.
  Language packs are plain JSON files — new languages need no recompile.
- **Update system** — GitHub Releases based update checks (stable/beta channels) with
  SHA-256 verified downloads.

## Requirements

| | |
|---|---|
| OS | Windows 10 (1809+) or Windows 11 |
| Architecture | x64 (ARM64 builds provided where available) |
| Runtime | Self-contained builds need no .NET install; framework-dependent builds need [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) |
| Privileges | Standard user. Administrator consent is requested **per operation** only when machine-level keys must be written |

## Installation

Download from [Releases](https://github.com/Taxperia/contextmenu-studio/releases):

- **Installer (`.exe`, x64)** — per-user install with Start menu shortcut, optional desktop
  shortcut and clean uninstall (with an option to keep your custom menu items).
- **MSI (x64)** — for enterprise deployment.
- **Portable ZIP (x64 and ARM64)** — extract the ZIP and run `ContextMenuStudio.exe`.

## Building from source

```bash
git clone https://github.com/Taxperia/contextmenu-studio.git
cd contextmenu-studio
dotnet build ContextMenuStudio.slnx -c Release
dotnet test tests/ContextMenuStudio.Tests
dotnet run --project src/ContextMenuStudio.App
```

### Release packaging

```bash
# x64 portable
dotnet publish src/ContextMenuStudio.App -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=false -o publish/x64
```

The GitHub Actions workflow (`.github/workflows/build.yml`) builds x64 and ARM64 and runs tests.
For `v*` tags, it also packages the portable ZIPs, MSI and EXE setup as a release artifact.

## Project structure

```
ContextMenuStudio.slnx
├── src/
│   ├── ContextMenuStudio.Core/           # Domain models, abstractions, validation (no UI/shell deps)
│   ├── ContextMenuStudio.Infrastructure/ # Registry, SQLite, backup, shell APIs, update service
│   └── ContextMenuStudio.App/            # WPF UI (MVVM, Fluent-inspired design system, i18n)
├── tests/ContextMenuStudio.Tests/        # Unit & integration tests (fake registry, isolated DB)
├── installer/                            # Inno Setup script + WiX authoring
├── scripts/                              # Icon generator, packaging helpers
└── .github/                              # Workflows, issue/PR templates
```

**Key design decisions**

- Every registry access goes through `IRegistryStore` — tests run against an in-memory
  implementation, never the real registry.
- The app runs `asInvoker`; HKLM writes go through a one-shot elevated helper process
  (`--apply-registry-ops`), so UAC appears only when truly needed.
- Enable/disable uses documented shell mechanisms: the `LegacyDisable` verb value,
  the per-user `Shell Extensions\Blocked` list, and hidden-attribute SendTo shortcuts.
- Custom items are registered under `HKCU\Software\Classes` (merged into HKCR for the
  current user), so they never require admin rights.
- Every mutation: validate → backup → apply → record undo state → notify shell.

## Security & privacy

- No telemetry, no ads, fully offline.
- Executable commands in imported profiles are validated before they are ever shown.
- Critical Windows entries are protected from deletion.
- See [SECURITY.md](SECURITY.md) for reporting vulnerabilities.

## Contributing

Contributions are welcome! See [CONTRIBUTING.md](CONTRIBUTING.md) and the
[roadmap](ROADMAP.md). Good first issues are labeled `good first issue`.

## License

[MIT](LICENSE) © ContextMenu Studio Contributors
