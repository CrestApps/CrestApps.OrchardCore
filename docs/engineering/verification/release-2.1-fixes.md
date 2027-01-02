# Fixes of the 2.1 release branch

v2.1.5 has 23 commits that `main` at [`c194aa8ea1`](https://github.com/CrestApps/CrestApps.OrchardCore/commit/c194aa8ea1) doesn't have, most of them backports (item 02-P0-11). For each one, the code on `main` was read for the behaviour, not only for the title. **None is missing.** Nothing was run.

| Commit on `release/2.1` | What it does | On `main` |
| --- | --- | --- |
| 6fcab32785 (#561) | The role picker uses bootstrap-select | #558, then #562: the same picker with Orchard Core's own `bootstrap-select` resource |
| 6c928baa0c (#565) | Inbound activities | #563 |
| 1bd6fb0cef (#568) | The soft phone's call service can be created | #567. The service is registered as `TelephonyInteractionSynchronizationService` |
| ceed774233 (#571) | AI features in sub-categories | #570 |
| 2927fa7e6d (#596) | Repairs the contacts migration | #586. Every step that v2.1.5 has is the same there |
| 04aebb5474 (#595) | A failed do-not-call migration no longer breaks the others | #585. Same steps, one added |
| 3f975492fa (#594) | Adds the missing `CreatedUtc` column of activity batches | #587. Same steps, three added |
| a9e23ed667 (#593) | Contacts are no longer indexed again for each version | #584. The code is gone from `main` too |
| 5eda835bab (#592) | Report export features depend on Reports | #591 |
| ea7f7098dd (#597) | Recipe schemas | #573. Every schema file that the commit added is there, and so are its changes to existing ones. The feature IDs are constants now |
| 6dd961707a (#598) | MCP server settings and documentation tools | Developed on `main`. Every code file that the commit added is there, and so are its changes to existing ones: the permission, the options and the saves that wait for the database. The API key of the settings is stored as a hash now |
| 7f371b55a7 (#600) | Documentation deployment | #599 |
| 17802aaa1f (#601) | Newer CrestApps browser packages | Replaced by newer versions |
| e5bf7b8aca (#613) | Import and export of AI tool instances | #612 |
| e66d94eb10 (#615) | 2.1.1 release notes | Notes only |
| 90e6a4883d (#620) | The AI e-mail tool doesn't send as the signed-in user | #618 |
| 29e59b8763 (#621) | Newer agent skills, and the label "None (Anonymous access)" | Replaced by a newer version; the label is there |
| 458d3042ac (#623) | 2.1.2 release notes | Notes only |
| 40669ee1a7 (#642) | Builds don't fail on the source generator of OllamaSharp | The build targets are there. The file for sites that install the package isn't, and isn't needed: see below |
| 98fa6f3eec (#647) | Repairs that file | The same |
| 16ffe2e493 (#674) | Enhanced Roles turns on the module that has its picker's resource | Replaced: the picker uses Orchard Core's resource, and the feature depends on `OrchardCore.Resources` |
| 2e9e3bdb82 (#678) | Moves off two deprecated packages | Replaced: `Microsoft.Data.SqlClient` is 8.0.0, and the `SQLitePCLRaw.lib.e_sqlite3` pin is gone |
| 34dd7a89c3 (#680) | 2.1.5 release notes | #679 |

**The OllamaSharp file.** v2.1.5 ships `buildTransitive/CrestApps.OrchardCore.Ollama.targets`, which silences warning CS9057 on a site whose compiler is older than the one the generator was built with. OllamaSharp 5.4.30 needed compiler 5.6. The 5.5.7 that `main` uses needs 4.14, and the .NET 11 SDK that `main` needs has 5.12, so the warning can't appear. A later OllamaSharp can bring it back.

## Migrations of a v2.1.5 site

A fix made on two branches can give one migration class two meanings for the same version. Orchard Core keeps the version under the full name of the class. All the migration classes of v2.1.5 are on `main` under the same full name, and no step of v2.1.5 is missing. One step does other work than in v2.1.5: `AIDeploymentTypeMigrations.UpdateFrom6` does nothing now, and `UpdateFrom7` does its work, so a v2.1.5 site (at version 7) still gets it. Four more steps differ in their code but not in what they do (renamed calls, and how a connection is handled). This was read, not run: 02-P0-3 runs it.
