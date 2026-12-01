# Roadmap

This roadmap describes the intended direction of ContextMenu Studio. Nothing here is a
promise of a specific date — items land when they are correct, tested and honestly scoped.

## v1.0 — Current

- [x] Full menu scanning across all classic locations (files, folders, background, drives,
      This PC, Recycle Bin, Send To, New menu, per-extension)
- [x] Enable/disable/rename/re-icon/position/delete with per-change backups and undo
- [x] Custom menu creator with validation (apps, URLs, CMD, PowerShell, Python, Node, BAT,
      scripts, admin, multi-select modes, submenus, icons, extensions)
- [x] Visual editor with Windows 10/11 light/dark preview and drag & drop ordering
- [x] 40+ templates with dependency detection
- [x] Cleanup & analysis engine (leftovers, orphaned CLSIDs, broken targets, duplicates)
- [x] Profiles with capture/apply/import/export
- [x] Scoped registry editor (read-only default, HKCU/HKLM, 32/64-bit views)
- [x] Backup/restore with integrity verification and .reg export
- [x] Windows 11 detection + documented classic menu toggle
- [x] 7 languages, JSON-based localization
- [x] GitHub Releases update system (stable/beta, SHA-256 verified downloads)

## v1.1 — Candidate

- [ ] Per-entry edit dialog for classic verbs (full command/argument editing, not just name/icon)
- [ ] Modern menu entries: richer metadata from AppxManifest parsing (verbs, icons)
- [ ] Sparse package scaffold generator (IExplorerCommand) for developers, with clear
      documentation of signing requirements
- [ ] Restore points summary and "what changed" diff view after profile switches
- [ ] Additional templates (editor/tool specific entries)
- [ ] ARM64 native testing matrix

## v1.2 — Exploring

- [ ] Command palette style global search
- [ ] Import of existing .reg files into managed items
- [ ] Scheduled automatic backups
- [ ] Plugin surface for community template packs (JSON manifests, no code execution)

## Non-goals

- Telemetry, ads, or bundled third party offers
- Editing non-context-menu registry areas
- Claiming to manage Windows 11 modern entries through undocumented hacks — if Windows
  does not document a mechanism, we will not fake it
