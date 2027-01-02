# Models for the office tasks

Each file says how a site is told about a model, what it may answer as, and what its tokens cost. The [office tasks](../office-tasks/README.md) are run with one of them:

```bash
dotnet run -c Release --project tests/CrestApps.OrchardCore.OfficeEvaluation -- run \
  --model tests/fixtures/office-models/openai.json \
  --output <folder> --commit "$(git rev-parse HEAD)" \
  --tasks refund-returned-socket-set --runs 1 --limit 1
```

Start with one task and one run as above. Without `--tasks` and `--runs`, every development task is run five times. `--workers` says how many sites work at once, each in its own process, and `--limit` stops the queue before another run once so many US dollars are spent; runs that are under way still finish, so what is spent can be a little more. The same command with the same folder goes on with what is left, and refuses when the model, the commit, the tasks, the tools or the agents are not the ones the folder was started with.

| Name | What it is |
| --- | --- |
| `name` | The name in the results. When a model is asked for an effort, it is part of the name. |
| `steps` | The recipe steps that add the connection and the deployment and make it the default one. |
| `features` | The features the provider needs. |
| `hosts` | The addresses the site may reach. Everything else it sends stays on the machine. |
| `answersAs` | The exact ids the provider may answer with. A run another model answered doesn't count. |
| `inputPrice`, `cachedInputPrice`, `outputPrice` | US dollars for a million tokens. Check them with the provider before a campaign: `--limit` counts with them. |

## Keys

A file never has a key. `${env:NAME}` in it stands for an environment variable with a secret, which is taken out of everything a campaign keeps. `${setting:NAME}` stands for a variable that may be in the results. Either can have a default after a bar.

`openai.json` reads:

| Variable | Default |
| --- | --- |
| `OFFICE_EVALUATION_OPENAI_API_KEY` | A text that is not a key, for a machine whose network adds the key to the requests. |
| `OFFICE_EVALUATION_OPENAI_ENDPOINT` | `https://api.openai.com/v1` |
| `OFFICE_EVALUATION_OPENAI_MODEL` | `gpt-5.6-luna`. Another model needs its own `answersAs` and prices, so copy the file. |

## Results

The output folder has `campaign.json`, which says what was measured (the model, the commit, the packages, the moment, and a hash of the company, of every task, of every tool and of every agent), and `runs`, with one file for each run: the grade and why, the conversation, the calls, the approvals, what changed, and what it took. A run that says nothing about the assistant, because the provider or the site broke, is invalid and repeated once; the first try is kept beside it as `.1.repeated`. When it is invalid again, the command doesn't end with 0, and the next start of the campaign does it again. Model keys and the full tax and bank numbers of the company's people are replaced by `[secret]`.

Each time the command ends, it adds up the folder in `result.json` and writes the report as `report.md` and `report.html`. The same is done for a folder that is there already, and against an earlier campaign, with:

```bash
dotnet run -c Release --project tests/CrestApps.OrchardCore.OfficeEvaluation -- report --output <folder> --before <folder>
```

- A task counts when it was right in every one of its runs. Out of 20 such tasks, 20 that were right say that at least 86% are; 120 tasks with one that was not say 96%. The report has two bounds, one over the tasks and one over the situations, because tasks about one situation fail together. The lower one is the one to publish.
- A score is not published when a run is missing, when a task was run fewer than five times, or when more than 2% of the runs said nothing about the assistant. The report says so at the top.
- Two campaigns are compared by the tasks that are the same in both, and only those that were lost or gained count. Six lost and none gained is more than chance (p = 0.031), and five is not (p = 0.063). The tools and agents that changed are listed beside them.
