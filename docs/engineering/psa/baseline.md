# PSA baseline

The state of the repository before any PSA work package changed code (guide WP00-T01).

| Item | Value |
| --- | --- |
| Date | 3 December 2026 |
| Commit | `de69f2ee7` (main, "Add mailing lists: newsletter sign-up (#1369)") plus the PSA plan documents |
| SDK | .NET SDK 11.0.100 (`global.json`), Orchard Core 4.0.0-preview-19240 |
| Build | `dotnet build CrestApps.OrchardCore.slnx -c Release -warnaserror -p:TreatWarningsAsErrors=true -p:RunAnalyzers=true -p:NuGetAudit=false`: 0 warnings, 0 errors, 10.5 minutes |
| Unit tests | `tests/CrestApps.OrchardCore.Tests`: 28,008 total, 0 failed, 0 errors, 1 skipped, 16.5 minutes |

## Skipped and failing tests

- Skipped: `Telephony.AsteriskBrowserAudioE2ETests.BrowserToAsteriskWebRtcAudio_WithDirectIceAndForcedTurn_VerifiesReceivedToneFrequencies` (needs a real Asterisk, coturn and browser WebRTC; skipped by design).
- Failing: none.

## Environment notes

- The build ran from a `subst` drive (`P:`) mapped to the worktrees folder, because the full `.claude\worktrees\...` path passes the Windows 260-character limit for some build outputs.
- The other test projects (Commerce, Learning, Surveys, Tenant Hierarchy integration tests, Contact Center distributed and feature-activation tests, Telephony Playwright tests) were not part of this baseline; each work package that touches their area runs them.
