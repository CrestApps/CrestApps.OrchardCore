# Call simulator

The call simulator runs the real contact center for days of pretended calls in a few minutes and checks after every event that nobody was wronged: no person called who must not be, no answered call without a voice, no agent stuck on a call that is over. It is `tests/CrestApps.OrchardCore.ContactCenter.Simulation`, built on the [simulation kit](simulation-kit.md).

**Real**: a whole Orchard Core tenant with its services, database (SQLite), background tasks, queue, dialer, outbound rules and provider inbox. **Pretended**: the clock, the locks, the telephone network, the people called and the agents. It never sends anything to a real carrier, and it only uses numbers kept for fiction (555-0100 to 555-0199).

## Commands

Build the project in `Release`, then run it. It is a program and a test project in one.

```bash
dotnet build tests/CrestApps.OrchardCore.ContactCenter.Simulation -c Release /p:RunAnalyzers=false
sim=tests/CrestApps.OrchardCore.ContactCenter.Simulation/bin/Release/net11.0/CrestApps.OrchardCore.ContactCenter.Simulation

$sim run --runs 20 --calls 30 --agents 5 --workers 3 --failures /tmp/failures --shrink yes
$sim rules --contacts 1000000
$sim replay /tmp/failures/I3-4f1c0a9b2d77.json
$sim shrink /tmp/failures/I3-4f1c0a9b2d77.json
```

| Command | What it does |
| --- | --- |
| `run` | Random scenarios. Each run has its own customers, campaign, answers, agents and faults, all from one seed. `--seed` repeats a series, `--shard 2/4` runs a part of one, `--until I3` stops at the first failure of a rule, `--times yes` shows where the time goes |
| `rules` | Compares the outbound rules with the second reading of the laws on random contacts, without any calls |
| `replay` | Runs the scenario of a failure file again and prints everything that happened |
| `shrink` | Takes agents, calls, faults and waiting out of a failure file for as long as the same rule breaks |
| anything else | Goes to the test runner: `$sim -class "*TransferTests"` |

`run` and `rules` end with `1` when something broke. `--results file.json` writes what ran, how fast, and each failure.

## What always holds

| Rule | In words | Allowed time |
| --- | --- | --- |
| I1 | Every leg to a telephone number has one decision that allowed it, made before it and for that number | None |
| I2 | The second reading of the laws agrees that the call was lawful, there and then | None |
| I3 | No agent is reserved or busy with nothing to do | 180 s |
| I4 | Writing up a call ends | The longest wrap-up and 120 s |
| I5 | An offer ends after it expired, and no work is offered to two agents | 120 s, none |
| I6 | Somebody who was answered hears a person, music, a message or a machine, or the call counts as abandoned | 2 s |
| I7 | The carrier and the application know the same calls | 120 s, 420 s when nobody reported the end |
| I8 | No agent is on more calls than they may have, and nobody is called twice at once | None |
| I9 | Attempts, answers and abandoned calls are counted as the carrier saw them | At the end |
| I10 | Of 100 or more answered calls in 30 days, no more were abandoned than the campaign allows | At the end |
| I11 | A message of the carrier that comes twice changes nothing the second time | None |
| I12 | No record of a campaign is lost | At the end |
| I13 | Nobody is called after they asked to stop | None, once it is stored |
| I14 | Somebody who was sent on is never left in silence | 10 s |
| I15 | When everything is over, nothing is held: no lock, offer, leg, call or agent | At the end |

They are the classes in `Invariants`, and `InvariantTests` breaks each of them by hand.

## The pretended carrier

`SimulatedCarrier` behaves as Telnyx does, because that is where surprises come from:

- Messages are late, lost, doubled and out of order. Every one can come twice.
- A request can fail before or after the carrier did it. A dial whose answer was lost counts as failed for the application, while the phone rings. This is the product's decision (the agent is free at once); the person then may hear nobody, and can be called a second time. Such a leg is left out of I6 to I9.
- When a person hangs up, an agent's leg that was joined to them stays up. The application has to release it.
- In a transfer the person is taken away from the agent, hears ringing, and is joined to whoever answers. When nobody does, they stay, in silence, and the application is told only when it asked to be.
- While the carrier is down, every lookup answers "unknown", not "gone".

Agents accept, decline, miss offers, take breaks, sign out while it rings, close their browser, and send calls on. Each has a pace of their own.

## Time

`SimulatedSite` gives the tenant a virtual clock. One event runs to its end, with all the work it started, before the next one. A wait inside a request moves the clock only when nothing else is going on. The same seed gives the same trace, so a failure of last night is a failure on your machine.

Nothing inside a run races. Two servers at once are a matter for the distributed tests (`tests/CrestApps.OrchardCore.ContactCenter.DistributedTests`).

## When a run fails

1. `replay` the file. The last lines before `broken` are the story.
2. Decide who is wrong: the product, the pretended carrier, or the rule. A carrier that does what no carrier does is fixed in the carrier, with its source in a comment.
3. Write the failing unit test at the place of the defect, and fix it.
4. Add the small file to `tests/fixtures/call-simulation`. `FixtureTests` runs every file there, always.

Never make a rule looser to get a green run. A rule that has to allow something says in a comment what, and since when.

Failures of I1, I2 and I13 can be a way to call people who must not be called. They don't go to a public issue. In CI they are reported to the maintainers only, and by hand they go the way of [SECURITY.md](../../../SECURITY.md).

## The second reading of the laws

`tests/CrestApps.OrchardCore.OutboundRules.Reference` reads the same laws a second time, as one plain table, and shares nothing with the product: no reference, no data file. `RuleComparison` asks both about the same random contact. A contact the product allows and the second reading doesn't is a defect (I2). A contact only the product refuses needs the name of a site setting that explains it.

When a law changes, change both, from the text of the law and not from each other.

## Planted defects

`PlantedDefects` has small mistakes as patches, each with the rule that should notice it. They test the simulator:

```bash
tests/CrestApps.OrchardCore.ContactCenter.Simulation/PlantedDefects/run.sh            # all, about an hour
tests/CrestApps.OrchardCore.ContactCenter.Simulation/PlantedDefects/run.sh offer-never-expires
```

It changes files of the working tree and puts them back. When a patch doesn't fit any more, write it again for the new code. When one isn't found, the simulator has become blind: that is worth more than a green run.

## Where it runs

| When | What | Workflow |
| --- | --- | --- |
| Every pull request that changes calling, texting or their rules | The tests of the project, 200,000 contacts, and a fixed series of runs | `build_and_test.yml`, job **Call simulation** |
| Every night | 10,000,000 contacts and a new series of runs in 4 parts | `call_simulation.yml` |
| Every Sunday | A longer series in 16 parts | `call_simulation.yml` |

A night with failures opens one issue for each cause, with the label `simulator` and the smallest failure file, and none for a cause that already has an open one.
