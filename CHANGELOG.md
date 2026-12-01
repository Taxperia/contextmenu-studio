# Changelog

All notable changes to ContextMenu Studio are documented here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project
uses [Semantic Versioning](https://semver.org/).

## [1.0.0] - 2026-11-29

### Added

- Menu Manager with scanning of all classic context menu locations, filtering, favorites
  and batch operations
- Custom menu creator with live command preview and full validation (10 action types,
  admin elevation wrapper, multi-select modes, submenus, per-extension targeting)
- Visual editor with drag & drop ordering and Windows 10/11 light/dark live preview
- Template catalog: software development, file management, system tools and media tools,
  with external dependency detection
- Cleanup & analysis engine: leftover entries, missing targets, orphaned CLSIDs, broken
  handler DLLs, missing icons, duplicates, empty verbs — fix only with user confirmation
- Profile system with presets (developer, gamer, designer, sysadmin, minimalist),
  capture/apply/import/export
- Automatic per-change backups, manual backups, integrity verification, JSON/.reg export,
  retention pruning, restore with pre-restore safety copy
- Scoped registry editor: managed roots, HKCU/HKLM separation, 32/64-bit views, value
  editing with backup + history, read-only mode, jump to Regedit
- Operation history with undo/redo over registry and SendTo file mutations
- Windows 11 integration: build detection, documented classic menu toggle, packaged modern
  menu provider detection
- Settings: theme (system/light/dark), accent color, language, startup, backup location and
  retention, notifications, updates, developer mode, reset
- GitHub Releases update service with stable/beta channels and verified downloads
- Localizations: English, Turkish, German, French, Spanish, Russian, Simplified Chinese
- x64 and ARM64 release packaging (installer, MSI, portable ZIP)
