Reviewed at commit 60a44eb303. That commit is a merge of main (a soft-phone label change) on top of 045eb790e0, so it does not touch the tools.

## Verdict: request changes (three small fixes), then this is ready to merge

I compared every rule against the in-body check that #1590 removed (the code at the parent of that merge), read the 42 policy classes, and checked the registrations, kinds, docs and tests. I did not build or run anything. CI on the new commit (build, unit, feature activation, integration) had not finished when I looked.

## What is correct

- **Every tool declares who may call it.** The 215 registrations in the AI Agent module all carry a rule: 153 permission, 57 policy, 4 anonymous-safe and 1 signed-in user. `scheduleContentItem` is registered twice (Publish Later and Archive Later), which is why the count is 215 for 214 tools. `ToolsWithoutARule` goes from 697 to 483, which is exactly 214.
- **Rules match what the tools checked before.** 111 of the 153 permission rules are exactly the permission the old in-body check asked for. 36 more are tools that checked nothing before (for example `listFeatures`, `getTenant`, `listTenant`, `getUserInfo`, `searchForUsers`, `getRole`, the content type and workflow readers). They are now gated by the permission of the matching admin page, which is the right direction.
- **Policies are sound.** The user policies (`SetUserRolesPolicy`, `EditUserPolicy`, `DeleteUserPolicy`, `EditUserAccountsPolicy`, `ResetUserSignInFactorsPolicy`) check the user as a record, the "edit your own account" and role-assignment rules, and refuse a missing and a forbidden user the same way. `RunQueryPolicy`, `ManageSiteSettingsGroupPolicy`, the record-kind policies and `SaveContentItemPolicy` also behave like the admin pages. The content policy parses `contentItem` the same way the tool does (string or object, first JSON value only, case-insensitive property names), so the policy and the tool see the same item.
- **Kinds.** All 215 have a kind. The dangerous ones are classified well: `saveRole`, `deleteRole`, `setUserRoles`, `saveUser`, `setUserAccountState`, `resetUserSignInFactors`, `updateSiteSettings`, `importOrchard`, `applySystemSettings` and the recipe, feature and tenant setup tools are Security, and the deletes are Destructive.
- **Docs.** `agent.md`, `tools.md`, the changelog and the generated `tool-access-rules.md` are updated and consistent with the code. The "checks no permission" sentences are replaced with the real permission.
- **The branch merges cleanly with current main.**

## Changes requested

### 1. Three tools lose a permission the old code required (must fix)

The old tools asked for two permissions, and the comment in each said so. The new registration asks for one, so these tools became easier to call than on main:

| Tool | Old check | New rule |
|---|---|---|
| `listDeploymentPlans` | Manage deployment plans **and** Export | Manage deployment plans only |
| `createOrUpdateContentTypeDefinitions` | Import **and** Edit content types | Import only |
| `createOrUpdateWorkflow` | Import **and** Manage workflows | Import only |

`RequirePermission` takes a single permission, so these three need a small policy class that requires both (an `AIToolPermissionPolicy` like `ResetUserSignInFactorsPolicy`), plus a test for each that a user with only one of the two is refused. The last two are Security tools; holding Import is already very powerful, but the point of the rule is to match the admin page, and the old code deliberately did.

### 2. `deleteAIConversation` dropped Query any AI profile (decide and document)

The old tool needed Delete chat session and Query any AI profile. The new rule asks only for Delete chat session. The body still limits the call to the caller's own conversations, so the impact is small, but it is a difference from the old check. Either add the second permission through a policy, or say in the changelog that the tool follows the History page's delete permission only.

### 3. Say clearly that `sendEmail`, `sendSmsMessage` and `sendNotification` are open to everyone

They are registered as anonymous-safe and External, so a visitor on a public chat or a text conversation can reach them, and the approval prompt is asked of that same visitor. Keeping them callable matches how they worked on main, and I understand public chats use them, so I'm not asking to remove it here. But:

- `sendEmail` and `sendSmsMessage` take any recipient, so an anonymous caller can make the site send a message to any address or number.
- `sendNotification` takes any `userId`, so an anonymous caller can notify any user.
- These tools are not in the visitor-safe list, because they ask for approval, so the profile guard that keeps sensitive tools off public profiles will not stop an editor from attaching them.

Please (a) add a sentence on this to `tools.md`, naming the three tools and what a visitor can do with them, and (b) open a follow-up issue to limit the recipient (for example to the conversation's own contact, or to addresses the profile allows) and to link it from #1596 and #1600.

## Smaller notes (not blocking)

- **The policies do not hand the loaded record to the tool.** No tool calls `GetAuthorizedRecord`, so the policy loads the user or content item once and the tool loads it again. I compared the argument parsing for the content and user tools and it matches, but this is how a policy and a tool drift apart later. A parity test per policy that feeds odd argument shapes (different casing, extra spaces, a JSON string instead of an object) would protect it. Passing the authorized record to the tool is the better long-term fix.
- **Hard-coded counts.** `ToolsWithoutARule` (483) and the policy count in `AIToolAccessRuleActivationTests` are constants that every stacked PR must change. #1602 and #1487 will conflict on them. Rebase and fix them in merge order.
- **`getLinkForContentItem` is now in the "open to visitors by permission" list** because Anonymous holds View content by default. That is correct by Orchard's rules, but the picker should say it.
- **Behavior change to call out in the release notes.** About 36 read tools that anyone could call now need an admin permission. Name them or point to the generated list, because roles that used them through a profile will see them disappear.

## Release gate

This is step 2 of 3, stacked on #1588 (still open when I reviewed, so this PR still shows its commits). Do not release between the steps: with #1602's `RequireAccessRules`, MCP clients that authenticate with an API key or with no authentication cannot call any of the 153 permission-gated tools until the service-identity follow-up (#1595) lands. The docs already say so for #1588; please keep that wording here.

## What I did not verify

- I did not build, run the 143 rule tests or the real-tenant policy test, or try any tool in the UI or through chat.
- CI on the final commit was still running.
- I read the user, content, query, settings and record-kind policies in full. I read the remaining policies and their tests only as far as the registrations and names, not line by line.
