# Proof for the unreleased changes

Results of [plan 02](../big-bets/02-prove-every-unreleased-change.md). Progress is tracked in [#1734](https://github.com/CrestApps/CrestApps.OrchardCore/issues/1734).

| Page | What it answers |
| --- | --- |
| [Inventory: main since v2.1.5](main-since-2.1.5.md) | Which modules changed since the last release, what each declares, and which have no test on a site |
| [Fixes of the 2.1 release branch](release-2.1-fixes.md) | Whether `main` has everything that v2.1.5 fixed |
| [Open pull requests](open-pull-requests.md) | The first verdicts on the large open pull requests, and what is still open in each |

## Make the inventory again

The tool reads source text from git. It builds nothing and needs no package feed except nuget.org, so it can read any commit, a release included. Fetch the tags and the whole history first.

```bash
dotnet run -c Release --project tests/CrestApps.OrchardCore.Verification -- inventory --from v2.1.5 --to HEAD --title "Inventory: main since v2.1.5" --markdown docs/engineering/verification/main-since-2.1.5.md
```

- `--json <file>` also writes every feature, migration class, permission, recipe step and public type by name. It is about 3 MB, so it isn't committed. The page lists the features and the migration classes too, with the last version of each class.
- `--only-changed` leaves out the modules that are the same on both sides. Use it with a pull request, from its merge base to its head.
- `inventory --to HEAD --check docs/engineering/verification/main-since-2.1.5.md` fails when a module, a library of no module, a feature or a migration class has no row. It doesn't report a row of something that is gone since. CI runs it, warns when rows are missing and lists them in the log of the step. It doesn't block a pull request: the page is made again for each verdict.

What it can't see: nothing is compiled, so an ID that a package holds stays the name of its constant (`MemoryConstants.Feature.Memory` of CrestApps.Core), and a recipe step whose handler implements `IRecipeStepHandler` directly isn't counted. A migration class is counted whether or not a feature registers it, and a version that a step returns from a variable isn't read. A step whose code changed but whose number didn't isn't reported. "Named by tests" means that a test file has the module's name or a constant with one of its feature IDs. It doesn't mean that the test proves the module. A test that uses only a module's Abstractions or Core library doesn't name the module, because it may need no more than a shared type. That holds too when the library uses the module's own namespace, unless the module declares the same one: then the name alone can't tell them apart, and the test counts. Test files are read as text, so a name in a comment or a path counts too; that is why two hosts show a site test. A constant followed by a member (`Features.Main.Length`) isn't recognized. A permission that exists once for each record or type is counted once, as its pattern (`ImportContentFromFile_{0}`); one whose name is put together from variables isn't counted.
