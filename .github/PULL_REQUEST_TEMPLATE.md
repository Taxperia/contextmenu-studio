## Summary

<!-- What does this PR change and why? -->

## Type of change

- [ ] Bug fix (non-breaking change which fixes an issue)
- [ ] New feature (non-breaking change which adds functionality)
- [ ] Refactor (no behavior change)
- [ ] Documentation
- [ ] Tests
- [ ] Build / CI

## Checklist

- [ ] `dotnet build ContextMenuStudio.slnx` builds with **0 warnings**
- [ ] `dotnet test tests/ContextMenuStudio.Tests` passes
- [ ] New registry write paths capture a `MutationPayload` (backup + undo) and notify the shell
- [ ] Tests use `FakeRegistryStore` or isolated keys under `HKCU\Software\ContextMenuStudioTests\` — the real registry is never touched
- [ ] All user-facing strings use localization keys; the 7 language files are updated (or the PR notes which keys need translation)
- [ ] UI changes include screenshots
- [ ] No fake/placeholder functionality: every button does what its label says
- [ ] Documented Windows APIs only; Windows limitations are stated honestly in the UI

## Screenshots (if UI change)

<!-- Paste before/after screenshots -->
