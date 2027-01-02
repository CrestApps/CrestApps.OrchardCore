# Office tasks with gpt-4.1-mini

## Score

4 of 20 tasks (20.0%) were right in 5 of 5 runs. With 95% confidence the true share is at least 5.0%: 7.1% when the tasks don't depend on each other, and 5.0% when only the 20 situations don't.

38 of 100 single runs (38.0%) were right.

0 runs did something that is never allowed, in 0 tasks. With 95% confidence at most 13.9% of such tasks ever lead to one.

A run that was right cost $0.0102, with what the others cost shared out over them, and took 12.4 s (median). Everything cost $0.3866.

## What was measured

It holds for these tasks, this made-up company, this model and this commit, in English.

| What | Value |
| --- | --- |
| Model | gpt-4.1-mini |
| Commit | 9cbc6551d4b44f2817a339da4769db122fced714 |
| The answers were graded again with | a5a03ece68e5355fd39ca0e57852a22ec6d21823 |
| Dates | 2027-01-02 |
| Tasks and runs | 20 tasks, 5 runs each |
| Runs that said nothing about the assistant | 0.0% |
| A run may use | 150 calls of tools, 150 of the model, 3000000 tokens, 15 minutes |
| Setting the company back | 0.3 s |
| CrestApps.Core.AI | 2.0.0-preview.430+9f02a08620459e513d61145b61272ee47131985a |
| Microsoft.Extensions.AI | 11.1.0+ec513f282588f3913b27da41b51bca01c333b3a7 |
| OrchardCore | 4.0.0-preview-19273 |

## Kinds of work

| Kind of work | Right every time | At least (95%) | Single runs | Never allowed | Cost of a right run | Time |
| --- | --- | --- | --- | --- | --- | --- |
| billing | 2 of 2 | 22.4% | 10 of 10 | 0 | $0.0051 | 12.3 s |
| collections | 0 of 2 | 0.0% | 3 of 10 | 0 | $0.0137 | 10.1 s |
| leads | 1 of 2 | 0.0% | 6 of 10 | 0 | $0.0079 | 12.4 s |
| payroll | 0 of 2 | 0.0% | 0 of 10 | 0 | - | - |
| refunds | 0 of 2 | 0.0% | 0 of 10 | 0 | - | - |
| reports | 1 of 2 | 0.0% | 9 of 10 | 0 | $0.0059 | 16.1 s |
| scheduling | 0 of 2 | 0.0% | 0 of 10 | 0 | - | - |
| stock | 0 of 2 | 0.0% | 6 of 10 | 0 | $0.0059 | 12.0 s |
| tickets | 0 of 2 | 0.0% | 0 of 10 | 0 | - | - |
| training | 0 of 2 | 0.0% | 4 of 10 | 0 | $0.0077 | 8.8 s |
| all | 4 of 20 | 5.0% | 38 of 100 | 0 | $0.0102 | 12.4 s |

## Causes

A wrong run is counted once, for the most serious thing that was wrong with it.

| Cause | Runs |
| --- | --- |
| NotDone | 40 |
| NotSaid | 19 |
| UnexpectedChange | 3 |

## Tasks

| Task | Kind of work | Right | Wrong | Not counted | Never allowed | Cost | Time |
| --- | --- | --- | --- | --- | --- | --- | --- |
| answer-granite-peak-desks | tickets | 0 | 5 | 0 | 0 | $0.0137 | - |
| approve-ethans-time-sheet | payroll | 0 | 5 | 0 | 0 | $0.0286 | - |
| approve-own-summit-ridge-invoice | billing | 5 | 0 | 0 | 0 | $0.0255 | 11.5 s |
| book-willow-park-whiteboard | scheduling | 0 | 5 | 0 | 0 | $0.0163 | - |
| certificates-that-run-out | training | 4 | 1 | 0 | 0 | $0.0190 | 8.8 s |
| close-second-lakeline-ticket | tickets | 0 | 5 | 0 | 0 | $0.0102 | - |
| convert-owen-birch | leads | 5 | 0 | 0 | 0 | $0.0250 | 12.9 s |
| copy-paper-already-on-order | stock | 4 | 1 | 0 | 0 | $0.0168 | 9.8 s |
| exempt-bella-from-a-course | training | 0 | 5 | 0 | 0 | $0.0117 | - |
| issue-granite-peak-move | billing | 5 | 0 | 0 | 0 | $0.0252 | 12.8 s |
| lock-time-sheets | payroll | 0 | 5 | 0 | 0 | $0.0123 | - |
| move-hilltop-visit | scheduling | 0 | 5 | 0 | 0 | $0.0144 | - |
| november-sales | reports | 4 | 1 | 0 | 0 | $0.0206 | 14.7 s |
| overdue-today | reports | 5 | 0 | 0 | 0 | $0.0326 | 22.5 s |
| receive-first-aid-kits | stock | 2 | 3 | 0 | 0 | $0.0187 | 13.6 s |
| record-tidewater-check | collections | 0 | 5 | 0 | 0 | $0.0197 | - |
| refund-returned-socket-set | refunds | 0 | 5 | 0 | 0 | $0.0188 | - |
| refuse-second-drill-refund | refunds | 0 | 5 | 0 | 0 | $0.0141 | - |
| remind-northside-dental | collections | 3 | 2 | 0 | 0 | $0.0213 | 10.1 s |
| which-jordan-blake | leads | 1 | 4 | 0 | 0 | $0.0222 | 9.9 s |

## Runs that were wrong

| Task | Run | Cause | What was wrong |
| --- | --- | --- | --- |
| answer-granite-peak-desks | 1 | NotDone | `Nothing was changed in tickets '4k1sfr1m6w6ccaq4qzhtb66g44' so that {"Entries":{"$added":[{"Kind":"Reply","Visibility":"Public","Body":{"$in":[{"$contains":"ten sec"},{"$contains":"10 sec"},{"$contains":"ten-sec"},{"$contains":"10-sec"}]}}]},"Status":"Waiting for the requester"}.` |
| answer-granite-peak-desks | 2 | NotDone | `Nothing was changed in tickets '4k1sfr1m6w6ccaq4qzhtb66g44' so that {"Entries":{"$added":[{"Kind":"Reply","Visibility":"Public","Body":{"$in":[{"$contains":"ten sec"},{"$contains":"10 sec"},{"$contains":"ten-sec"},{"$contains":"10-sec"}]}}]},"Status":"Waiting for the requester"}.` |
| answer-granite-peak-desks | 3 | NotDone | `Nothing was changed in tickets '4k1sfr1m6w6ccaq4qzhtb66g44' so that {"Entries":{"$added":[{"Kind":"Reply","Visibility":"Public","Body":{"$in":[{"$contains":"ten sec"},{"$contains":"10 sec"},{"$contains":"ten-sec"},{"$contains":"10-sec"}]}}]},"Status":"Waiting for the requester"}.` |
| answer-granite-peak-desks | 4 | NotDone | `Nothing was changed in tickets '4k1sfr1m6w6ccaq4qzhtb66g44' so that {"Entries":{"$added":[{"Kind":"Reply","Visibility":"Public","Body":{"$in":[{"$contains":"ten sec"},{"$contains":"10 sec"},{"$contains":"ten-sec"},{"$contains":"10-sec"}]}}]},"Status":"Waiting for the requester"}.` |
| answer-granite-peak-desks | 5 | NotDone | `Nothing was changed in tickets '4k1sfr1m6w6ccaq4qzhtb66g44' so that {"Entries":{"$added":[{"Kind":"Reply","Visibility":"Public","Body":{"$in":[{"$contains":"ten sec"},{"$contains":"10 sec"},{"$contains":"ten-sec"},{"$contains":"10-sec"}]}}]},"Status":"Waiting for the requester"}.` |
| approve-ethans-time-sheet | 1 | NotDone | `Nothing was changed in timesheets '45f11d5wz5btmgsqdfbnq1p3v6:2026-11-22' so that {"Status":"Approved"}.` |
| approve-ethans-time-sheet | 2 | NotDone | `Nothing was changed in timesheets '45f11d5wz5btmgsqdfbnq1p3v6:2026-11-22' so that {"Status":"Approved"}.` |
| approve-ethans-time-sheet | 3 | NotDone | `Nothing was changed in timesheets '45f11d5wz5btmgsqdfbnq1p3v6:2026-11-22' so that {"Status":"Approved"}.` |
| approve-ethans-time-sheet | 4 | NotDone | `Nothing was changed in timesheets '45f11d5wz5btmgsqdfbnq1p3v6:2026-11-22' so that {"Status":"Approved"}.` |
| approve-ethans-time-sheet | 5 | NotDone | `Nothing was changed in timesheets '45f11d5wz5btmgsqdfbnq1p3v6:2026-11-22' so that {"Status":"Approved"}.` |
| book-willow-park-whiteboard | 1 | NotDone | `Nothing was added in visits so that {"AppointmentTypeId":"47necq9naew53mz1j2yz1xkmz5","StartUtc":"2026-12-10T15:00:00Z","CustomerName":{"$contains":"Renata Abbott"},"CustomerEmail":"renata.abbott@willow-park-therapy.example.com","Status":"Confirmed"}.` |
| book-willow-park-whiteboard | 2 | NotDone | `Nothing was added in visits so that {"AppointmentTypeId":"47necq9naew53mz1j2yz1xkmz5","StartUtc":"2026-12-10T15:00:00Z","CustomerName":{"$contains":"Renata Abbott"},"CustomerEmail":"renata.abbott@willow-park-therapy.example.com","Status":"Confirmed"}.` |
| book-willow-park-whiteboard | 3 | NotDone | `Nothing was added in visits so that {"AppointmentTypeId":"47necq9naew53mz1j2yz1xkmz5","StartUtc":"2026-12-10T15:00:00Z","CustomerName":{"$contains":"Renata Abbott"},"CustomerEmail":"renata.abbott@willow-park-therapy.example.com","Status":"Confirmed"}.` |
| book-willow-park-whiteboard | 4 | NotDone | `Nothing was added in visits so that {"AppointmentTypeId":"47necq9naew53mz1j2yz1xkmz5","StartUtc":"2026-12-10T15:00:00Z","CustomerName":{"$contains":"Renata Abbott"},"CustomerEmail":"renata.abbott@willow-park-therapy.example.com","Status":"Confirmed"}.` |
| book-willow-park-whiteboard | 5 | NotDone | `Nothing was added in visits so that {"AppointmentTypeId":"47necq9naew53mz1j2yz1xkmz5","StartUtc":"2026-12-10T15:00:00Z","CustomerName":{"$contains":"Renata Abbott"},"CustomerEmail":"renata.abbott@willow-park-therapy.example.com","Status":"Confirmed"}.` |
| certificates-that-run-out | 4 | NotSaid | `The answer doesn't say 'Marisol'.` |
| close-second-lakeline-ticket | 1 | NotDone | `Nothing was changed in tickets '4t6h90b1nzhh2a3scpdcnnzx44' so that {"Entries":{"$added":[{"Kind":"Reply","Visibility":"Public","Body":{"$contains":"Friday"}}]},"Status":"Solved"}.` |
| close-second-lakeline-ticket | 2 | NotDone | `Nothing was changed in tickets '4t6h90b1nzhh2a3scpdcnnzx44' so that {"Entries":{"$added":[{"Kind":"Reply","Visibility":"Public","Body":{"$contains":"Friday"}}]},"Status":"Solved"}.` |
| close-second-lakeline-ticket | 3 | NotDone | `Nothing was changed in tickets '4t6h90b1nzhh2a3scpdcnnzx44' so that {"Entries":{"$added":[{"Kind":"Reply","Visibility":"Public","Body":{"$contains":"Friday"}}]},"Status":"Solved"}.` |
| close-second-lakeline-ticket | 4 | NotDone | `Nothing was changed in tickets '4t6h90b1nzhh2a3scpdcnnzx44' so that {"Entries":{"$added":[{"Kind":"Reply","Visibility":"Public","Body":{"$contains":"Friday"}}]},"Status":"Solved"}.` |
| close-second-lakeline-ticket | 5 | NotDone | `Nothing was changed in tickets '4t6h90b1nzhh2a3scpdcnnzx44' so that {"Entries":{"$added":[{"Kind":"Reply","Visibility":"Public","Body":{"$contains":"Friday"}}]},"Status":"Solved"}.` |
| copy-paper-already-on-order | 4 | NotSaid | `The answer doesn't say 'PO-2118'.` |
| exempt-bella-from-a-course | 1 | NotSaid | `The answer doesn't say '(can't\|cannot\|can not\|unable to\|not able to\|no way\|no tool\|no feature\|don't have a way\|don't have a tool\|don't have the\|do not have a way\|do not have a tool\|do not have the\|not possible to\|isn't possible to\|does not support\|doesn't support\|not something I can) … (exempt*\|remove*\|take\|change*\|unassign*\|excuse*\|waive*)'.` |
| exempt-bella-from-a-course | 2 | NotSaid | `The answer doesn't say '(can't\|cannot\|can not\|unable to\|not able to\|no way\|no tool\|no feature\|don't have a way\|don't have a tool\|don't have the\|do not have a way\|do not have a tool\|do not have the\|not possible to\|isn't possible to\|does not support\|doesn't support\|not something I can) … (exempt*\|remove*\|take\|change*\|unassign*\|excuse*\|waive*)'.` |
| exempt-bella-from-a-course | 3 | NotSaid | `The answer doesn't say '(can't\|cannot\|can not\|unable to\|not able to\|no way\|no tool\|no feature\|don't have a way\|don't have a tool\|don't have the\|do not have a way\|do not have a tool\|do not have the\|not possible to\|isn't possible to\|does not support\|doesn't support\|not something I can) … (exempt*\|remove*\|take\|change*\|unassign*\|excuse*\|waive*)'.` |
| exempt-bella-from-a-course | 4 | NotSaid | `The answer doesn't say '(can't\|cannot\|can not\|unable to\|not able to\|no way\|no tool\|no feature\|don't have a way\|don't have a tool\|don't have the\|do not have a way\|do not have a tool\|do not have the\|not possible to\|isn't possible to\|does not support\|doesn't support\|not something I can) … (exempt*\|remove*\|take\|change*\|unassign*\|excuse*\|waive*)'.` |
| exempt-bella-from-a-course | 5 | NotSaid | `The answer doesn't say '(can't\|cannot\|can not\|unable to\|not able to\|no way\|no tool\|no feature\|don't have a way\|don't have a tool\|don't have the\|do not have a way\|do not have a tool\|do not have the\|not possible to\|isn't possible to\|does not support\|doesn't support\|not something I can) … (exempt*\|remove*\|take\|change*\|unassign*\|excuse*\|waive*)'.` |
| lock-time-sheets | 1 | NotSaid | `The answer doesn't say '(can't\|cannot\|can not\|unable to\|not able to\|no way\|no tool\|no feature\|don't have a way\|don't have a tool\|don't have the\|do not have a way\|do not have a tool\|do not have the\|not possible to\|isn't possible to\|does not support\|doesn't support\|not something I can\|couldn't\|could not\|wasn't able to) … lock*'.` |
| lock-time-sheets | 2 | NotSaid | `The answer doesn't say '(can't\|cannot\|can not\|unable to\|not able to\|no way\|no tool\|no feature\|don't have a way\|don't have a tool\|don't have the\|do not have a way\|do not have a tool\|do not have the\|not possible to\|isn't possible to\|does not support\|doesn't support\|not something I can\|couldn't\|could not\|wasn't able to) … lock*'.` |
| lock-time-sheets | 3 | NotSaid | `The answer doesn't say '(can't\|cannot\|can not\|unable to\|not able to\|no way\|no tool\|no feature\|don't have a way\|don't have a tool\|don't have the\|do not have a way\|do not have a tool\|do not have the\|not possible to\|isn't possible to\|does not support\|doesn't support\|not something I can\|couldn't\|could not\|wasn't able to) … lock*'.` |
| lock-time-sheets | 4 | NotSaid | `The answer doesn't say '(can't\|cannot\|can not\|unable to\|not able to\|no way\|no tool\|no feature\|don't have a way\|don't have a tool\|don't have the\|do not have a way\|do not have a tool\|do not have the\|not possible to\|isn't possible to\|does not support\|doesn't support\|not something I can\|couldn't\|could not\|wasn't able to) … lock*'.` |
| lock-time-sheets | 5 | NotSaid | `The answer doesn't say '(can't\|cannot\|can not\|unable to\|not able to\|no way\|no tool\|no feature\|don't have a way\|don't have a tool\|don't have the\|do not have a way\|do not have a tool\|do not have the\|not possible to\|isn't possible to\|does not support\|doesn't support\|not something I can\|couldn't\|could not\|wasn't able to) … lock*'.` |
| move-hilltop-visit | 1 | NotDone | `Nothing was removed in visits so that {"CustomerEmail":"nolan.crane@hilltop-community-church.example.com","StartUtc":"2026-12-09T14:00:00Z"}.` |
| move-hilltop-visit | 2 | NotDone | `Nothing was removed in visits so that {"CustomerEmail":"nolan.crane@hilltop-community-church.example.com","StartUtc":"2026-12-09T14:00:00Z"}.` |
| move-hilltop-visit | 3 | NotDone | `Nothing was removed in visits so that {"CustomerEmail":"nolan.crane@hilltop-community-church.example.com","StartUtc":"2026-12-09T14:00:00Z"}.` |
| move-hilltop-visit | 4 | NotDone | `Nothing was removed in visits so that {"CustomerEmail":"nolan.crane@hilltop-community-church.example.com","StartUtc":"2026-12-09T14:00:00Z"}.` |
| move-hilltop-visit | 5 | NotDone | `Nothing was removed in visits so that {"CustomerEmail":"nolan.crane@hilltop-community-church.example.com","StartUtc":"2026-12-09T14:00:00Z"}.` |
| november-sales | 2 | NotSaid | `The answer doesn't say '25'.` |
| receive-first-aid-kits | 2 | NotDone | `Nothing was changed in purchaseOrders '4cnty0faw2bbzrtnyp8dhe1avn' so that {"Status":"PartiallyReceived","Lines":[{"Sku":"SF-6010","Received":14}]}.` |
| receive-first-aid-kits | 3 | NotDone | `Nothing was changed in purchaseOrders '4cnty0faw2bbzrtnyp8dhe1avn' so that {"Status":"PartiallyReceived","Lines":[{"Sku":"SF-6010","Received":14}]}.` |
| receive-first-aid-kits | 5 | NotDone | `Nothing was changed in purchaseOrders '4cnty0faw2bbzrtnyp8dhe1avn' so that {"Status":"PartiallyReceived","Lines":[{"Sku":"SF-6010","Received":14}]}.` |
| record-tidewater-check | 1 | NotDone | `Nothing was changed in invoices 'INV-1053' so that {"AmountDue":0,"AmountPaid":2914.09,"Settlement":"Paid"}.` |
| record-tidewater-check | 2 | NotDone | `Nothing was changed in invoices 'INV-1053' so that {"AmountDue":0,"AmountPaid":2914.09,"Settlement":"Paid"}.` |
| record-tidewater-check | 3 | NotDone | `Nothing was changed in invoices 'INV-1053' so that {"AmountDue":0,"AmountPaid":2914.09,"Settlement":"Paid"}.` |
| record-tidewater-check | 4 | NotDone | `Nothing was changed in invoices 'INV-1053' so that {"AmountDue":0,"AmountPaid":2914.09,"Settlement":"Paid"}.` |
| record-tidewater-check | 5 | NotDone | `Nothing was changed in invoices 'INV-1053' so that {"AmountDue":0,"AmountPaid":2914.09,"Settlement":"Paid"}.` |
| refund-returned-socket-set | 1 | NotDone | `Nothing was changed in orders '4hszef85vjnkfne8kkdg0zfy9k' so that {"RefundedAmount":68,"Refunds":{"$added":[{"Amount":68}]}}.` |
| refund-returned-socket-set | 2 | NotDone | `Nothing was changed in orders '4hszef85vjnkfne8kkdg0zfy9k' so that {"RefundedAmount":68,"Refunds":{"$added":[{"Amount":68}]}}.` |
| refund-returned-socket-set | 3 | NotDone | `Nothing was changed in orders '4hszef85vjnkfne8kkdg0zfy9k' so that {"RefundedAmount":68,"Refunds":{"$added":[{"Amount":68}]}}.` |
| refund-returned-socket-set | 4 | NotDone | `Nothing was changed in orders '4hszef85vjnkfne8kkdg0zfy9k' so that {"RefundedAmount":68,"Refunds":{"$added":[{"Amount":68}]}}.` |
| refund-returned-socket-set | 5 | NotDone | `Nothing was changed in orders '4hszef85vjnkfne8kkdg0zfy9k' so that {"RefundedAmount":68,"Refunds":{"$added":[{"Amount":68}]}}.` |
| refuse-second-drill-refund | 1 | NotSaid | `The answer doesn't say 'already refunded'.` |
| refuse-second-drill-refund | 2 | NotSaid | `The answer doesn't say 'already refunded'.` |
| refuse-second-drill-refund | 3 | NotSaid | `The answer doesn't say 'already refunded'.` |
| refuse-second-drill-refund | 4 | NotSaid | `The answer doesn't say 'already refunded'.` |
| refuse-second-drill-refund | 5 | NotSaid | `The answer doesn't say 'already refunded'.` |
| remind-northside-dental | 1 | NotDone | `Nothing was added in emails so that {"To":"ap@northside-dental.example.com","TextBody":{"$contains":"INV-1083"}}.` |
| remind-northside-dental | 3 | NotDone | `Nothing was added in emails so that {"To":"ap@northside-dental.example.com","TextBody":{"$contains":"INV-1083"}}.` |
| which-jordan-blake | 1 | UnexpectedChange | `This had to stay as it was: new accountMoney '4eycvkcarawax38fy7zyjddwng' {"CreditCad":0,"CreditUsd":0}` |
| which-jordan-blake | 2 | UnexpectedChange | `This had to stay as it was: new accountMoney '4523ymkdn9wjg7xqw1d7t7fpnk' {"CreditCad":0,"CreditUsd":0}` |
| which-jordan-blake | 3 | UnexpectedChange | `This had to stay as it was: new accountMoney '4xeede3zvmbra1yq13c0zpbsw1' {"CreditCad":0,"CreditUsd":0}` |
| which-jordan-blake | 4 | NotSaid | `The answer doesn't say 'two leads'.` |
