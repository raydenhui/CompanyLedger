## Summary

<!-- What changed and why. Link related issues (e.g. Closes #123 or Refs #123). -->

## Verification

- [ ] `pwsh -File scripts/Test.ps1` passes
- [ ] In-game check completed (or not needed for this change; see `docs/testing.md`)

## Checklist (check what applies)

- [ ] Added or updated xUnit tests in `tests/CompanyLedger.Tests/` for pure logic in `CompanyLedger.Core`
- [ ] Updated `MINIMUM_TESTS` in `.github/workflows/ci.yml` if tests were added
- [ ] Updated `docs/architecture.md`, `docs/clientstructs.md`, `docs/testing.md`, and/or `README.md` if behavior or setup changed
- [ ] Verified no personal URLs, personal identifiers, or server API keys are committed
