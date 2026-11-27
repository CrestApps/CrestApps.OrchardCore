# AI tool security plan: one gate for offering and calling tools

Reviewed 2026-12-18 against `CrestApps.Core` main (`81e2131d`) and `CrestApps.OrchardCore` main (`68374e1dbb`, after #1588, #1591, #1602). Paths starting with `Core:` are in CrestApps.Core, the rest in this repository. Findings marked **(verified)** were re-read in the code after the review; the others come from the review and are checked again when each slice is built.

## 1. Goal

A caller never learns about, and never runs, a tool they may not call. "Caller" is whoever the request runs for: a signed-in user, a visitor, a phone or SMS customer, an MCP or A2A client, an API key. The rule is the same on every path: AI profile chats, chat interactions, agents, A2A, MCP server, WebMCP, AG-UI, realtime voice, SMS and messaging, post-session analysis, the Claude and Copilot orchestrators, and any future one.

Principles the design follows:

1. **One gate.** The check that decides what the model or client is offered is the same check that decides whether a call runs. What is offered equals what may be called (minus record-level checks, which can only run on a call).
2. **Filter before anything sees the list.** The gate runs on the registry result, before planning, scoping, tool search, the system prompt, `tools/list` and the approval prompt.
3. **Every tool has a rule.** Code tools, tool instances, remote MCP tools, A2A agents and agent profiles all declare who may call them. A tool without a rule is neither offered nor run.
4. **No implicit trust.** A missing user means a visitor, not a trusted server. Background work that really runs without a caller says so explicitly.
5. **Approval is not authorization.** Approval protects a user against the model (prompt injection); it never lets someone run what they may not call. Paths where nobody can approve never run approval tools.
6. **Denied looks like absent.** A tool the caller may not call is "not found", not "not allowed".
7. **Everything sensitive is audited and rate-limited.**

## 2. What happens today

Every call to a code-registered tool is checked when it runs (`Core: AccessCheckedAIFunction`). Nearly nothing else is.

| Path | Offered list filtered per caller | Call checked |
| --- | --- | --- |
| AI profile chat (admin chat, widgets, chat API, AG-UI) | No | Code tools yes; instances, MCP, A2A, agents no |
| Chat interaction | Code tools only, and the default evaluator allows all | Same |
| Realtime voice, SMS, voice agent | No | Same (caller is a visitor) |
| Claude orchestrator | Same as profile / interaction | Same |
| Copilot orchestrator | No (skips the materializer) | Code tools yes; Copilot built-ins auto-approved |
| Agents (agent-as-tool, always-available) | No | The agent proxy itself no; its code tools yes |
| Post-session analysis, "Analyze again" | No | Code tools as the staff member who clicked |
| MCP server `tools/list` | No (allow-list only) | Code tools yes; instances and agents no; approval skipped |
| MCP prompts and resources | No | No |
| WebMCP | Evaluator only | Code tools yes; instances no; named tools skip approval |
| A2A host | Lists every agent profile | Tools disabled, RAG still answers |
| Discovery tools (`findToolsForTask`, `findAgentForTask`, `listAvailableAgents`) | List the whole tenant | n/a |
| `mcp_invoke` | Offered in every chat | Anyone, any connection |
| Planner prompt | Gets every tool name and description | n/a |

## 3. Findings

### Critical and high

| Id | Finding | Owner | Where |
| --- | --- | --- | --- |
| F1 | **`mcp_invoke` reaches every MCP connection (verified).** Registered as a system tool with no purpose and `AnonymousSafe`, so it is offered in every chat on a site with the MCP client on. It accepts any `clientId` and any tool, prompt or resource, ignoring the profile's `McpConnectionIds` and `McpToolNames`, and runs with the connection's stored credentials. | Core | `Core: src/Primitives/CrestApps.Core.AI.Mcp/ServiceCollectionExtensions.cs:123`, `Functions/McpInvokeFunction.cs:75` |
| F2 | **`sendEmail`, `sendSmsMessage`, `sendNotification` are Anyone (verified)** and take any recipient. On a profile visitors can reach, the site is an open e-mail and SMS relay, a phishing channel into user notifications and a user-existence oracle. Approval does not help: the visitor approves their own call. | OC | `src/Modules/CrestApps.OrchardCore.AI.Agent/Startup.cs:584-650` |
| F3 | **AI profile chats offer every configured tool to every caller (verified).** `EnforceListableAccess` is set only for chat interactions; the "null user means trusted" shortcut is reached by every anonymous HTTP, SignalR and AG-UI request. Realtime always uses `ToolMaterializationOptions.Default`, even for an interaction. | Core | `Core: Handlers/FunctionInvocationAICompletionServiceHandler.cs:81-88`, `AI.Claude/Services/ClaudeOrchestrator.cs:231`, `Tooling/DefaultToolMaterializer.cs:56`, `DefaultRealtimeOrchestrator.cs:532` |
| F4 | **The default evaluator allows every tool (verified),** and no evaluator reads the tool's `AccessRule`. Hosts without an override filter nothing even for interactions and WebMCP. | Core | `Core: Services/DefaultAIToolAccessEvaluator.cs:20` |
| F5 | **Tool instances have no rule, kind or approval anywhere.** Not wrapped in `AccessCheckedAIFunction`, skipped by the materializer filter, listed and run by the MCP server for every caller under `ExposeAllTools` (no kind gate), run by WebMCP. An HTTP instance can DELETE with stored credentials; a workflow instance starts a workflow. | Core + OC | `Core: Orchestration/ToolInstanceRegistryProvider.cs:112`, `AI.Mcp/McpServerBuilderExtensions.cs:120,206-219`, `AI.WebMcp/Services/DefaultWebMcpToolService.cs:168` |
| F6 | **Chat interactions store any MCP and A2A connection id the browser sends (verified)** with no check. Their tools then run with stored credentials (or start a StdIO process) for that user. | Core (+ OC if it overrides the hub) | `Core: AI.Chat/Hubs/ChatInteractionHubBase.cs:580-581` |
| F7 | **Copilot auto-approves its built-in tools (verified).** `CopilotSessionMetadata.IsAllowAll` defaults to `true`; the orchestrator then uses `PermissionHandler.ApproveAll` and `PermissionMode.AllowAll`, with no `AvailableTools`. Any interaction user can set it. If the Copilot CLI's shell, file and fetch tools are active in the hosted process, that is remote code execution. Also skips the materializer, and writes MCP endpoints and StdIO command lines into the system prompt. | Core | `Core: AI.Copilot/Models/CopilotSessionMetadata.cs:19`, `Services/CopilotOrchestrator.cs:91-160,327,464,589` |
| F8 | **Agents run with no caller check.** `AgentProxyTool` is not access-checked; always-available agents are offered to every caller, anonymous included. The agent's code tools run as the caller, but its instances, MCP and A2A connections run unchecked, and its tool list is never filtered. | Core + OC | `Core: Orchestration/AgentToolRegistryProvider.cs:71-94`, `McpServerBuilderExtensions.cs:223-235` |
| F9 | **The admin tool pickers trust the posted form (verified).** The profile, template and chat interaction tool drivers intersect the post with all selectable tools, not with the tools the editor may pick: a tampered post adds `sendEmail` to a public profile. They also drop saved tools the editor cannot see, and an editor who sees none wipes them all. The Profiles API merges any names with no check. | OC | `src/Modules/CrestApps.OrchardCore.AI/Tools/Drivers/AIProfileToolsDisplayDriver.cs:91-121`, `AIProfileTemplateToolsDisplayDriver.cs:105`, `ChatInteractionToolsDisplayDriver.cs:97`, `AIProfilesApiEndpoints.cs:150-190` |
| F10 | **The "profile reachable by visitors" guard only runs in three AI Agent tools.** Not in the admin editor, Profile Builder, Profiles API, recipes, deployments or templates; it misses the Authenticated role, server API keys, MCP-exposed agents, phone, SMS and messaging bindings and the A2A host, and it never runs when a profile becomes public later. | OC | `AIConfigurationGuard` callers: `SaveAIProfileTool`, `SetAIProfileCapabilitiesTool`, `RestoreAIProfileVersionTool` |
| F11 | **The MCP server lists the same tools to every caller,** and runs allow-listed approval tools without approval (verified: `AIToolInvocation` never looks at `RequiresApproval`), contradicting the docs. The settings API key gives an authenticated principal with no roles, which passes the "signed in" policy gate. | Core + OC | `Core: McpServerBuilderExtensions.cs:68-237,375-385`, `Tooling/AIToolInvocation.cs`; `src/Modules/CrestApps.OrchardCore.AI.Mcp/Handlers/McpServerAuthorizationHandler.cs` |
| F12 | **Scheduling tools skip the self-service rules.** `bookAppointment` uses `SelfService=false`; `changeAppointment` cancels or moves anyone's appointment from its id plus an e-mail or phone, ignoring the cancel and reschedule windows; `listAppointmentTypes` lists internal types. All Anyone. | OC | `Scheduling: BookAppointmentTool.cs:70`, `ChangeAppointmentTool.cs:62` |

### Medium

| Id | Finding | Owner |
| --- | --- | --- |
| F13 | Discovery tools (`findToolsForTask`, `findAgentForTask`, `listAvailableAgents`) are Anyone system tools that list every agent and every A2A connection's skills, whatever the profile and caller. | Core |
| F14 | The planner gets every registry entry's name and description before any filter, and its plan is prepended to the main system message, so denied tool names reach the main model even for interactions. Scoping ranks entries that are later dropped. | Core (`DefaultOrchestrator.cs:135-144`) |
| F15 | The approval card is shown before the access check: a tool the caller cannot run still shows its name and arguments and is refused only after Allow. | Core (`DefaultToolMaterializer.cs:226`) |
| F16 | MCP prompts and resources have no allow-list and no caller check; FTP/SFTP resource templates expose the whole remote server; data source figures are served to anyone who knows the ids. | Core |
| F17 | Remote MCP tools and A2A agents have no kind, approval or rule; remote descriptions reach the model verbatim (tool poisoning) and are not pinned (rug pull). | Core + OC |
| F18 | `dispatchWhereIsMyTechnician` (Anyone) trusts a phone number from the arguments, matched by suffix, and returns jobs and technician names. | OC |
| F19 | MCP server settings: `ExposeAllTools` can be ticked by anyone with `ManageMcpServerSettings`, exposing tools they cannot pick; saving drops tools picked by others; the API key is stored in plain text. | OC |
| F20 | Staff "Analyze again" and the conversation simulator run tools as the staff member over text a customer wrote (prompt injection with admin rights). | OC |
| F21 | SMS offers every profile tool to an anonymous texter; messaging offers only `transferToLiveAgent`. Two policies for the same kind of caller. | OC |
| F22 | Template-prompt chats authorize the template profile but not the session profile on the API, and the reverse on the hub. | OC |
| F23 | The A2A host exposes every agent profile (card and runs) to any accepted caller, with no allow-list and no per-agent permission. | OC |
| F24 | "May pick" is not "may call": `AccessAnyAITool` passes every tool, and instances are checked against `AccessAITool_{name}`, which nothing checks at call time. | OC |
| F25 | `ExposeAllTools` treats a tool with no kind as safe, and `AIToolDefinitionOptions.RequireAccessRules` defaults to false in Core. | Core |

### Low

- F26: An unexposed MCP tool is "not found", a denied one is a successful result with a refusal text (`IsError` never set): existence leaks. Instances resolve by `Name` case-insensitively and can collide with another instance's function name. (Core)
- F27: Tool calls are only OTel spans; denials log at Debug; no audit trail for MCP, A2A, UCP/ACP calls; no rate limits on `/mcp`, `/a2a`, `api/ai/completion/chat`, `api/ai/v1/agui`, `ucp/mcp`, `acp/mcp`. (Core + OC)
- F28: AG-UI accepts any number of client tool declarations with no profile opt-in, and they can shadow server tool names. (Core)
- F29: `generate_image` and other content-generation system tools are offered to every caller with no opt-in (cost). (Core)
- F30: SignalR keeps the principal of the connection, so a revoked role applies until reconnect. (Core, document or re-validate)
- F31: AgenticCommerce: UCP fetches the agent profile URL before authenticating; the ACP signature does not cover the tool name or checkout id; ACP links a buyer without UCP's scope check. (OC, separate slice)

## 4. Design

### 4.1 One gate in Core: `IAIToolAccessGate`

A single service answers "may this caller call this tool", in two modes:

- **Offer** (no arguments): used for every list.
- **Call** (with arguments): used right before every run. Today's `IAIToolCallAuthorizer` becomes the call mode.

```csharp
public interface IAIToolAccessGate
{
    ValueTask<bool> CanOfferAsync(AIToolAccessSubject tool, AIToolCaller caller, CancellationToken ct);
    ValueTask<AIToolAccessDecision> CanCallAsync(AIToolAccessSubject tool, AIToolCaller caller, AIFunctionArguments arguments, CancellationToken ct);
}
```

- `AIToolAccessSubject` covers every kind of tool: code tool (`AIToolDefinitionEntry`), tool instance, remote MCP tool (connection + tool name), A2A agent, agent profile, client tool. Each carries an `AIToolAccessRule`, a `Kind` and `RequiresApproval`.
- `AIToolCaller` is the principal plus a `Trust` value: `User`, `Visitor`, `Service` (an API key or app), `TrustedBackground`. A null principal is a `Visitor`. Only code that sets `TrustedBackground` explicitly (on the options, not by passing null) skips the check, and the gate logs it.
- Offer rules:
  - `AnonymousSafe`: offer.
  - `RequireSignedInUser`: offer when `Trust == User`.
  - `RequirePermission`: `AuthorizeAsync(user, requirement)`. No `AccessAnyAITool` shortcut: that permission is for picking in editors only.
  - `RequirePolicy<T>`: a new `IAIToolAccessPolicy.CanOfferAsync(context)` meaning "could call it for some record". Default: the policy's permission without a record when it is an `AIToolPermissionPolicy`, otherwise signed in. Record checks stay at call time.
  - No rule: never offered, never called. `RequireAccessRules` becomes always on.
- Results are cached per request (caller + tool).
- `AIToolAccessContext.Arguments` stays required for call mode; offer mode gets its own context type.

Hosts plug in: Orchard implements the permission and policy parts with `IAuthorizationService` (it already does for calls), and the "may pick" evaluator becomes `CanOffer && (AccessAnyAITool || AccessAITool_{name} || rule permission)` for editors only.

### 4.2 Filter in the registry, not in the materializer

- `IToolRegistry.GetAllAsync(context)` runs every provider, then the gate's offer mode, before returning. Planning, scoping, `findToolsForTask`, the system prompt builders, the materializer and MCP all see only offered tools.
- Every `IToolRegistryProvider` fills `ToolRegistryEntry.AccessSubject` (rule, kind, approval). An entry without one is dropped and logged at Warning. Providers: system, profile, dependency, tool instance, MCP connection, A2A connection, agent, client (AG-UI, WebMCP page tools).
- `ToolMaterializationOptions.EnforceListableAccess` and the null-user shortcut go away; the caller comes from `IUserAccessor` and the context.
- Every created tool is wrapped in one `AccessCheckedAIFunction` that calls the gate's call mode, whatever its source. The wrapper re-reads the rule at call time, so a change between offer and call is caught.
- Order of wrappers: access check outside, approval inside. The approval card is only created for a call the caller may make (F15).
- Paths that must use the registry: default orchestrator, Claude, Copilot (stop calling `entry.CreateAsync` directly), realtime (profile and interaction), post-session processing, agent sub-orchestration.

### 4.3 Rules for every non-code tool

**Tool instances** (Core model, OC editor):

| Field | Values | Default for new | Migration default |
| --- | --- | --- | --- |
| Who may call | Anyone, Signed-in users, Holders of a permission (picker over the site's permissions, any-of) | Permission `AccessAITool_{name}` | Permission `AccessAITool_{name}` |
| Kind | Read, Write, Destructive, External, Security | The source's floor | The source's floor |
| Requires approval | From the kind; can be raised, never lowered below the kind | From kind | From kind |
| Expose to MCP / WebMCP | Bool | false | false |

- Each `IAIToolInstanceSource` declares a floor and whether Anyone is allowed: HTTP API request at least External (Destructive for DELETE, Write for POST/PUT/PATCH), no Anyone without an explicit confirmation; workflow at least Write, no Anyone; documentation and web search Read, Anyone allowed; data source and knowledge Read.
- Effective kind = max(source floor, chosen kind). Anyone is refused for Destructive, Security and, unless the source allows it, External. Validated in a catalog handler, so the editor, recipes, deployments and AI tools all go through it.
- The dynamic permission is keyed on the instance id, or grants are migrated on rename, so renaming does not orphan role grants.
- Saving a rule requires `ManageAIToolInstances` and holding the chosen permission.
- Migration consequence: visitors lose instances until an admin sets "Anyone". The release notes say so.

**Remote MCP connections and A2A connections:** a connection-level rule (same three choices), kind (default External), approval, plus per-tool overrides for MCP keyed by the tool names in `McpToolNames`. Pin the remote tool list: store a hash of each tool's name, description and schema when the admin saves the connection; a changed tool is not offered until an admin accepts the change (rug pull). Remote descriptions are length-limited and marked as untrusted in the prompt.

**Agent profiles:** an access rule on the agent (default: permission `AccessAIAgent_{name}`, which exists in OC as `AccessAIAgent`), checked at offer for ticked and always-available agents and at call in `AgentProxyTool`. When an agent is offered, its own tool list is filtered for the same caller; an agent left with no tools and no knowledge is not offered.

**Client tools (AG-UI, WebMCP page tools):** a profile opt-in, count and size limits (reuse the page-tool limits), and names that collide with server tools are refused.

### 4.4 MCP server

- One `McpExposedToolTable.BuildAsync(request)` per request: settings allow-list, then kind rules, then the gate's offer mode for the request's caller. `tools/list` returns the table; `tools/call` resolves only exact names from it. Anything else is "not found" (F26).
- Tool instances and agents go through the same table, with annotations from their effective kind (agents: External, open world).
- Approval tools: never run over MCP unless the approval policy lets that kind run without asking; the settings picker shows them disabled with the reason. Later, MCP elicitation can ask the client's user (spec 2025-06-18).
- `ExposeAllTools` excludes Unspecified kinds and needs `AccessAnyAITool` to tick (F19, F25).
- Prompts and resources: `ExposeAllPrompts` / `ExposeAllResources` plus allow-lists, and the same access rule fields on `McpPrompt` and `McpResource`, checked on list and on get/read. Remote file resources get a root path.
- Refusals that still happen set `IsError = true`.
- Identity of an API key: the settings choose what the key acts as, a visitor (default, as today) or a named role. The key is stored as a hash (or through the Secrets module) and compared in constant time. The same for the A2A host key.
- OpenID mode, following the MCP authorization spec: protected resource metadata (RFC 9728) and a 401 with `WWW-Authenticate: Bearer resource_metadata=...`; audience (resource indicator, RFC 8707) validated so a token issued for another API is refused; no token passthrough to downstream services; optional scopes per tool kind (`mcp:read`, `mcp:write`, ...), intersected with the user's permissions.
- Session binding: confirm the SDK binds a stateful session to the user (it does for `sub`/`NameIdentifier` per the review); refuse at startup when `PerSessionExecutionContext` is on, since every call would then run as the first request's user. Validate `Origin` against DNS rebinding.
- Rate limits per key and per IP through Orchard's rate limit groups.

### 4.5 A2A host and agents over MCP

- A2A host: an allow-list of agents like MCP, `AccessAIAgent` per caller on the card and on each run, the same key identity and hashing as MCP.
- Discovery tools (F13): given a purpose so they are offered only when the context has agents or A2A connections, and they search only the current request's offered set.

### 4.6 Orchestrators and identity

- Copilot (F7): default `IsAllowAll = false`; pass an explicit available-tools list of CrestApps tools only; AllowAll becomes a profile setting gated by a security-critical permission and never settable from a chat interaction; stop writing endpoints and command lines into the system prompt. First verify which Copilot CLI built-ins are active in the hosted process.
- Post-session analysis and "Analyze again" (F20): run as the conversation's original caller (usually a visitor), never as the staff member who clicked. Background runs use `TrustedBackground` only for tools that are marked safe for it.
- SMS and messaging (F21): one policy for automated customer channels, configured on the channel binding; the caller is a visitor.
- Template-prompt chats (F22): authorize both the template and the session profile on the hub and the API.

### 4.7 Orchard editors and guards

- Pickers (F9): saved = (posted ∩ pickable) ∪ (previously saved ∖ pickable). Kept items show read-only with "set by someone with more access". The Profiles API and recipes apply the same "may pick" check for the importing user (recipes run as the importer or are trusted by the setup).
- Reach guard (F10): an `IAIProfileReachProvider` per module (Anonymous and Authenticated roles, widgets, browser and server API keys, MCP and A2A exposure, phone, SMS and messaging bindings), enforced by a profile validation handler so every save path runs it, and checked again when something opens a profile up (granting a role, publishing a widget, creating a key, binding a channel). With the gate in place it is defense in depth: it stops an admin from configuring a profile whose visitors would get nothing useful, and warns instead of failing for tools the gate already hides.

### 4.8 Rule corrections

| Tool | Now | Proposed |
| --- | --- | --- |
| `sendEmail`, `sendSmsMessage` | Anyone, External | Permission (new `SendEmailWithAI` / `SendSmsWithAI`), or Anyone only when the recipient is the conversation's own customer address, read from the channel |
| `sendNotification` | Anyone, External | Permission |
| `mcp_invoke` | Anyone, system, any connection | Purpose `McpInvoke`, offered only with connections, `clientId` and tool limited to the context's selection; or removed in favour of the per-tool proxies |
| `bookAppointment`, `changeAppointment` | Anyone | Anyone with self-service rules; changes need the manage token |
| `listAppointmentTypes`, `findAppointmentSlots` | Anyone | Self-service types only for visitors |
| `dispatchWhereIsMyTechnician` | Anyone | Phone from the channel only; web chat needs the tracking token |
| `findToolsForTask`, `findAgentForTask`, `listAvailableAgents` | Anyone, always offered | Purpose-gated, scoped to the offered set |
| Memory and past-conversation tools | Anyone | Signed-in user |
| `generate_image` and other content generation | Anyone, always offered | Profile opt-in |
| Calendar create, update, move, cancel | Write | External (invitations e-mail attendees) |
| `createTenant`, `enableSiteFeature`, `enableTenant` | Write | Security, like their disable counterparts |
| `testDataConnection`, `refreshConnectedDataSet` | Read, Write | External |

Policy for the future: Anyone + External needs an explicit, justified allow-list entry; no Anyone tool takes a caller identity (user id, e-mail, phone) from its arguments.

### 4.9 Audit and limits

- An audit event (Orchard audit trail, plus a Core `IAIToolAuditSink`) for every Write, Destructive, External and Security call and every denial: tool, kind, caller, trust, profile, path (chat, MCP, A2A, voice...), outcome. Arguments stored redacted.
- Denials log at Information.
- Rate limit groups for `/mcp`, `/a2a`, `api/ai/completion/chat`, `api/ai/v1/agui`, `ucp/mcp`, `acp/mcp`, per key and per IP.

### 4.10 Service identity for post-session tasks and workflows

Post-session tasks, workflow AI tasks and MCP or A2A clients that sign in with the settings key run without a person. Today they are visitors, so tools that need a permission refuse them. They get a service identity instead:

- **Core:** `IAIServiceIdentityProvider.GetPrincipalAsync(AIServiceIdentityContext)` returns the principal a background run acts as (`Kind`: post-session, workflow, MCP key, A2A key; plus the profile or workflow). Null means a visitor. The caller's trust is `Service`. A service principal is not a user: `RequireSignedInUser` refuses it; permissions and policies decide on its own grants. The "null user means trusted" shortcut is removed; nothing is trusted implicitly.
- **Orchard:** the identity is a role. The principal carries a role claim and a claim marking it as an AI service identity (authentication type `AIService`), so Orchard's role permissions apply and nothing else.
  - Per AI profile and template: **Run post-session tasks as** (Visitor, default; or a role).
  - Per workflow AI task: **Run AI tools as** (Visitor, default; or a role).
  - MCP server and A2A host settings: **The settings key acts as** (Visitor, default; or a role).
  - Only a person who holds every permission of a role may choose it (or is in the administrator role), so the setting cannot hand out more than the editor has. The Administrator role is never offered.
- **Prompt injection:** a post-session task reads what the customer wrote, so the docs say to give the role only what the tasks need (for example, **Send notifications with AI tools**). Each run is audited with the identity's role.
- "Analyze again" and the conversation simulator run as the profile's post-session identity, never as the staff member who clicked (F20).

### 4.11 Decisions (2026-12-18)

1. Existing tool instances default to the permission `AccessAITool_{name}` and their source's minimum kind; visitors lose them until an admin opens them up. Release notes say so.
2. `mcp_invoke` stays, limited to the request's MCP selection (done in phase 0).
3. The MCP and A2A settings keys act as a visitor by default, or as a role an admin chooses (4.10).
4. Tools that need approval are refused over MCP. MCP elicitation is not in scope.
5. Send tools: the new permission, or only the conversation's own customer address on phone and SMS (done in phase 0).
6. Post-session tasks and workflows get the role-based service identity (4.10).

## 5. How it maps to industry guidance

| Guidance | Covered by |
| --- | --- |
| OWASP Top 10 for LLM Applications 2025: Excessive Agency | One gate, least-privilege rules, instance and connection rules, rule corrections (4.1-4.3, 4.8) |
| OWASP LLM: Prompt Injection | Filter before the model sees tools, analysis runs as the customer, approval inside access, pinned remote tools (4.2, 4.3, 4.6) |
| OWASP LLM: Sensitive Information Disclosure and System Prompt Leakage | No denied names in planner, prompts or discovery, not-found for denied, no endpoints or commands in prompts (4.2, 4.4, 4.6) |
| OWASP LLM: Unbounded Consumption | Rate limits, opt-in for paid generation tools, no open relays (4.8, 4.9) |
| OWASP Top 10 for Agentic Applications: tool misuse, identity and privilege abuse, insecure inter-agent communication | Agents checked per caller, A2A allow-list and keys, explicit caller trust, no confused deputy through stored credentials (4.3, 4.5) |
| MCP security best practices: confused deputy, token passthrough, session hijacking, scope minimization | Per-caller `tools/list`, audience validation, no passthrough, session binding, scopes per kind (4.4) |
| MCP authorization spec (2025-06-18): protected resource metadata, resource indicators | 4.4 |
| MCP tool poisoning and rug pull | Pinned tool hashes, untrusted descriptions (4.3) |
| Deny by default, complete mediation (OWASP ASVS V8, NIST SP 800-53 AC-3, AC-6) | No rule means no tool; every path goes through the registry gate (4.1, 4.2) |
| Audit (ASVS V7, NIST AU-2) | 4.9 |

## 6. Delivery

Core changes ship first in a Core preview; Orchard bumps to it. One branch and PR per repository per phase, a commit per slice.

### Phase 0: urgent fixes (small, no new design)

Core PR:
1. `mcp_invoke`: purpose-gated, connection and tool limited to the context (F1).
2. Copilot: `IsAllowAll` default false, explicit available tools, nothing in the prompt (F7), after confirming the built-ins.
3. Chat interaction hub: validate MCP and A2A connection ids, ignore unknown ones (F6). Orchard checks the user may pick them.
4. MCP server: never run approval tools; `IsError` on refusals; Unspecified kind not exposed with all tools (F11, F25, F26).
5. `RequireAccessRules` on by default; a tool without a rule is not offered (F25).

Orchard PR (can ship before the Core preview):
1. Send tools need a permission or a channel-bound recipient (F2).
2. Scheduling self-service rules and manage token (F12); dispatch phone from the channel (F18).
3. Pickers: check posted names against "may pick", keep what the editor cannot see; Profiles API the same (F9).
4. `ExposeAllTools` needs `AccessAnyAITool`; MCP and A2A keys hashed (F19).

### Phase 1: the gate (Core)

1. `IAIToolAccessGate`, `AIToolAccessSubject`, `AIToolCaller` with trust, offer contexts, `IAIToolAccessPolicy.CanOfferAsync`.
2. Registry-level filtering; every provider fills the subject; planner, scoping and discovery on the filtered set (F3, F13, F14).
3. One access wrapper for every tool source; approval inside it (F15).
4. Default, Claude, Copilot, realtime, post-session and agent paths through the registry (F3, F8).
5. Agent rule and filtered agent tools (F8).
6. Tool instance, MCP connection and A2A connection rule models with source floors (F5, F17).
7. MCP exposed-tool table, prompts and resources, annotations, key identity option, session guard (F11, F16).
8. WebMCP on the same table; AG-UI client-tool limits (F28).
9. Audit sink and denial logging (F27).

### Phase 2: Orchard on the gate

1. Implement the gate's offer and call modes with `IAuthorizationService`; split "may pick" (editors) from "may offer" (runtime) (F24).
2. Tool instance editor card, migration, recipe and deployment fields; MCP and A2A connection rule cards; agent rule (F5, F8, F17).
3. MCP server: API key identity setting, OpenID resource metadata and audience, scopes; A2A host allow-list and per-agent permission (F11, F23).
4. Reach providers and the profile validation handler (F10).
5. Analysis runs as the customer; SMS and messaging policy; template profile authorization (F20, F21, F22).
6. Audit trail events and rate limit groups (F27).
7. Rule corrections from 4.8 not done in phase 0; regenerate `docs/engineering/ai/tool-access-rules.md`.
8. Docs: rewrite "Who can run a tool" and "Tool permissions" in `src/CrestApps.Docs/docs/ai/tools.md` and the MCP server page for the new behavior.

### Phase 3: AgenticCommerce protocol hardening (separate PR)

UCP authentication before the profile fetch, ACP signature over the tool name and checkout id, ACP scope check (F31).

## 7. Tests and guards

Core:
- For each path (profile chat, interaction, realtime, Claude, Copilot, post-session, agent, MCP list and call, WebMCP, discovery tools): a caller without a tool's permission gets a request with no trace of it (tool list, system prompt, plan) and a call by name is "not found".
- Reflection guard: every `IToolRegistryProvider` entry carries an access subject; every tool reaches the model only through the registry.
- A null principal is a visitor; only `TrustedBackground` skips the gate.
- Approval is never created for a call the caller cannot make.
- `mcp_invoke` refuses a connection or tool outside the context.
- MCP: the same table for list and call; approval tools never run; unknown names, case variants and instance `Name` aliases do not resolve.

Orchard:
- `AIToolAccessRuleListTests` extended: every Anyone tool, External ones included, needs a justified allow-list entry; no Anyone tool takes a user id, e-mail or phone argument.
- Each picker driver rejects tampered names and keeps saved items the editor cannot pick.
- Instance, connection and agent rules survive recipes and deployments; the migration sets the defaults.
- Reach: a profile becomes visitor-reachable through each provider and the validation handler blocks or warns.
- MCP and A2A listings differ per principal (visitor, API key, OpenID user with and without a permission).
- Live UI pass: an anonymous widget, a signed-in non-admin, an admin and an MCP client each see only their tools.

## 8. Decisions needed

1. **Existing tool instances:** default to a permission (secure, visitors lose them until an admin opens them up) or keep them open to whoever reaches the profile for one release with a warning?
2. **`mcp_invoke`:** limit it to the context (keeps prompts and resources reachable) or remove it (the per-tool proxies cover tools)?
3. **MCP settings API key:** keep it as a visitor, or let the admin choose a role it acts as?
4. **Approval tools over MCP:** refuse (simple) or add MCP elicitation so the client's user approves?
5. **Send tools:** new permissions, or Anyone limited to the conversation's own customer address?

## 9. Not verified yet

- Which Copilot CLI built-ins are active in the hosted process (decides F7's severity).
- Whether Orchard's role handler gives API-key principals the Authenticated role's permissions.
- Audience and scope validation of the OpenID "Api" scheme used by MCP.
- Which service scope `request.Services` is in stateful MCP sessions, and whether the SDK validates `Origin`.
- Whether `AIFunctionArguments.Services` is set on realtime tool calls (if not, non-Anyone tools fail closed there).
- Whether the Word document tools limit reads like the PDF tools do.
- Whether an AG-UI resume can answer another session's pending client-tool calls.

## 10. Review backlog carried into phase 2 (OrchardCore)

From the review of the phase 0 fix commits (2026-12-19):

- N1: about 30 tool bases still use "published principal if signed in, else HTTP user" (for example `Bookings/AI/BookingsAIToolBase.cs:86`, `Dispatch/AI/DispatchAdminToolBase.cs:28`, `AI.Core/AIModuleTools.cs:55`); storefront tools read `HttpContext.User` (`AgenticCommerce/AI/StartStoreCheckoutTool.cs:81`). Move all to the shared caller.
- N3: pickers: keep unknown tool names (a disabled feature's tool comes back; the gate re-checks every call), drop unknown instance names (names can be reused), show unknown tools as unavailable; only `AccessAnyAITool` may prune them.
- N4: editors build the ticked set from resolved (alias) names, case-insensitive (`AIProfileToolsDisplayDriver.cs:78`, `AIProfilePostSessionDisplayDriver.cs:91`, and every other picker).
- N5: changelog line for `IAIToolInstanceAccessor.GetAllInstancesAsync`.
- N6: `AI.Agent/Profiles/Access/SetAIProfileCapabilitiesPolicy.cs:68-85` checks only added tools and instances, never agents, and the tool replaces lists wholesale (can remove tools the caller can't pick). Reuse the profiles API rule.
- N7: MCP keys from recipes or shell configuration skip the 32-character minimum: log a warning on import, document it.
- N8: the view hard-codes 32; use `McpServerApiKeys.MinimumLength`.
- Tests missing: post-session kept view, `DefaultAIToolInstanceAccessor.GetAllInstancesAsync`, alias ticked in editors.
