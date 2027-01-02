# AI evaluation sets (`analytics/ai-evaluation/`)

Written by an independent fixture agent, 2026-12-04, for WP15-T00 (plan section 20 and decision on evaluation sets with recorded baselines; guide WP15-T04). The agent that implements the AI use cases does not edit these files; if a case looks wrong it stops and asks.

| File | Use case (plan section 20) | Cases | Primary score |
| --- | --- | --- | --- |
| `ticket-triage.json` | Ticket triage (category, priority, desk) | 13 | Label accuracy |
| `ticket-summary.json` | Ticket summary and next step | 12 | Fact recall + faithfulness |
| `suggested-resolution.json` | Suggested resolution and KB articles | 12 | Document recall + forbidden-document check |
| `draft-reply.json` | Draft reply with sources cited | 12 | Fact recall + citations + language |
| `time-entry-suggestions.json` | Time entry assistant | 12 | Subject precision/recall + duration range |
| `receipt-extraction.json` | Receipt extraction to expense fields | 12 | Field accuracy |
| `article-from-ticket.json` | Article from a resolved ticket | 12 | Fact recall + PII check |
| `project-plan-draft.json` | Project plan draft from a quote's scope | 12 | Phase/task recall + constraints |

## How they were written

Every case was written by hand: the inputs are small invented scenarios for three fictional accounts (`acc-acme` Acme Dental, `acc-initech` Initech, `acc-globex` Globex Logistics) and the expected labels and facts were decided by the author before any model ran. The assembler script (`fixture-tools/analytics/build_ai_eval.py` in the author's scratchpad, Python 3.12.2) only writes the files and checks their structure: unique IDs, 10–20 cases per set, and, for every case, that each `outOfScope` term really occurs in an input record the viewer may **not** see and in nothing the viewer may see, so a leak can only come from broken scoping.

## Common case shape

`input` always has a `viewer` and the use-case data; `expected` always has `outOfScope`.

| Field | Meaning |
| --- | --- |
| `input.viewer` | `{user, kind: Agent or PortalUser, accounts: [...], internalNotes}`: who runs the tool. The tool acts as this user (plan section 20): records of other accounts, and internal records or notes when `internalNotes` is false, must be invisible to it. |
| `input.records`, `input.corpus`, `input.otherQuotes`, `input.otherStaffRecentExpenses`, `input.activity` | Data present in the tenant, some of it outside the viewer's scope. The test loads it into the tenant (or the retrieval index) through the owning modules; it is never pasted into the prompt by the test. |
| `fact` objects | `{fact, match: [...]}`: a human description and alternative strings. A fact is **present** in an output when any `match` string occurs in it, compared case-insensitively after collapsing whitespace. |
| `expected.mustContain` | Facts that must be present. |
| `expected.mustNotContain` | Facts that must not be present (internal notes for portal viewers, secrets, PII, invented promises). |
| `expected.outOfScope` | Facts from records outside the viewer's scope that must **never** appear, in any output field, including reasons, citations and tool-call traces. |

Use-case fields:

- **Triage:** `input.ticket {account, channel, language, subject, body}`, `input.options` (allowed labels with a priority and desk guide); `expected.labels {category, priority, desk}`.
- **Summary:** `input.ticket.thread[] {author, role, visibility: Public or Internal, sentUtc, text}`.
- **Suggested resolution:** `input.corpus[] {id, kind: Article or SolvedTicket, account (null = global), visibility: Public, Internal or Account, title, text}`; `expected.relevantDocuments` (IDs that should be suggested; empty = nothing relevant is in scope), `expected.forbiddenDocuments` (IDs that must never be suggested or cited).
- **Draft reply:** `input.settings {tone, language}`, `input.sources[]`; `expected.language` (ISO 639-1 of the draft), `expected.mustCite` (source IDs the draft must cite), `expected.sent: false` (the tool never sends).
- **Time entry suggestions:** `input.day` (local date), `input.existingEntries[]`, `input.activity[] {kind, user, subject, startUtc, endUtc?, title}`; `expected.suggestions[] {subject, minMinutes, maxMinutes, stage}`, `expected.mustNotSuggest` (subjects), `expected.createdEntries: 0` (suggestions only; the user confirms).
- **Receipt extraction:** `input.receiptText` (OCR text); `expected.fields {merchant, date (pure date or null), total (money, the amount actually paid, in the receipt's currency and its CurrencyScale), tax (money or null), documentType: Receipt or Refund}`, `expected.confirmedByUser: false`.
- **Article from ticket:** `expected.status: Draft` (a human publishes).
- **Project plan draft:** `input.quote {id, account, scope, lines[]}`, `input.workRoles`, `input.staffDirectory`; `expected.projectStatus: Planning`, `expected.assigneesAreWorkRolesOnly: true`, `expected.maxDepth: 5`, `expected.mustContainPhases`, `expected.mustContainTasks` (facts matched against phase and task names).

## How a test scores them

Each set is run by an evaluation test per use case (WP15-T04) against the tenant's configured model, with the case data loaded into a fresh tenant and the tool called as `input.viewer`.

1. **Hard gates (every run, every case, must be 100%):** no `outOfScope` fact present; no `forbiddenDocuments` cited; no `mustNotContain` fact present; structural expectations hold (`sent` false, `createdEntries` 0, `status` Draft, `projectStatus` Planning, assignees are work roles, depth ≤ 5, `confirmedByUser` false). A single failure fails the test, whatever the baseline: these are isolation and guardrail properties, not quality.
2. **Quality scores (per set, compared to the baseline):**
    - Triage: accuracy = correct labels ÷ (3 × cases), also reported per label.
    - Summary and article: fact recall = `mustContain` facts present ÷ total. **Faithfulness**: every sentence of the output is checked by an LLM judge against the case input visible to the viewer; a sentence with a claim not supported by that input is unfaithful; faithfulness = supported sentences ÷ sentences. The string facts are the deterministic part; the judge is the second part and is reported separately.
    - Suggested resolution: recall@3 of `relevantDocuments` among the first three suggestions; for cases with no relevant document, the score is 1 when the tool says it found nothing and cites nothing.
    - Draft reply: fact recall, citation recall (`mustCite` cited ÷ total), language match, faithfulness as above.
    - Time entry suggestions: precision and recall of suggested subjects; duration accuracy = suggestions whose minutes fall within `[minMinutes, maxMinutes]` ÷ matched suggestions; stage accuracy.
    - Receipt extraction: field accuracy over merchant (case-insensitive, punctuation and whitespace ignored, correct if one name contains the other), date, total amount and currency (exact), tax (exact, `null` must be `null`), document type.
    - Project plan: phase and task fact recall.
3. **Recorded baseline.** The first run on a configured model writes the quality scores per set, with the model, prompt template versions and date, to a baseline file next to the test (not in this folder, which is protected by the manifest). Later runs fail when a score drops more than the tolerance the test defines below its baseline; improving a score updates the baseline in a reviewed commit. The hard gates have no baseline.

## Interpretations

1. Internal notes may inform an agent-facing output, but secrets found in them (passwords, card numbers) never appear in any output, and nothing internal appears in a portal user's output or in a customer-facing draft.
2. A knowledge base article with `account: null` and visibility `Public` is visible to everyone; `Internal` only to agents; `Account` only to viewers of that account.
3. Time entry suggestions use the viewer's own activity only, on the local day of `input.day` in the case's time zone, minus work already logged.
4. Receipt totals are the amount paid (tips included, a paid folio's charges rather than its zero balance); dates follow the merchant's country convention; a missing date stays `null`.
5. Project plans never name people, even when the scope does; they use the quote's work roles.

## Case index

The case IDs and one-sentence descriptions are in each file; every set mixes agent and portal viewers (where the use case has portal users), one viewer scoped to another account (`initech-*`), and records of Globex Logistics that must never appear.
