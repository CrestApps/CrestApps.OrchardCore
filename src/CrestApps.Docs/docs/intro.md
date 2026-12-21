---
sidebar_label: Overview
sidebar_position: 1
title: Technical Manual
description: For developers and IT. Install the CrestApps Orchard Core modules, configure them with appsettings.json and environment variables, deploy and operate them, and build on top of them.
user_manual:
  - user-manual/index
---

# Technical Manual

This manual is for **developers and IT**: the people who install the CrestApps Orchard Core modules, configure them outside the admin screens, deploy and operate them, and extend them with code.

:::tip[Looking for how to use the screens?]
The [User Manual](user-manual/index.md) is written for the people who use the app every day: agents, supervisors, managers and the administrators who work in the admin screens. It has step-by-step instructions, screencasts, use cases and training paths. Most pages in this manual link to the matching User Manual page, and the other way around.
:::

The shared platform underneath these modules is documented at **[core.crestapps.com](https://core.crestapps.com)**. Use that site for framework concepts such as orchestration internals, service APIs, tool pipelines, provider implementation details, or reusable .NET host guidance.

## Start here

1. **[Getting Started](getting-started.md)**: add the packages to your Orchard Core solution, or build and run this repository.
2. **[Configuration](configuration.md)**: every setting the modules read from `appsettings.json` and environment variables, per tenant.
3. **[Feature ID Reference](feature-reference.md)**: the feature IDs to enable in **Tools** → **Features**, in recipes, or in a `[Feature]` attribute.
4. **[Release notes](changelog/index.md)**: breaking changes and what is new in each version.

## What this manual covers

- Packages, feature IDs and feature dependencies
- Configuration through `appsettings.json`, environment variables and per-tenant settings
- Recipes and deployment steps
- Architecture: how the modules fit together and how a call, a message or an AI request flows through them
- Operations: deployment topology, runbooks and production support
- Extension points: providers, tools, handlers, report sources and other services you can replace or add

## Module groups

The menu on the left is grouped the same way.

### AI and Contact Center

- **[AI Assistant](ai/index.md)**: AI services, chat, [providers](ai/providers/index.md), [documents](ai/documents/index.md), [data sources](ai/data-sources/index.md), [realtime voice](ai/realtime-voice.md), [MCP](ai/mcp/index.md) and [A2A](ai/a2a/index.md).
- **[Contact Center](contact-center/index.md)**: [agents, queues and dialer](contact-center/agents-queues-dialer.md), [voice routing](contact-center/voice-routing.md) and [runbooks](contact-center/runbooks.md).
- **[Phone](telephony/index.md)**: the soft phone, the [Telnyx](telephony/telnyx.md) and [Asterisk](telephony/asterisk.md) providers and [custom providers](telephony/custom-providers.md).

### Customers and Marketing

- **[CRM and Messaging](omnichannel/index.md)**: [leads, accounts and opportunities](omnichannel/crm.md), [SMS automation](omnichannel/sms.md), [cadences](omnichannel/cadences.md) and the [messaging workspace](omnichannel/messaging-workspace.md).
- **[Service Desk](modules/tickets.md)**, **[Knowledge Base](modules/knowledge-base.md)** and **[Surveys](modules/surveys/index.md)**.
- **[Mailing Lists](modules/mailing-lists.md)** and **[Advanced SEO](modules/advanced-seo.md)**.

### Teams and Field Work

- **[Calendars and Scheduling](/docs/modules/calendars-and-scheduling)**, **[Workforce](modules/workforce.md)** and **[Learning (LMS)](modules/learning.md)**.
- **[Field Service](/docs/modules/field-service)** and **[Geo](modules/geo.md)**.

### Sales and Money

- **[Commerce](modules/commerce.md)**, **[Invoicing & Billing](invoicing-and-billing.md)** and **[Finance and Payroll](/docs/modules/finance-and-payroll)**.

### Platform

- **[Reports](modules/reports.md)** and the **[Report Builder](modules/report-builder/index.md)**.
- **[Standard modules](modules/index.md)**: content, users and roles, recipes, time zones, SignalR, WebSockets and other shared pieces.
- **[Samples](samples/index.md)**: the [MCP client](samples/mcp-client.md) and [A2A client](samples/a2a-client.md) samples.
