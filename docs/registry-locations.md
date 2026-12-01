# Windows context menu registry locations

This document records exactly which registry keys ContextMenu Studio reads and writes, and
which documented mechanism each management operation uses. All claims trace back to
Microsoft's shell documentation.

## Scanned locations

Windows merges `HKEY_CLASSES_ROOT` from `HKLM\Software\Classes` and `HKCU\Software\Classes`
(user keys win for values when both exist). The app reads the merged view and writes to the
owning side.

| Menu | Verb keys | Shell extension handlers |
|------|-----------|--------------------------|
| Files | `HKCR\*\shell` | `HKCR\*\shellex\ContextMenuHandlers` |
| Files + folders | `HKCR\AllFilesystemObjects\shell` | `HKCR\AllFilesystemObjects\shellex\ContextMenuHandlers` |
| Folders | `HKCR\Directory\shell`, `HKCR\Folder\shell` | matching `shellex\ContextMenuHandlers` |
| Folder background & desktop | `HKCR\Directory\Background\shell` | `...Background\shellex\ContextMenuHandlers` |
| Drives | `HKCR\Drive\shell` | `HKCR\Drive\shellex\ContextMenuHandlers` |
| This PC | `HKCR\CLSID\{20D04FE0-...}\shell` | — |
| Recycle Bin | `HKCR\CLSID\{645FF040-...}\shell` | — |
| Per extension | `HKCR\SystemFileAssociations\.ext\shell` | matching handlers |
| New menu | `HKCR\.ext\ShellNew` and `HKCR\<ProgID>\ShellNew` | — |
| Send To | `%APPDATA%\Microsoft\Windows\SendTo\*.lnk` | — |

## Management operations and their documented mechanisms

| Operation | Mechanism |
|-----------|-----------|
| Disable classic verb | Add empty `REG_SZ` value `LegacyDisable` to the verb key |
| Enable classic verb | Delete the `LegacyDisable` value |
| Disable shell extension | Add `"{clsid}"` value under `HKCU\Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked` |
| Enable shell extension | Remove the blocked value (HKCU first, HKLM requires elevation) |
| Hide SendTo shortcut | Set the file `Hidden` attribute |
| Remove SendTo shortcut | Move the `.lnk` into the app's trash folder (restorable) |
| Remove New menu entry | Delete the `ShellNew` key (backed up first) |
| Rename verb | Write `MUIVerb` value |
| Shift-only verb | Write the `Extended` value |
| Top/bottom verb | Write `Position` (`Top` / `Bottom`) |
| Submenu | `SubCommands` value on the parent verb + nested `shell\*` keys |
| Windows 11 classic menu | Create `HKCU\Software\Classes\CLSID\{86ca1aa0-...}\InprocServer32` with an empty default value |

## Honest limitations (by design, not by oversight)

1. **Ordering.** Windows enumerates static verbs alphabetically. Only `Position=Top/Bottom`
   gives coarse control. ContextMenu Studio achieves deterministic ordering for *its own*
   items via numeric prefixes (`cms_001_Name`). Third party verbs cannot be truly reordered
   through the registry — the UI says so.
2. **Separators.** Classic static-verb menus do not support user-defined separator lines.
   The visual editor does not fake them.
3. **Multi-select.** In classic verbs, `%1` in a command expands to the full quoted
   selection list — that is the mechanism the creator uses. Per-item invocation is wrapped
   with a PowerShell loop.
4. **Windows 11 modern entries.** Packaged `IExplorerCommand` providers cannot be created,
   reordered or deleted through the registry. The app detects them (via AppxManifest
   `windows.fileExplorerContextMenus` extensions) for information only, and offers the
   documented classic-menu toggle. Any future creation path would use the documented
   sparse-package + IExplorerCommand model, which requires signing.

## Elevation model

The application manifest declares `asInvoker`. Keys under `HKCU\Software\Classes` and the
per-user `Blocked` list need no elevation. When an operation must write `HKLM`, the app
launches itself with `--apply-registry-ops <batch.json>` and `Verb=runas`; the helper
applies the serialized batch, writes a result file and exits. One UAC prompt covers the
whole batch; declining it cancels the operation without partial writes.
