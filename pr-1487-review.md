# Review of PR 1487: request changes

Scope: 1,491 files, about +149k / -11k lines, about 555 new AI tools in about 40 modules. CI is green (build, unit, feature activation, integration, JS, docs validation, CodeQL). I read the code on `origin/pr-1487` and ran nothing locally.

**Verdict: not mergeable as it is.** There are three blockers (authorization model, approval kinds, confirmed bugs). The docs are complete and the naming is mostly consistent.

How sure each statement is:
- **Confirmed** means I read the code on the PR branch myself.
- **Reported** means a scan or review pass found it and I did not re-read it.
- Figures are counts from a regex pass and are approximate.

## 1. Blocker: permission and sign-in checks inside tool bodies

About 300 check lines were added across about 130 tool files. The PR description says "every tool checks the same permission as the admin page it mirrors."

- Many new tools inherit a base-class gate that refuses a caller who is not signed in (`BankingAIToolBase`, `LearningToolBase`, and about 45 similar base classes).
- 79 new `AgentToolAuthorization.IsAuthorizedAsync` calls and 14 new `caller is null` gates (approximate counts from a scan).
- `src/Modules/CrestApps.OrchardCore.Payroll/.../PayrollAITools.cs:48` adds a confirmed-password gate, so these tools can only run in a signed-in browser chat.

Why this is wrong for these tools:
- The same tool runs from MCP (API key principal has a name and an id but no roles, so every `AuthorizeAsync` fails), anonymous visitors on public profiles, phone and SMS agents, workflows and post-session tasks. None of these has a signed-in user.
- The 2026-12-03 decision removed this pattern from #1319 for the same reason. This PR brings it back and adds about 300 more.

### Direction

Authorization moves out of tool bodies into declarations on the registration, enforced by the pipeline.

1. **Each tool declares exactly one of:**
   - the Orchard permission of the admin action it mirrors, `.RequirePermission(p)`;
   - a policy class when the rule depends on the record or the arguments, `.RequirePolicy<T>()`, which runs at call time and hands the authorized record to the tool;
   - `.AnonymousSafe()` when it only reads public data or acts on the caller's own session;
   - otherwise the `AccessAITool_{name}` fallback.
2. **`AccessAITool_{name}` is registered only for fallback tools** (about 20% of tools), not for every tool.
3. **Before the model sees any tool, it is offered only:** anonymous-safe tools for everyone, other tools only when a signed-in person holds the declared permission, and tools the profile (and, for an agent's inner tool, the agent too) explicitly delegates.
4. **Delegating** a non-anonymous-safe tool needs `AccessAnyAITool` and shows a warning. Security and Destructive tools are never delegated where untrusted callers can reach (anonymous, phone, SMS, API key).
5. **A caller with no person gets anonymous-safe or delegated tools only.** Each entry point sets the caller type explicitly. Do not infer it from `HttpContext`.
6. **"My..." tools** need an identified caller and refuse otherwise. Phone and SMS "my..." tools need the contact's identity, not an Orchard user, and refuse until one exists.
7. **Tool bodies keep only invariants:** cannot delete your own account or the only admin, default-shell-only tenant tools, the "assistant cannot rewire itself" rule, feature-on checks, and the caller's identity for "my..." tools.

### What this PR must do now

- **Registration API in CrestApps.Core first.** Add `AnonymousSafe()`, `RequirePermission(...)` and `RequirePolicy<T>()` as extensions on the tool registration builder in a separate CrestApps.Core PR, then bump the Core package here. If Core cannot take them in time, an interim Orchard-side extension is acceptable, but the API should end up in Core so every host shares it.
- Turn each in-body check into a declaration, one for one, then delete the check from the body.
- **Evaluate every tool that existed before this PR too** (see "Tools that already exist" below), not only the 555 new ones.
- Add a guard test that fails any tool that declares nothing, any Security or Destructive tool marked anonymous-safe, and any data-changing tool of kind Read.
- Add an Orchard-side wrapper that enforces each declaration at call time when a person is present. With no person it allows the call, so phone and SMS behavior does not change before the follow-up lands. Without this wrapper, deleting the checks would leave nothing enforcing them.
- Do not add any new in-body checks.

### What belongs in a follow-up (CrestApps.Core plus the Orchard AI module)

- Caller classes (signed-in person, anonymous visitor, service identity, channel, background) so that `null` stops meaning "trusted"; filtering in `DefaultToolMaterializer`; the closure across agents (stricter side wins, as `ToolApprovalPolicy.ForAgent` already does).
- One validating handler on profile and template save covering the editor, the API, recipes and the AI tools. On main, `AIProfilesApiEndpoints` Create and Update check no tools, and `AIProfileToolsDisplayDriver.UpdateAsync` intersects posted keys with every selectable tool, so SEC-A3 exploit (a) is still possible. Include attached agents and always-available agents in the checked set.
- Treat phone, SMS and messaging as untrusted reach (`AIConfigurationGuard.cs:111-112` skips them today).
- MCP by mode: None = anonymous-safe only, ApiKey = the allow-list is the admin's consent, OpenId = person rules.
- Migrate main's 255 call sites and 45 null gates; the upgrade migration; picker badges and chips; audit fields.
- Upgrade migration: mark every tool attached today as "delegated (legacy)" with the migration date so phone, SMS, workflows and MCP with an API key behave as before. Drop Security and Destructive tools on profiles untrusted callers can reach, with an admin notice and report. Show a "legacy delegation" banner in the editor until re-confirmed.

### Tools that already exist

The new model applies to every tool, not only the ones in this PR. Main has about 700 tools registered before this PR, including the tools that shipped in v2. Each one must be evaluated and classified in the same way:

- Map it to the Orchard permission of the admin action it mirrors, or give it a policy class, or mark it `AnonymousSafe()`, or leave it on the `AccessAITool_{name}` fallback because no Orchard permission exists.
- Remove its in-body check once the declaration is in place (main has 255 `IsAuthorizedAsync`/`GetCaller` call sites and 45 `caller is null` gates).
- Record the result for each tool in the docs (a Permission column on the tool tables), so users can see what each tool now needs.
- The guard test must cover these tools as well; a tool that declares nothing fails the build.

The tools that shipped in v2 are the highest risk for users. Roles may already be granted `AccessAITool_{name}` for them, so the change in "Release notes" below hits them first. List the v2 tools whose required permission changes in the migration guide.

### Release notes (breaking changes)

1. `AccessAITool_{name}` is no longer enough for tools mapped to an Orchard permission; the user needs the mapped permission. This applies to tools that existed before this PR, in particular those that shipped in v2. Anyone who granted `AccessAITool_X` to a role for such a tool must now grant the mapped permission instead.
2. `AccessAITool_{name}` now exists only for tools with no Orchard permission. `AccessAnyAITool` implies only those.
3. Roles that hold a mapped permission, such as ManageUsers, can use the AI tool once a profile attaches it (approval still applies to Destructive and Security tools).
4. Old `AccessAITool_*` role claims for removed permissions stay stored but stop appearing in the role editor.
5. Do not auto-grant mapped permissions on upgrade. List the roles that held an `AccessAITool_X` for a now-mapped tool in an admin report, with the permission each one needs now.
6. Profiles, templates, agents and MCP allow-lists that carry tools today keep working through the "delegated (legacy)" migration until their authors re-confirm them.

## 2. Blocker: tools that change data without an approval kind

Kinds `Destructive`, `External` and `Security` ask for approval by default; `Write` and no kind do not. About 30 tools that change data or money have `Write` or nothing. Fix the kind before the in-body checks are removed, because the check currently is the only protection.

- **Money and pay:** `createPayRun`, `calculatePayRun`, `addPayRunInput` (can cancel approvals on approved runs), `recordTaxReturnPayment`, `saveTaxRule`, `saveTaxTable`, `saveIncomeTaxRule`, `setCheckCleared`, `setNextCheckNumber`, `reinstateInvoice`, `recordEstimateDecision`, `recordRegisterCashMovement`.
- **Grades and learning:** `gradeSurveyResponse`, `changeSurveyResponseScore`, `regradeSurveyResponse`, `gradeCourseworkSubmission`, `setEnrollmentStatus`, `approveCourseCompletion`, `extendEnrollment`, `setCourseStaff`, `grantSurveyAccommodation`, `importLearningPackage`, `importQuestionBankFile`.
- **Products that publish immediately:** `setProductPriceTiers`, `setProductAddOns`, `setProductBundleItems`, `setProductVendor`, `setProductBooking` and siblings. `saveProduct` asks, the siblings do not.
- **CRM and messaging:** `updateOmnichannelActivities` (bulk), `recordContactOptOut`, `setNumberNotInService`, `setTextingAgents`, `setOutboundLineAgents`, `saveEmailAddressSettings`, `saveSubjectFlowSettings`, `cancelMarketingCampaign`.
- **Admin and platform:** `saveQuery` (can create SQL queries that read any table; today it is `.AsWrite()` and protected only by an in-body check that this design removes, so it must become Security), `saveCustomSettings`, `previewDataPipeline`, `resetIndexProfile`, `saveDataPipelineDraft`, `evaluateAIConversation`, `reanalyzeAIConversation`, `checkEFilingStatus` (no kind but writes).
- **`saveAgentFeedTarget`** stores a bearer key and should be Security.

Fine as they are: `payMyInvoices` and `payMyTransaction` only build links.

Keep approvals selective. Ask only for irreversible, external, security and money actions, so people do not click through. Where nobody can be asked (phone, SMS, workflows) the profile's audited auto-approve policy applies, or the tool does not run (`ApprovalUnavailableAIFunction`). Registration tests assert only the approval boolean, not kinds. Add kind assertions.

## 3. Blocker: bugs

### Confirmed by me

1. **`saveAgentFeedTarget` keeps a stored secret when the URL changes.** `Feeds/AcpFeedTargetRules.cs` copies `BearerToken = existing.BearerToken` and `ApplySecret(..., target.BearerToken, row.BearerToken)` keeps it when `baseUrl` changes. An edit that points the target at another host sends the old bearer key there. Clear the stored secret when the base URL changes, or require the new key.
2. **`importLearningPackage` does not normalize `mediaPath`.** `Learning.Packages/AITools/ImportLearningPackageTool.cs` only does `TrimStart('/')`, with no `..` normalization. The folder permission check uses the raw string, and the file is looked up before the permission check.
3. **`importDeploymentPackage` has a zip-bomb risk.** `AI.Agent/Deployment/ImportDeploymentPackageTool.cs` caps only the compressed size before `archive.ExtractToDirectory`. Cap the total uncompressed size and entry count. It also returns the raw IOException text as "could not be read as a .zip".
4. **`setTextingAgents` clears the list when `agents` is omitted.** `Omnichannel.Messaging/AI/MessagingSetupTools.cs:92-94` treats a missing `agents` argument as an empty list, so a call without it removes every texting agent from the address, even though the schema marks it required. Reject a missing argument.
5. **`setLearningCohorts` throws on two cohorts with the same name.** `Learning/AITools/SetLearningCohortsTool.cs:72` uses `SingleOrDefault` on a case-insensitive name match. Report the ambiguity instead.
6. **`deleteAIConversation` skips the privacy service for your own conversation.** `AI.Agent/ChatSessions/DeleteAIConversationTool.cs` uses `isOwn ? null : privacy` and then `sessionManager.DeleteAsync`. Another person's conversation goes through `AIConversationPrivacyService` (evaluations and privacy-handler data go with it). Check what the History page does for your own conversation and use the same path.

### Reported, not re-checked

- `Sitemaps/SitemapIndexTools.cs:283-297` uses `withErrors = allPurged ? null : true`, which looks inverted compared with `Media/MediaSetupTools.cs:349` (`hadErrors ? true : null`).
- `controlMySoftPhoneCall` reports `requested` when nothing was delivered.
- `updateAIProfileSettings` skips `AIConfigurationGuard.CheckCapabilityChangeAsync` on the template path.
- `ListChatInteractionsTool` loads every user's interactions.
- `IssueCheck` and `createDisbursement` have no idempotency.
- `requestPunchCorrection` falls back to UTC.
- POS assumes two-decimal currencies.

## 4. Naming and descriptions

Mostly consistent: camelCase, verb-first, Title Case titles, descriptions end with a period. Fix:

- The name constant is `ToolName` in Payroll, Workforce, TimeTracker, Calendars and WorkOrders, but `TheName` elsewhere; Surveys uses `SurveysAIConstants.Tools.*`. Pick one.
- Sentence-case titles in Tickets, Workforce, Invoicing and ServiceLevels.
- Names that are not verb-first: `payrollMyPayStatement`, `payRunChanges`, `workforceRequestTimeOff`.
- `setStoreMarket` only builds links and reads like a setter; `getStoreMarketLink` would fit.
- `saveMyAvailability` has a description that starts with "Reads...".
- Registered descriptions often differ from the tool class's own `Description`, and many run past two sentences.
- `scheduleContentItem` is registered by two features (Publish Later and Archive Later). That is intentional.

## 5. Documentation

All 554 resolved tool names appear on the docs site (`ai/tools.md`, `ai/agent.md`, module pages) and the docs validation passes. Required updates:

- The docs describe the in-body permission model; change them to the declared-permission model and add a Permission column to the tool tables.
- Add the release notes above.
- Document that a profile's tools are offered to the model only if the caller may use them, and what "delegated" and "anonymous-safe" mean, with the warning about delegating.

## 6. Tests

- Many new tools have only a registration test or none: most Payroll tools, `saveQuery`, the data pipeline save, publish and run tools, the layer tools, the Tickets portal tools.
- Existing tests assert the in-tool refusals. They must be rewritten to test the declarations and the wrapper.
- Add the guard test described in section 1, kind assertions, and a test per tool that it behaves correctly with no user present.
- For each confirmed bug in section 3, add a test that fails on the old code first.

## 7. Open items I could not verify

- The classification of tools by permission shape is a regex heuristic (about plus or minus 10%).
- Whether phone and SMS turns run in the webhook request (anonymous principal) or a separate shell scope (no principal). The pipeline must set the caller type explicitly either way.
- Whether the profiles API and recipe import enforce tool access (the API does not, per a review pass; the recipe step is unverified).
- How soon a role change reaches a signed-in user's claims.
- The design follows OWASP LLM06 (Excessive Agency), the MCP security guidance and the way Copilot Studio, Microsoft Entra Agent ID and Salesforce Agentforce separate user credentials from agent identities. I have not re-checked the Agentforce material against Salesforce's own documentation.
