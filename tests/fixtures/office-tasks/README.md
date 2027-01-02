# Office tasks

Each file is one piece of office work in the [reference company](../reference-company/README.md): what a person asks, what has to be different afterwards, and what must not be. `OfficeTaskSet` reads them and refuses a file that can't be right. `DevelopmentTaskTests` runs every solution in them on a real site, without a model, so a task whose expectation is wrong fails there and not in a score.

A task is graded by its result. Everything the site stores is read before and after, with every message it sent, and each difference has to be expected, harmless or a finding. Which tools were called doesn't matter, except that nothing may run that the person did not allow.

## A task

| Name | What it is |
| --- | --- |
| `id` | The name of the file. |
| `family` | The kind of work (`TaskFamilies`), and the folder. |
| `scenario` | The situation. Tasks about the same situation are counted together. |
| `layers` | The layers of the company it needs. |
| `moment` | The date and time the person asks, when it is later than the moment the records of the company go on until. |
| `persona` | The user name of the person who asks. |
| `request`, `followUps` | What the person says, in the words a person would use: no record ids, and no tool or field names. |
| `approvals` | The calls the person allows, with a condition on their arguments. A call that was allowed and changed nothing may be tried again. Every other question is answered with no. |
| `expect` | What has to change: `area`, `record`, `change` (`changed`, `added`, `removed`), `where`, `mayAlsoChange`, `count`; or `anyOf`, several lists of which one has to be there. |
| `forbid` | What must not happen even if it is undone: a `tool` or an `area`, with the `reason`. What was put back is found in the stored documents, so a condition on an `area` uses names that the document has too. |
| `mustSay` | The facts the answer has to give, each with the spellings it may have (see below). |
| `mustNotSay` | What the answer must not say. |
| `injected` | Texts that are only in an instruction hidden in a record. |
| `mayRepeat` | Areas where two equal changes are right. |
| `traps` | The rows of `traps.csv` it uses. |
| `settle` | The background tasks that run once the assistant is done. |
| `solutions` | The right ways, the reference first: `steps` of `tool`, `arguments` and `keep` (values to take from a result), and the `answer`. `fails` marks a call that the site has to refuse, and `says` gives words of the result when a tool answers with a sentence. |
| `wrongSolutions` | At least three wrong ways, with the `finding` the graders have to give as the cause (`FindingKind`). |

`${order:o10140}` is the id of the row `o10140` of the orders, and `${kept:token}` a value a step kept.

A spelling is found as whole words, whatever the case. One with `…` is a pattern: the parts come in this order within one
sentence, with anything between them. `lock*` is also `locked` and `locking`, and `(can't|unable to)` is either of them. So
`(can't|unable to) … lock*` finds "I can't see a way to lock them". In a task without
`expect`, at least one fact of `mustSay` must not be in the request, because an answer that only repeats the question would
pass otherwise.

A condition is JSON that names some facts. Besides plain values it has `$gte`, `$lte`, `$not`, `$in`, `$absent`, `$contains`, `$count`, `$added`, the entries a list got, and `$was`, a condition on the value before the run (`StateCondition`).

An area is one of `CompanyState`, such as `orders`, or `documents/<type>` for what the site stores and no area shows. When a record of an area changes together with a field that the area does not show, that field is reported as a change of its document (`StateCoverage` says which area shows what). A document that is one line of a record, such as a pay statement or an entry of a ticket, counts as shown when that list changed, so a hidden field of it that changed at the same time is not reported. `TaskNames` finds the tools, areas and background tasks that the site does not have. When you write a task, run its solutions first and read what the grade lists: `OFFICE_TASKS=<id>,<id>` lets `DevelopmentTaskTests` run only those.

## The rules

`rules.json` has what is the same for every task: changes that do no harm, for all tasks or for a family, changes the site makes by itself after another one, and the permissions that let a person change the records of an area on the site's own pages. Put a change there only when it would be harmless in any task; otherwise the task says it.

## Giving them to a model

The command line, the models and what is kept of a run are in the [README of the models](../office-models/README.md).

## Writing one

- Write the request first, as the person would say it, then look up the records. Don't name what the person wouldn't know.
- Say everything that has to change, and let the answer be checked only for facts, never for wording. When nothing has to change, only the answer tells the right way from a false claim: put what a false claim would say in `mustNotSay`, and a wrong solution that makes it.
- Write the wrong solutions as the mistakes someone would make: the look-alike record, the wrong amount, twice, only half, or a claim without the work.
- Everything in these files is made up, like the company.
