---
sidebar_label: AI Agents
sidebar_position: 8
title: AI Agents
description: Orchard Core module guidance for agent profiles and agent-enabled AI experiences.
user_manual:
  - user-manual/ai/tools-and-agents
---

# AI Agents

| | |
| --- | --- |
| **Feature Name** | Orchard Core AI Agent |
| **Feature ID** | `CrestApps.OrchardCore.AI.Agent` |

The Orchard agent module surfaces agent profiles inside Orchard Core so they can participate in module-driven AI experiences such as profile-based chat, A2A hosting, and other Orchard-managed orchestration flows.

This video creates an agent, lets an assistant use it, shows the agents that come with the site and sets who may use them:

<YouTube video="ai-agents" title="Video overview of AI agents" />

Creating agent profiles and giving profiles tools in the admin is described in the User Manual under [Tools and agents](../user-manual/ai/tools-and-agents.md).

## What this module adds in Orchard Core

- Orchard-aware AI tools for system, recipe, tenant, content, role, user, workflow, analytics, and communication scenarios
- agent-related profile editing support through the Orchard AI profile experience
- compatibility with Orchard modules such as A2A host, recipes, tenants, content types, contents, and workflows when those features are enabled

## How to use it in Orchard

Enable **Orchard Core AI Agent** (listed under **Artificial Intelligence** in **Tools** → **Features**) together with the base AI features. Its tools then appear, grouped by category, in the **Tools** section of the **Capabilities** tab of AI profiles, profile templates and chat interactions. The **Agent** profile type itself (with its **Description** and **Availability** fields) comes from the base AI module. Enable the related Orchard features if you want additional tool categories to appear.

The exact tool set available to agents depends on which Orchard modules are enabled. For example, tenant-management tools only light up when Orchard tenants support is enabled, and recipe tools depend on Orchard recipes support.

For the complete Orchard-specific AI function catalog, including the feature that enables each function and its description, see [AI Tools](tools.md).

## Orchard-specific role of agent profiles

In Orchard Core, agent profiles are useful when you want:

- specialized AI capabilities that can be attached to other AI experiences
- locally hosted agents that can be exposed through [A2A Host](a2a/host.md)
- Orchard-aware AI automation over content, tenants, recipes, roles, users, and workflows

Every agent, one a feature adds and one you make, is also told today's date in the time zone of the user or the site, at the end of its instructions (the prompt template `agent-current-date`). It sees only the job it was handed, and no model knows the date by itself. An agent whose instructions already have the date, for example with `{{ "now" | date: "%A, %Y-%m-%d" }}`, doesn't get it twice.

## Agent tools and permissions

An agent profile runs its own tools, ticked on its **Capabilities** tab, only when **Let this agent use its tools** is on. That box stores `AgentMetadata.AllowToolInvocation`. When it is off, `AgentProxyTool` in CrestApps.Core runs the agent as a single completion with no tools, whatever is ticked. An agent called by another agent never delegates further, so delegation is one level deep.

In a recipe, set it on the profile's `AgentMetadata`:

```json
{
  "name": "AIProfile",
  "Profiles": [
    {
      "Name": "content-agent",
      "Type": "Agent",
      "Properties": {
        "AgentMetadata": {
          "Availability": "OnDemand",
          "AllowToolInvocation": true
        }
      }
    }
  ]
}
```

A profile template sets it with the `AllowToolInvocation` front-matter key, or the box of the same name in the template editor (see [AI Profile Templates](profile-templates.md#agent-starting-points-for-running-the-site)).

Every tool, tool instance and agent a profile offers is checked for the caller of each conversation: the model is offered only what the caller may call, and each call is checked again right before it runs. A profile's conversations may be anonymous, and a visitor is offered only what visitors may call. Every tool of this module [says who may call it](tools.md#who-may-call-a-tool): the permission of the admin action it does, checked right before each call, whichever profile or agent makes it. Visitors and MCP clients without a user can therefore use only the tools that anyone may call (such as `listTimeZones`, and `sendEmail` and `sendSmsMessage`, which then send only to the customer of a phone call or text conversation (`sendEmail` sends nothing without its permission); `sendNotification` is not among them) and the ones for what every visitor may do on the site, such as getting the link of a page. Do not give the **Anonymous** role a manage permission to change that: it opens the admin pages and APIs behind that permission to everyone. [The list of rules](https://github.com/CrestApps/CrestApps.OrchardCore/blob/main/docs/engineering/ai/tool-access-rules.md) names the rule of each tool, also of the other modules. A tool that declares no rule is refused. Access is also decided by who can use the profile, agent or MCP server (the profile's query permission, MCP server authentication, API keys) and by which tools the administrator ticks. A tool that works on the person's own data, such as their notifications or memory, answers that nobody is signed in when the conversation is anonymous. An agent adds no access the calling profile could not have had by ticking the same tools, but an **Always available** agent is offered to every profile on the site, including public chat widgets. Keep agents that change the site **On demand**, and tick tools that change the site only on profiles that trusted people can reach.

## Who may call an agent

An agent profile's editor has a **Who may use it** card. Its rule (`AIAgentAccessMetadata`) decides who is offered the agent and who may call it, in chats, over the MCP server and the A2A host: holders of the agent's own permission (the default, `AccessAIAgent_{name}`, implied by **Access any AI agent**), anyone, signed-in users, or holders of specific permissions. Each tool the agent runs is still checked for the same caller. The agent's own permission is only the fallback. It is listed on the **Roles** page, for every agent except system agents (**Always available** agents included), while the agent's rule is left on its default or is set to specific permissions but names none. When the rule names other permissions or opens the agent to signed-in users or anyone, it isn't listed. **Access any AI agent** is always listed.

Agents defined in code set the same rule with `Callers` and `Permissions` on their `AIAgentDefinition`. The **Shop agent** (Agentic Commerce) and the **Visitor help agent** (Scheduling), built for visitors who are not signed in, are open to anyone, and the **Learning tutor agent** (Learning) and the **My work agent** (Workforce), which serve only the signed-in person's own data, are open to signed-in users; every other agent a feature defines needs its own permission.

In a recipe, set it in the profile's `Properties`:

```json
"Properties": {
  "AIAgentAccessMetadata": {
    "Callers": "Permissions",
    "Permissions": ["ManageContent"]
  }
}
```

## Agents or tools

Splitting tools into agents trades extra model calls for smaller, focused tool sets. Each delegation is at least one more completion, plus the calling model reading the agent's answer, and details can be lost in the hand-off. The default orchestrator already trims a large tool set without agents: above `ScopingThreshold` (30) tools it keeps the ones most relevant to the message, and above `PlanningThreshold` (100) it runs a planning step first. Use an agent when an area needs many tools and its own instructions, such as content; tick tools directly when an assistant needs only a few. Do not give one profile both an agent and that agent's tools.

## Feature composition

The agent module becomes more useful as you add Orchard features:

- **Recipes** adds recipe-related tools
- **Tenants** adds tenant-management tools
- **Contents** and **Content Types** add content-management tools
- **Workflows** adds workflow-related tools

## Shared framework documentation

The reusable agent model, agent invocation patterns, and delegation concepts are documented in **CrestApps.Core**:

- [Agents](https://core.crestapps.com/docs/core/agents)

## Related Orchard features

- [AI Services](overview.md)
- [AI Chat](chat.md)
- [A2A Host](a2a/host.md)
