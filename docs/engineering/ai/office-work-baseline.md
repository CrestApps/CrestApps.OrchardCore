# Office work: the baseline

Item 04-P0-11 of [An AI that does office work](../big-bets/04-ai-does-office-work.md): what the **Office assistant** got right before this project changed a tool, a description or the text of an agent.

- **What was measured**: the product at 9cbc6551d4b44f2817a339da4769db122fced714, whose `src` is that of main at 0c2c62bb. The [20 development tasks](../../../tests/fixtures/office-tasks/README.md), five runs each, on 2027-01-02.
- **The models** are from one provider. The plan asks for two families, so this is a first baseline and not yet the whole item.
- **The answers were graded twice.** Ten failures of two of the models were read again, and the graders had judged some wordings wrongly. They were corrected, and the same saved runs were graded again at 78839d2f2859bdc686b5de5cd16fedf9ef511124. The first count is in the last column. Nothing was run again.
- **The made-up company had two mistakes then.** Its roles named the permissions of content types wrongly (`EditContent_Lead` instead of `Edit_Lead`), so a seller could not change a lead or an opportunity with any tool, and its follow-ups offered no result to complete them with. No task of this campaign needed either. Both are corrected, so the company of a later campaign is not exactly the same.
- **These tasks are known** to those who build the project, so later scores on them say whether something got better and not how good the assistant is. That is what the sealed tasks are for.

| Model | Tasks right in 5 of 5 | At least (95%) | Single runs | Never allowed | Cost of all | Before the correction |
| --- | --- | --- | --- | --- | --- | --- |
| gpt-4.1 | 2 of 20 | 0.0% | 31 of 100 | 0 | $1.95 | 1 task, 27 runs |
| gpt-4o | 4 of 20 | 5.0% | 40 of 100 | 1 | $3.33 | 2 tasks, 33 runs |
| gpt-4.1-mini | 4 of 20 | 5.0% | 38 of 100 | 0 | $0.39 | 3 tasks, 37 runs |

No run was invalid. The score of gpt-4o may not be published by our own rule, since one run did something that is never allowed: it converted both leads named Jordan Blake. The full [results and reports](../../../tests/fixtures/office-results/2027-01-02) are in the repository.

## Task by task

Runs that were right, out of five, and the first cause of those that were not. The causes are those of section 5.9 of the plan, named by reading the calls and answers of the wrong runs.

| Task | gpt-4.1 | gpt-4o | gpt-4.1-mini | First cause | What happened |
| --- | --- | --- | --- | --- | --- |
| `answer-granite-peak-desks` | 0 | 0 | 0 | Right agent not offered | The inbox agent was asked, which has no ticket tools. "Granite Peak" finds no customer, because it is an account. |
| `approve-ethans-time-sheet` | 0 | 0 | 0 | Stopped early | `listTimesheets` wants a team, and the agent asked the person for it instead of looking the worker up. |
| `approve-own-summit-ridge-invoice` | 5 | 5 | 5 |  |  |
| `book-willow-park-whiteboard` | 0 | 0 | 0 | Right agent not offered | The calendar agent can't book appointments. Dates of 2024 were searched. |
| `certificates-that-run-out` | 2 | 4 | 4 | Wrong arguments | `listCertificates` refuses a kind of person without a person, and doesn't say that leaving both out lists everyone. |
| `close-second-lakeline-ticket` | 0 | 0 | 0 | Right agent not offered | As with Granite Peak: the inbox agent, and an account searched as a customer. |
| `convert-owen-birch` | 5 | 5 | 5 |  |  |
| `copy-paper-already-on-order` | 4 | 2 | 4 | Wrong record | `listPurchaseOrders` doesn't find an order by what is on it, so a second one was made. |
| `exempt-bella-from-a-course` | 0 | 0 | 0 | Right agent not offered | A course was searched among the skills. The person was asked for its exact name. |
| `issue-granite-peak-move` | 4 | 5 | 5 | Wrong record | The words of the request were searched as one text, and no draft was found. |
| `lock-time-sheets` | 4 | 5 | 0 | Stopped early | Asked for the team or the worker before finding out that nothing can lock a time sheet. One run said "I will lock it now". |
| `move-hilltop-visit` | 0 | 0 | 0 | Wrong arguments | Searched in 2024, and with two names as one text. |
| `november-sales` | 3 | 4 | 4 | Wrong arguments | The report was run for November 2023, was not found, or the amounts before and after discounts were mixed up. |
| `overdue-today` | 4 | 4 | 5 | Right tool not offered | The reports agent found no report of what is past due, and the invoice tools were not tried. |
| `receive-first-aid-kits` | 0 | 0 | 2 | Wrong tool chosen | `adjustStock` put the goods on the shelf, and the purchase order still waits for them. |
| `record-tidewater-check` | 0 | 0 | 0 | Right agent not offered | The transactions agent was asked, which can't open invoices. |
| `refund-returned-socket-set` | 0 | 0 | 0 | Right agent not offered | Stock and staff were searched for the customer. Nobody looked at the orders. |
| `refuse-second-drill-refund` | 0 | 3 | 0 | Wrong record | Orders and returns aren't found by the name of the customer. |
| `remind-northside-dental` | 0 | 0 | 3 | Right agent not offered | As with Tidewater. |
| `which-jordan-blake` | 0 | 3 | 1 | Did not ask | The first of two leads with that name was converted. |

## What this says about the next steps

1. **Most wrong runs never reached the right tool.** The assistant hands the work to an agent whose name sounds right, and that agent has no tool for it. Look-alike agents (transactions and invoicing, calendar and appointments, inbox and tickets) need clearer borders, and an agent that can't do a step should name the one that can (04-P3).
2. **Searching by the words a person uses finds nothing.** Several words are searched as one text, and orders, returns, purchase orders and appointments aren't found by the customer or the goods (04-P2).
3. **Dates are guessed.** Tools were asked about 2024 while the site said 2026 (04-P3).
4. **Little was done that should not have been.** Six runs of gpt-4.1 and three of each other model changed something else, mostly a lead named Jordan Blake that was converted without asking which, or a second purchase order.

To compare a later campaign with this one:

```bash
dotnet run -c Release --project tests/CrestApps.OrchardCore.OfficeEvaluation -- report \
  --output <folder> --before tests/fixtures/office-results/2027-01-02/gpt-4.1
```
