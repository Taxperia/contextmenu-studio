# Contributing to ContextMenu Studio

Thanks for your interest in improving ContextMenu Studio! 🎉

## Getting started

1. Fork the repository and create your branch from `main`:
   `git checkout -b feature/my-feature`
2. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).
3. Build and run the tests:
   ```bash
   dotnet build ContextMenuStudio.slnx
   dotnet test tests/ContextMenuStudio.Tests
   ```
4. Run the app: `dotnet run --project src/ContextMenuStudio.App`

## Ground rules

These keep the project trustworthy — it edits the Windows registry, so correctness matters:

- **No fake features.** Every button must do what it says. If a Windows limitation exists
  (e.g. classic menus cannot show separators or true custom ordering), say so in the UI
  instead of pretending.
- **Never touch the real registry in tests.** Use `FakeRegistryStore`. Registry integration
  tests use isolated keys under `HKCU\Software\ContextMenuStudioTests\` and clean up.
- **Every mutation is backed up and undoable.** New write paths must capture a
  `MutationPayload` and record history.
- **Stay non-elevated.** The app runs `asInvoker`; only the one-shot elevated helper may
  write HKLM, and only when required.
- **SOLID and clean architecture:** Core has no UI/registry dependencies; Infrastructure is
  UI-agnostic; the App layer is MVVM (no logic in code-behind beyond glue).
- **Localization:** every user-facing string goes through `ILocalizationService` keys —
  update all 7 language files (`src/ContextMenuStudio.App/Languages/*.json`) or note that a
  key needs translation in your PR.
- **Documented Windows APIs only.** No undocumented registry hacks presented as features.
- Warnings are not acceptable in CI: keep the build clean.

## Commit and PR style

- Conventional commits: `feat:`, `fix:`, `docs:`, `refactor:`, `test:`, `chore:`
- One logical change per PR; include tests for behavior changes
- Describe *what* and *why* in the PR description; screenshots for UI changes
- The PR template will ask you to confirm the checklist — please actually check it

## Reporting bugs

Open an issue using the **Bug report** template. Include OS version/build, app version,
exact steps, expected vs actual behavior, and the log file
(`%LOCALAPPDATA%\ContextMenuStudio\Logs\cms-log.jsonl`) when relevant.

## Suggesting features

Open an issue with the **Feature request** template. Explain the problem you are solving
before the solution you propose — Windows context menus have real constraints, and we
would rather scope a feature honestly than overpromise.

## Translations

Language files live in `src/ContextMenuStudio.App/Languages/`. To add a language, copy
`en.json`, translate the values (keep keys and `{0}` placeholders), set `language`,
`name` and `nativeName`, and open a PR. The language picker lists it automatically.
