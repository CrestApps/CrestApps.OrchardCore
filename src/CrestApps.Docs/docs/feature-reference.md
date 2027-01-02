---
sidebar_position: 3
title: Feature ID Reference
description: Complete reference of the manifest-backed feature IDs declared by the modules in this repository.
user_manual:
  - user-manual/getting-started/features-and-settings
---

# Feature ID Reference

Every feature ID declared by a module under `src/Modules`, grouped by the **Category** the manifest gives it.
That category is the heading the feature appears under in **Tools** → **Features**, so this page reads in the same
order as that screen.

A module whose manifest declares no explicit `[Feature]` still contributes one feature whose ID is the module
(assembly) name, so every row below is an ID you can enable, list in a recipe, or use in a `[Feature]`
attribute.

Features marked **dependency only** cannot be turned on directly. Enabling a feature that depends on them
turns them on, and they disappear again when nothing needs them.

## Artificial Intelligence

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.AI` | AI Services (dependency only) | [AI Services](ai/overview.md) |
| `CrestApps.OrchardCore.AI.ConnectionManagement` | AI Connection Management | [AI Providers](ai/providers/index.md) |
| `CrestApps.OrchardCore.AI.ToolInstances` | AI Tool Instances | [AI Tool Instances](ai/tool-instances.md) |
| `CrestApps.OrchardCore.AI.Personas` | AI Personas | [AI Personas](ai/personas.md) |
| `CrestApps.OrchardCore.AI.Suggestions` | AI Suggestions | [AI Suggestions](ai/suggestions.md) |
| `CrestApps.OrchardCore.AI.Chat.Core` | AI Chat Services (dependency only) | [AI Services](ai/overview.md) |
| `CrestApps.OrchardCore.AI.Chat.Api` | AI Chat WebAPI | [AI Services](ai/overview.md) |
| `CrestApps.OrchardCore.AI.Chat` | AI Chat | [AI Chat](ai/chat.md) |
| `CrestApps.OrchardCore.AI.Chat.AdminWidget` | AI Chat Admin Widget | [AI Chat](ai/chat.md) |
| `CrestApps.OrchardCore.AI.Chat.Analytics` | AI Chat Session Analytics | [AI Chat Session Analytics](ai/chat-analytics.md) |
| `CrestApps.OrchardCore.AI.UsageAnalytics` | AI Usage Analytics | [AI Usage Analytics](ai/usage-analytics.md) |
| `CrestApps.OrchardCore.AI.Chat.Interactions` | AI Chat Interactions | [AI Chat Interactions](ai/chat-interactions.md) |
| `CrestApps.OrchardCore.AI.Agent` | Orchard Core AI Agent | [AI Agents](ai/agent.md) |
| `CrestApps.OrchardCore.AI.Prompting` | AI Prompt Templates | [AI Prompt Templates](ai/prompt-templates.md) |
| `CrestApps.OrchardCore.AzureAIInference` | Azure AI Inference Chat | [Azure AI Inference](ai/providers/azure-ai-inference.md) |
| `CrestApps.OrchardCore.Ollama` | Ollama AI Chat | [Ollama](ai/providers/ollama.md) |
| `CrestApps.OrchardCore.OpenAI` | OpenAI Chat | [OpenAI Provider](ai/providers/openai.md) |
| `CrestApps.OrchardCore.OpenAI.Azure` | Azure OpenAI Chat | [Azure OpenAI Provider](ai/providers/azure-openai.md) |

## Artificial Intelligence - Orchestrators

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.AI.Chat.Claude` | AI Claude Orchestrator | [Claude Integration](ai/claude.md) |
| `CrestApps.OrchardCore.AI.Chat.Copilot` | AI Copilot Orchestrator | [Copilot Integration](ai/copilot.md) |

## Artificial Intelligence - Knowledgebase

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.AI.Documents` | AI Documents (dependency only) | [AI Documents](ai/documents/index.md) |
| `CrestApps.OrchardCore.AI.Documents.ChatInteractions` | AI Documents for Chat Interactions | [AI Documents](ai/documents/index.md) |
| `CrestApps.OrchardCore.AI.Documents.ChatSessions` | AI Documents for Chat Sessions | [AI Documents](ai/documents/index.md) |
| `CrestApps.OrchardCore.AI.Documents.Profiles` | AI Documents for Profiles | [AI Documents](ai/documents/index.md) |
| `CrestApps.OrchardCore.AI.Documents.Azure` | AI Documents - Azure Blob Storage | [Azure Blob Storage](ai/documents/azure-blob-storage.md) |
| `CrestApps.OrchardCore.AI.Documents.AzureAI` | AI Documents indexing using Azure AI Search | [Azure AI Search](ai/documents/azure-ai.md) |
| `CrestApps.OrchardCore.AI.Documents.Elasticsearch` | AI Documents indexing using Elasticsearch | [Elasticsearch](ai/documents/elasticsearch.md) |
| `CrestApps.OrchardCore.AI.Documents.OpenXml` | AI Documents (OpenXml) | [Open XML](ai/documents/openxml.md) |
| `CrestApps.OrchardCore.AI.Documents.Pdf` | AI Documents (PDF) | [PDF](ai/documents/pdf.md) |
| `CrestApps.OrchardCore.AI.DataSources` | AI Data Sources (dependency only) | [AI Data Sources](ai/data-sources/index.md) |
| `CrestApps.OrchardCore.AI.DataSources.AzureAI` | AI Data Sources - Azure AI Search | [Azure AI Search](ai/data-sources/azure-ai.md) |
| `CrestApps.OrchardCore.AI.DataSources.Elasticsearch` | AI Data Sources - Elasticsearch | [Elasticsearch](ai/data-sources/elasticsearch.md) |
| `CrestApps.OrchardCore.AI.DataSources.PostgreSQL` | AI Data Sources - PostgreSQL | [PostgreSQL](ai/data-sources/postgresql.md) |
| `CrestApps.OrchardCore.AI.WebCrawlers` | AI Web Crawlers | [Web Crawlers](ai/data-sources/web-crawlers.md) |
| `CrestApps.OrchardCore.AI.FileSources` | AI File Sources | [AI File Sources](ai/file-sources.md) |
| `CrestApps.OrchardCore.AI.FileSources.Ftp` | AI File Sources - FTP | [AI File Sources](ai/file-sources.md#ftp-and-sftp-connectors) |
| `CrestApps.OrchardCore.AI.FileSources.Sftp` | AI File Sources - SFTP | [AI File Sources](ai/file-sources.md#ftp-and-sftp-connectors) |
| `CrestApps.OrchardCore.AI.Memory` | AI Memory (dependency only) | [AI Memory](ai/memory.md) |
| `CrestApps.OrchardCore.AI.Memory.AzureAI` | AI Memory indexing using Azure AI Search | [AI Memory - Azure AI Search](ai/memory-azure-ai.md) |
| `CrestApps.OrchardCore.AI.Memory.Elasticsearch` | AI Memory indexing using Elasticsearch | [AI Memory - Elasticsearch](ai/memory-elasticsearch.md) |

## Artificial Intelligence - MCP

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.AI.Mcp` | Model Context Protocol (MCP) Client | [MCP Client](ai/mcp/client.md) |
| `CrestApps.OrchardCore.AI.Mcp.Stdio` | Model Context Protocol (MCP) Local Client | [MCP Client](ai/mcp/client.md) |
| `CrestApps.OrchardCore.AI.Mcp.Server` | Model Context Protocol (MCP) Server | [MCP Server](ai/mcp/server.md) |
| `CrestApps.OrchardCore.AI.Mcp.Resources.Ftp` | Model Context Protocol (MCP) FTP Resource | [MCP FTP Resource](ai/mcp/ftp.md) |
| `CrestApps.OrchardCore.AI.Mcp.Resources.Sftp` | Model Context Protocol (MCP) SFTP Resource | [MCP SFTP Resource](ai/mcp/sftp.md) |
| `CrestApps.OrchardCore.AI.WebMcp` | WebMCP | [WebMCP](ai/mcp/webmcp.md) |

## Artificial Intelligence - A2A

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.AI.A2A` | Agent-to-Agent (A2A) Client | [A2A Client](ai/a2a/client.md) |
| `CrestApps.OrchardCore.AI.A2A.Host` | Agent-to-Agent (A2A) Host | [A2A Host](ai/a2a/host.md) |

## Contact Center

The Contact Center reports (executive, interaction, queue/SLA, agent, transfer, recording, campaign, and subject) and the Orchard Core Workflows bridge are **not** separate features. Reports activate automatically when `CrestApps.OrchardCore.ContactCenter.Queues` and `CrestApps.OrchardCore.Reports` are both enabled; the workflow activities activate automatically when `OrchardCore.Workflows` is enabled alongside Contact Center. See [Agents, Queues & Dialer](contact-center/agents-queues-dialer.md) and [Workflows automation](contact-center/workflows.md).

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.Omnichannel` | Omnichannel | [Omnichannel Communications](omnichannel/index.md) |
| `CrestApps.OrchardCore.Omnichannel.AzureCommunicationServices` | Omnichannel - Azure Communication Services | [Azure Communication Services](omnichannel/azure-communication-services.md) |
| `CrestApps.OrchardCore.Omnichannel.EventGrid` | Omnichannel - Azure Event Grid | [Azure Event Grid](omnichannel/event-grid.md) |
| `CrestApps.OrchardCore.Omnichannel.Activities` | Omnichannel Activities | [Management (CRM)](omnichannel/management.md) |
| `CrestApps.OrchardCore.Omnichannel.Managements` | Omnichannel Management | [Management (CRM)](omnichannel/management.md) |
| `CrestApps.OrchardCore.Omnichannel.Sms` | SMS Omnichannel Automation | [SMS Automation](omnichannel/sms.md) |
| `CrestApps.OrchardCore.Omnichannel.Email` | Email Omnichannel Automation | [Email](omnichannel/email.md#automate-email-ai) |
| `CrestApps.OrchardCore.Omnichannel.ChannelEndpoints` | Omnichannel Channel Endpoints (dependency only) | [Management (CRM)](omnichannel/management.md#omnichannel-address) |
| `CrestApps.OrchardCore.Omnichannel.Messaging` | Omnichannel Messaging Workspace | [Messaging Workspace](omnichannel/messaging-workspace.md) |
| `CrestApps.OrchardCore.Omnichannel.Messaging.Sms` | SMS Messaging Channel | [Messaging Workspace](omnichannel/messaging-workspace.md#setting-up-sms) |
| `CrestApps.OrchardCore.Omnichannel.Messaging.Email` | Email Messaging Channel | [Email](omnichannel/email.md) |
| `CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth` | Email Mailbox Sign-In (OAuth) | [Mailbox sign-in and push](omnichannel/email-sign-in-and-push.md#oauth-mailbox-sign-in) |
| `CrestApps.OrchardCore.Omnichannel.Messaging.Email.MicrosoftGraph` | Email from Microsoft Graph | [Mailbox sign-in and push](omnichannel/email-sign-in-and-push.md#microsoft-graph) |
| `CrestApps.OrchardCore.Omnichannel.Messaging.Email.Gmail` | Email from Gmail | [Mailbox sign-in and push](omnichannel/email-sign-in-and-push.md#gmail) |
| `CrestApps.OrchardCore.ContactCenter` | Contact Center | [Contact Center](contact-center/index.md) |
| `CrestApps.OrchardCore.ContactCenter.AgentServices` | Contact Center Agent Services (dependency only) | [Agents, Queues & Dialer](contact-center/agents-queues-dialer.md) |
| `CrestApps.OrchardCore.ContactCenter.Agents` | Contact Center Agents | [Agents, Queues & Dialer](contact-center/agents-queues-dialer.md) |
| `CrestApps.OrchardCore.ContactCenter.AgentEntitlements` | Contact Center Agent Entitlements | [Agents, Queues & Dialer](contact-center/agents-queues-dialer.md) |
| `CrestApps.OrchardCore.ContactCenter.Queues` | Contact Center Work Distribution | [Agents, Queues & Dialer](contact-center/agents-queues-dialer.md) |
| `CrestApps.OrchardCore.ContactCenter.IntervalStatistics` | Contact Center Interval Statistics | [Report catalog](contact-center/report-catalog.md#interval-statistics) |
| `CrestApps.OrchardCore.ContactCenter.AITools` | Contact Center AI Tools | [AI Tools](contact-center/ai-tools.md) |
| `CrestApps.OrchardCore.ContactCenter.Dialer` | Contact Center Outbound Dialer | [Agents, Queues & Dialer](contact-center/agents-queues-dialer.md) |
| `CrestApps.OrchardCore.ContactCenter.Dialer.Paced` | Contact Center Paced Dialing | [Agents, Queues & Dialer](contact-center/agents-queues-dialer.md) |
| `CrestApps.OrchardCore.ContactCenter.Voice` | Contact Center Voice (dependency only) | [Voice routing](contact-center/voice-routing.md) |
| `CrestApps.OrchardCore.ContactCenter.Voice.Media` | Contact Center Voice Media | [Voice routing](contact-center/voice-routing.md) |
| `CrestApps.OrchardCore.ContactCenter.EntryPoints` | Contact Center Inbound Entry Points | [Entry points](user-manual/entry-points-and-ivr.md) |
| `CrestApps.OrchardCore.ContactCenter.InboundVoice` | Contact Center Inbound Voice | [Voice routing](contact-center/voice-routing.md) |
| `CrestApps.OrchardCore.ContactCenter.Recording` | Contact Center Call Recording | [Agents, Queues & Dialer](contact-center/agents-queues-dialer.md) |
| `CrestApps.OrchardCore.ContactCenter.SecureCapture` | Contact Center Secure Data Capture | [Agents, Queues & Dialer](contact-center/agents-queues-dialer.md) |
| `CrestApps.OrchardCore.ContactCenter.Supervision` | Contact Center Supervision & Live Dashboard | [Agents, Queues & Dialer](contact-center/agents-queues-dialer.md) |
| `CrestApps.OrchardCore.ContactCenter.RealTime` | Contact Center Real-Time (dependency only) | [Agents, Queues & Dialer](contact-center/agents-queues-dialer.md) |
| `CrestApps.OrchardCore.Telnyx.AiVoice` | Telnyx AI Voice Agent | [Telnyx AI Voice Agent](telephony/telnyx.md#telnyx-ai-voice-agent) |
| `CrestApps.OrchardCore.ContactCenter.BusinessHours` | Contact Center Business Hours | [Business hours and overflow](contact-center/agents-queues-dialer.md#business-hours-and-overflow) |
| `CrestApps.OrchardCore.ContactCenter.ProviderInbox` | Provider Webhook Inbox (dependency only, in the Webhooks module) | [Webhooks](modules/webhooks.md#provider-webhook-inbox) |
| `CrestApps.OrchardCore.ContactCenter.Recording.Core` | Contact Center Recording Governance (dependency only) | [Recording governance](contact-center/index.md#recording-governance) |
| `CrestApps.OrchardCore.Omnichannel.Messaging.RoutedDistribution` | Omnichannel Messaging Routed Distribution | [Messaging Workspace](omnichannel/messaging-workspace.md) |
| `CrestApps.OrchardCore.Omnichannel.Voice` | Automated Voice | [Telnyx AI Voice Agent](telephony/telnyx.md#telnyx-ai-voice-agent) |

## Telephony

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.Telephony` | Telephony | [Telephony](telephony/index.md) |
| `CrestApps.OrchardCore.Telephony.SoftPhone` | Telephony Soft Phone | [Telephony](telephony/index.md#soft-phone-widget) |
| `CrestApps.OrchardCore.Telephony.SoftPhone.Core` | Telephony Soft Phone Core (dependency only) | [Telephony](telephony/index.md) |
| `CrestApps.OrchardCore.Telephony.SoftPhone.Extension` | Telephony Soft Phone Extension | [Telephony](telephony/index.md#standalone-soft-phone-page-and-browser-extension) |
| `CrestApps.OrchardCore.Telephony.Azure` | Telephony - Azure Blob Storage | [Recording — Azure Blob Storage](telephony/recording-azure-blob-storage.md) |
| `CrestApps.OrchardCore.Omnichannel.Messaging.Azure` | Omnichannel Messaging - Azure Blob Storage | [Messaging — Azure Blob Storage](omnichannel/messaging-azure-blob-storage.md) |
| `CrestApps.OrchardCore.Telnyx` | Telnyx | [Telnyx](telephony/telnyx.md) |
| `CrestApps.OrchardCore.Asterisk` | Asterisk | [Asterisk](telephony/asterisk.md) |

## Compliance

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.DncRegistry` | DNC Registry | [DNC Registry](modules/dnc-registry.md) |
| `CrestApps.OrchardCore.DncRegistry.UsaFtc` | USA FTC Do Not Call Registry | [DNC Registry](modules/dnc-registry.md) |
| `CrestApps.OrchardCore.DncRegistry.CanadaDncl` | Canada LNNTE-DNCL Registry | [DNC Registry](modules/dnc-registry.md) |
| `CrestApps.OrchardCore.DncRegistry.Local` | Local Do Not Call Registry | [DNC Registry](modules/dnc-registry.md) |
| `CrestApps.OrchardCore.DncRegistry.Azure` | DNC Registry - Azure Blob Storage | [DNC Registry](modules/dnc-registry.md#store-local-registry-files-in-azure-blob-storage) |

## Phone Verification

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.PhoneNumbers` | Phone Numbers Services (dependency only) | [Phone Number Verifications](modules/phone-number-verifications.md) |
| `CrestApps.OrchardCore.PhoneNumbers.Verifications` | Phone Number Verifications (dependency only) | [Phone Number Verifications](modules/phone-number-verifications.md) |
| `CrestApps.OrchardCore.PhoneNumbers.Verifications.AbstractApi` | AbstractAPI Phone Number Verification | [AbstractAPI](modules/phone-number-verifications-abstractapi.md) |
| `CrestApps.OrchardCore.PhoneNumbers.Verifications.Twilio` | Twilio Phone Number Verification | [Twilio](modules/phone-number-verifications-twilio.md) |
| `CrestApps.OrchardCore.PhoneNumbers.Verifications.Veriphone` | Veriphone Phone Number Verification | [Veriphone](modules/phone-number-verifications-veriphone.md) |

## Content and Content Management

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.ContentFields` | CrestApps Content Fields | [Content Fields](modules/content-fields.md) |
| `CrestApps.OrchardCore.ContentFields.Address` | Address Field | [Content Fields](modules/content-fields.md#addressfield) |
| `CrestApps.OrchardCore.ContentFields.ConditionalFields` | Conditional Fields | [Content Fields](modules/content-fields.md#conditional-fields) |
| `CrestApps.OrchardCore.ContentAccessControl` | Content Access Control | [Content Access Control](modules/content-access-control.md) |
| `CrestApps.OrchardCore.ContentTransfer` | Content Transfer | [Content Transfer](modules/content-transfer.md) |
| `CrestApps.OrchardCore.ContentTransfer.OpenXml` | Content Transfer (OpenXml) | [Content Transfer](modules/content-transfer.md) |
| `CrestApps.OrchardCore.ContentTransfer.Azure` | Content Transfer - Azure Blob Storage | [Content Transfer](modules/content-transfer.md#store-import-and-export-files-in-azure-blob-storage) |
| `CrestApps.OrchardCore.ProtectedFiles.Azure` | Protected Files - Azure Blob Storage | [Protected Files](modules/protected-files.md#store-protected-files-in-azure-blob-storage) |
| `CrestApps.OrchardCore.Seo` | Advanced SEO | [Advanced SEO](modules/advanced-seo.md) |
| `CrestApps.OrchardCore.NLWeb` | NLWeb | [NLWeb](modules/nlweb.md) |
| `CrestApps.OrchardCore.Accounts` | Accounts | [Accounts](modules/accounts.md) |
| `CrestApps.OrchardCore.Accounts.Members` | Account Members | [Accounts](modules/accounts.md#account-members) |
| `CrestApps.OrchardCore.Accounts.Locations` | Account Locations | [Accounts](modules/accounts.md#account-locations) |
| `CrestApps.OrchardCore.Accounts.EmailDomains` | Account E-mail Domains | [Accounts](modules/accounts.md#account-e-mail-domains) |
| `CrestApps.OrchardCore.Addresses` | Addresses | [Addresses](modules/addresses.md) |
| `CrestApps.OrchardCore.Addresses.Countries` | Address Countries | [Addresses](modules/addresses.md#country-lists) |
| `CrestApps.OrchardCore.Addresses.GooglePlaces` | Address Suggestions (Google Places) | [Addresses](modules/addresses.md#address-suggestions) |
| `CrestApps.OrchardCore.Products` | Products | [Products](modules/products.md) |
| `CrestApps.OrchardCore.Products.Elasticsearch` | Product Search (Elasticsearch) | [Products](modules/products.md#search-servers) |
| `CrestApps.OrchardCore.Products.Lucene` | Product Search (Lucene) | [Products](modules/products.md#search-servers) |
| `CrestApps.OrchardCore.Products.AzureAI` | Product Search (Azure AI Search) | [Products](modules/products.md#search-servers) |
| `CrestApps.OrchardCore.Wizard` | Wizard | [Wizard](modules/wizard.md) |

## Reporting

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.Reports` | Reports | [Reports](modules/reports.md) |
| `CrestApps.OrchardCore.Reports.OpenXml` | Reports (OpenXml) | [Reports](modules/reports.md) |
| `CrestApps.OrchardCore.Reports.Pdf` | Reports (PDF) | [Reports](modules/reports.md) |
| `CrestApps.OrchardCore.Reports.Builder` | Report Builder | [Report Builder](modules/report-builder/index.md) |

## Calendar

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.Calendars` | Calendars | [Calendars](modules/calendars.md) |
| `CrestApps.OrchardCore.Calendars.Teams` | Team Calendars | [Calendars](modules/calendars.md#calendar-types) |
| `CrestApps.OrchardCore.Calendars.Resources` | Resource Calendars | [Calendars](modules/calendars.md#conflicts-and-concurrency) |
| `CrestApps.OrchardCore.Calendars.Office` | Office Calendars | [Calendars](modules/calendars.md#calendar-types) |
| `CrestApps.OrchardCore.Calendars.Reminders` | Calendar Reminders | [Calendars](modules/calendars.md#reminders) |
| `CrestApps.OrchardCore.Calendars.Invitations` | Calendar Invitations | [Calendars](modules/calendars.md#invitations) |
| `CrestApps.OrchardCore.Calendars.Feeds` | Calendar Feeds | [Calendars](modules/calendars.md#icalendar-feeds-import-and-export) |
| `CrestApps.OrchardCore.Calendars.External` | External Calendars | [Calendars](modules/calendars.md#external-calendars) |
| `CrestApps.OrchardCore.Calendars.Api` | Calendars API | [Calendars](modules/calendars.md#http-api) |
| `CrestApps.OrchardCore.Scheduling` | Scheduling | [Scheduling](modules/scheduling.md) |
| `CrestApps.OrchardCore.Scheduling.SelfService` | Scheduling Self-Service | [Scheduling](modules/scheduling.md#self-service) |
| `CrestApps.OrchardCore.Scheduling.Api` | Scheduling API | [Scheduling](modules/scheduling.md#http-api) |

## Workforce

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.Skills` | Skills | [Skills](modules/skills.md) |
| `CrestApps.OrchardCore.Skills.IssuedCertificates` | Skills: Issued Certificates | [Skills](modules/skills.md#issued-certificates) |
| `CrestApps.OrchardCore.Teams` | Teams | [Teams](modules/teams.md) |
| `CrestApps.OrchardCore.Agreements` | Agreements | [Agreements](modules/agreements.md) |
| `CrestApps.OrchardCore.Agreements.Invoicing` | Agreement Billing | [Agreement Billing](modules/agreements-invoicing.md) |
| `CrestApps.OrchardCore.Proposals` | Proposals | [Proposals](modules/proposals.md) |
| `CrestApps.OrchardCore.Signatures` | Signatures | [Signatures](modules/signatures.md) |
| `CrestApps.OrchardCore.PaymentAuthorizations` | Payment Authorizations | [Payment Authorizations](modules/payment-authorizations.md) |
| `CrestApps.OrchardCore.Waivers` | Waivers and Consent Forms | [Waivers](modules/waivers.md) |
| `CrestApps.OrchardCore.Waivers.SigningLinks` | Waiver Signing Links | [Waivers](modules/waivers.md#signing-links) |
| `CrestApps.OrchardCore.BusinessHours` | Business Hours | [Business Hours](modules/business-hours.md#the-business-hours-feature) |
| `CrestApps.OrchardCore.ServiceLevels` | Service Levels | [Service Levels](modules/service-levels.md) |
| `CrestApps.OrchardCore.Timeline` | Timeline | [Timeline](modules/timeline.md) |
| `CrestApps.OrchardCore.FollowUps` | Follow-ups | [Follow-ups](modules/follow-ups.md) |
| `CrestApps.OrchardCore.Tickets` | Tickets | [Tickets](modules/tickets.md) |
| `CrestApps.OrchardCore.Tickets.Api` | Tickets API | [Tickets](modules/tickets/api.md) |
| `CrestApps.OrchardCore.Tickets.Assets` | Tickets Assets | [Tickets and assets](modules/tickets/assets.md) |
| `CrestApps.OrchardCore.Tickets.Changes` | Tickets Changes | [Changes](modules/tickets/changes.md) |
| `CrestApps.OrchardCore.Tickets.Email` | Tickets E-mail | [E-mail to tickets](modules/tickets/email.md) |
| `CrestApps.OrchardCore.Tickets.Templates` | Ticket Templates | [Ticket templates](modules/tickets/templates.md) |
| `CrestApps.OrchardCore.Tickets.Recurring` | Recurring Tickets | [Recurring tickets](modules/tickets/recurring-tickets.md) |
| `CrestApps.OrchardCore.Boards` | Boards | [Boards](modules/boards.md) |
| `CrestApps.OrchardCore.Tickets.Portal` | Tickets Portal | [Tickets](modules/tickets/portal-and-web-form.md#portal) |
| `CrestApps.OrchardCore.Tickets.WebForm` | Ticket Web Form | [Tickets](modules/tickets/portal-and-web-form.md#web-form) |
| `CrestApps.OrchardCore.KnowledgeBase` | Knowledge Base | [Knowledge Base](modules/knowledge-base.md) |
| `CrestApps.OrchardCore.KnowledgeBase.Lifecycle` | Knowledge Base Lifecycle | [Article lifecycle](modules/knowledge-base/lifecycle.md) |
| `CrestApps.OrchardCore.Attachments` | Attachments | [Attachments](modules/attachments.md) |
| `CrestApps.OrchardCore.Workforce` | Workforce | [Workforce](modules/workforce.md) |
| `CrestApps.OrchardCore.Workforce.ShiftPlanning` | Workforce Shift Planning | [Workforce](modules/workforce.md#shift-planning) |
| `CrestApps.OrchardCore.Workforce.ContactCenter` | Workforce for Contact Center | [Workforce for Contact Center](modules/workforce-contact-center.md) |
| `CrestApps.OrchardCore.Workforce.ContactCenter.SignInPunches` | Contact Center Sign-in Punches | [Workforce for Contact Center](modules/workforce-contact-center.md#sign-in-punches) |
| `CrestApps.OrchardCore.Workforce.ContactCenter.TimeTracker` | Contact Center Time Tracker | [Workforce for Contact Center](modules/workforce-contact-center.md#agent-states-in-time-tracker) |
| `CrestApps.OrchardCore.Workforce.Forecasting` | Workforce Forecasting | [Workforce for Contact Center](modules/workforce-contact-center.md#forecasting) |
| `CrestApps.OrchardCore.Workforce.Intraday` | Workforce Intraday | [Workforce for Contact Center](modules/workforce-contact-center.md#intraday) |
| `CrestApps.OrchardCore.Workforce.Adherence` | Workforce Adherence | [Workforce for Contact Center](modules/workforce-contact-center.md#adherence) |
| `CrestApps.OrchardCore.Rates` | Rates | [Rates](modules/rates.md) |
| `CrestApps.OrchardCore.Rates.Api` | Rates API | [Rates](modules/rates.md#api) |
| `CrestApps.OrchardCore.ResourcePlanning` | Resource Planning | [Resource Planning](modules/resource-planning.md) |

## Professional Services and Projects

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.ProfessionalServices` | Professional Services | [Professional Services](modules/professional-services.md) |
| `CrestApps.OrchardCore.ProfessionalServices.Portal` | Professional Services Portal | [Professional Services Portal](modules/professional-services-portal.md) |
| `CrestApps.OrchardCore.ProfessionalServices.Analytics` | Professional Services Analytics | [Professional Services Analytics](modules/professional-services-analytics.md) |
| `CrestApps.OrchardCore.Projects` | Projects | [Projects](modules/projects.md) |
| `CrestApps.OrchardCore.Projects.Templates` | Project Templates | [Projects](modules/projects.md#templates-and-quotes) |
| `CrestApps.OrchardCore.Projects.Billing` | Project Billing | [Projects](modules/projects.md#milestone-billing) |
| `CrestApps.OrchardCore.Projects.Api` | Projects API | [Projects](modules/projects.md) |
| `CrestApps.OrchardCore.Projects.Portal` | Project Portal | [Professional Services Portal](modules/professional-services-portal.md) |
| `CrestApps.OrchardCore.Integrations.Rmm` | RMM Integration | [RMM](modules/rmm.md) |
| `CrestApps.OrchardCore.Integrations.Rmm.NinjaOne` | RMM Integration - NinjaOne | [RMM](modules/rmm.md) |

## Finance

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.Approvals` | Approvals | [Approvals](modules/approvals.md) |
| `CrestApps.OrchardCore.Payroll.PaySetup` | Pay Setup | [Payroll](modules/payroll.md) |
| `CrestApps.OrchardCore.Payroll` | Payroll | [Payroll](modules/payroll.md) |
| `CrestApps.OrchardCore.Payroll.MultipleEmployers` | Multiple Employers | [Payroll](modules/payroll.md#multiple-employers) |
| `CrestApps.OrchardCore.Payroll.UnitedStates` | United States Payroll Filings | [Payroll](modules/payroll.md#united-states) |
| `CrestApps.OrchardCore.Payroll.Canada` | Canada Payroll Filings | [Payroll](modules/payroll.md#canada) |
| `CrestApps.OrchardCore.Taxation.IncomeTax` | Income Tax | [Taxation](modules/taxation.md#income-tax) |
| `CrestApps.OrchardCore.Taxation.IncomeTax.UnitedStates` | United States Income Tax | [Taxation](modules/taxation.md#country-packs) |
| `CrestApps.OrchardCore.Taxation.IncomeTax.Canada` | Canada Income Tax | [Taxation](modules/taxation.md#country-packs) |
| `CrestApps.OrchardCore.Banking` | Bank Accounts | [Banking](modules/banking.md#bank-accounts) |
| `CrestApps.OrchardCore.Banking.Checks` | Checks | [Banking](modules/banking.md#checks) |
| `CrestApps.OrchardCore.Banking.Disbursements` | Disbursements | [Banking](modules/banking.md#disbursements-and-direct-deposit) |
| `CrestApps.OrchardCore.Banking.AchOrigination` | ACH Origination | [ACH Origination](modules/ach-origination.md) |
| `CrestApps.OrchardCore.Banking.DirectDeposit` | Direct Deposit | [Banking](modules/banking.md#providers) |
| `CrestApps.OrchardCore.Banking.BankDebits` | Bank Debits | [Bank Debits](modules/bank-debits.md) |
| `CrestApps.OrchardCore.Plaid` | Plaid Bank Account Linking | [Plaid](modules/plaid.md) |

## Geo

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.Geo` | Geo, Maps and Territories | [Geo](modules/geo.md) |
| `CrestApps.OrchardCore.Geo.AzureMaps` | Azure Maps | [Geo](modules/geo.md#providers) |
| `CrestApps.OrchardCore.Geo.GoogleMaps` | Google Maps | [Geo](modules/geo.md#providers) |
| `CrestApps.OrchardCore.Geo.Osrm` | OSRM | [Geo](modules/geo.md#providers) |

## Field service

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.Assets` | Assets | [Assets](modules/assets.md) |
| `CrestApps.OrchardCore.Assets.Fleet` | Fleet | [Assets](modules/assets.md#fleet) |
| `CrestApps.OrchardCore.Assets.Relationships` | Asset Relationships | [Assets](modules/assets.md#configuration-items) |
| `CrestApps.OrchardCore.Assets.Software` | Software Licenses | [Assets](modules/assets.md#software-licenses) |
| `CrestApps.OrchardCore.Assets.Discovery` | Asset Discovery | [Assets](modules/assets.md#discovery) |
| `CrestApps.OrchardCore.Dispatch` | Dispatch | [Dispatch](modules/dispatch.md) |
| `CrestApps.OrchardCore.TimeTracker` | Time Tracker | [Time Tracker](modules/time-tracker.md) |
| `CrestApps.OrchardCore.TimeTracker.Approvals` | Time Approval | [Time Approval](modules/time-approval.md) |
| `CrestApps.OrchardCore.WorkOrders` | Work Orders | [Work Orders](modules/work-orders.md) |
| `CrestApps.OrchardCore.WorkOrders.Agreements` | Service Agreements | [Work Orders](modules/work-orders.md#service-agreements) |

## Learning

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.Learning` | Learning | [Learning](modules/learning.md) |
| `CrestApps.OrchardCore.Learning.LearnerPages` | Learner Pages | [Learning](modules/learning.md#learner-pages) |
| `CrestApps.OrchardCore.Learning.SelfEnrollment` | Self Enrollment | [Learning](modules/learning.md#learner-pages) |
| `CrestApps.OrchardCore.Learning.CourseCategories` | Course Categories | [Learning](modules/learning.md#course-categories) |
| `CrestApps.OrchardCore.Learning.Cohorts` | Enrollment by Cohort | [Learning](modules/learning.md#enrollment-by-cohort) |
| `CrestApps.OrchardCore.Learning.Assessments` | Learning Assessments | [Learning Assessments](modules/learning-assessments.md) |
| `CrestApps.OrchardCore.Learning.Assessments.Gradebook` | Learning Gradebook | [Learning Assessments](modules/learning-assessments.md) |
| `CrestApps.OrchardCore.Learning.Assessments.MoodleImport` | Learning Moodle Import | [Learning Assessments](modules/learning-assessments.md#moodle-import) |
| `CrestApps.OrchardCore.Learning.AI` | Learning Assistant | [Learning AI](modules/learning-ai.md) |
| `CrestApps.OrchardCore.Learning.AI.Authoring` | Learning Authoring Assistant | [Learning AI](modules/learning-ai.md#author-prompts) |
| `CrestApps.OrchardCore.Learning.Certifications` | Learning Certifications | [Learning Certifications](modules/learning-certifications.md) |
| `CrestApps.OrchardCore.Learning.Classes` | Learning Classes | [Learning Classes](modules/learning-classes.md) |
| `CrestApps.OrchardCore.Learning.Commerce` | Learning Commerce | [Learning Commerce](modules/learning-commerce.md) |
| `CrestApps.OrchardCore.Learning.Coursework` | Learning Coursework | [Learning Coursework](modules/learning-coursework.md) |
| `CrestApps.OrchardCore.Learning.Packages.Scorm` | Learning SCORM Packages | [Learning Packages](modules/learning-packages.md) |
| `CrestApps.OrchardCore.Learning.Packages.Cmi5` | Learning cmi5 Packages | [Learning Packages](modules/learning-packages.md#cmi5) |
| `CrestApps.OrchardCore.Learning.Xapi` | Learning Record Store | [Learning Record Store](modules/learning-xapi.md) |
| `CrestApps.OrchardCore.Learning.Lti` | External Tools | [Learning External Tools](modules/learning-lti.md) |
| `CrestApps.OrchardCore.Learning.Credentials` | Digital Credentials | [Learning Digital Credentials](modules/learning-credentials.md) |
| `CrestApps.OrchardCore.Learning.Programs` | Learning Paths | [Learning Programs](modules/learning-programs.md) |
| `CrestApps.OrchardCore.Learning.Programs.RequiredLearning` | Required Learning | [Learning Programs](modules/learning-programs.md#required-learning) |
| `CrestApps.OrchardCore.Learning.Programs.TeamLearning` | Team Learning | [Learning Programs](modules/learning-programs.md#team-learning) |

## Surveys

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.Surveys` | Surveys | [Surveys](modules/surveys/index.md) |
| `CrestApps.OrchardCore.Surveys.Invitations` | Survey Invitations | [Collecting responses](modules/surveys/collecting.md#invitations) |
| `CrestApps.OrchardCore.Surveys.Embedding` | Survey Embedding | [Collecting responses](modules/surveys/collecting.md#embedding) |
| `CrestApps.OrchardCore.Surveys.Qti` | QTI Question Import | [Versions](modules/surveys/versions.md#bank-questions) |
| `CrestApps.OrchardCore.Surveys.Api` | Surveys API | [Surveys API](modules/surveys/api.md) |
| `CrestApps.OrchardCore.Surveys.AI` | Surveys AI | [Surveys AI](modules/surveys/ai.md) |

## Data connectors

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.DataConnectors` | Data Connectors | [Data Connectors](modules/data-connectors.md) |
| `CrestApps.OrchardCore.DataConnectors.Http` | HTTP API Data Connector | [Data Connectors](modules/data-connectors.md#http-api) |
| `CrestApps.OrchardCore.DataConnectors.Elasticsearch` | Elasticsearch Data Connector | [Data Connectors](modules/data-connectors.md#elasticsearch) |
| `CrestApps.OrchardCore.DataConnectors.Files` | Media Files Data Connector | [Data Connectors](modules/data-connectors.md#media-files) |
| `CrestApps.OrchardCore.DataConnectors.SqlServer` | SQL Server Data Connector | [Data Connectors](modules/data-connectors.md#sql-server) |

## Commerce

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.Customers` | Customers | [Customers](modules/customers.md) |
| `CrestApps.OrchardCore.Commerce.Foundation` | Commerce Foundation (dependency only) | [Commerce](modules/commerce.md#the-commerce-foundation-and-commerce-features) |
| `CrestApps.OrchardCore.Commerce` | Commerce (dependency only) | [Commerce](modules/commerce.md#the-commerce-foundation-and-commerce-features) |
| `CrestApps.OrchardCore.Checkout` | Checkout | [Checkout](modules/checkout.md) |
| `CrestApps.OrchardCore.Checkout.BankDebits` | Pay by Bank Account (needs Checkout and Bank Debits) | [Bank Debits](modules/bank-debits.md#paying-in-checkout) |
| `CrestApps.OrchardCore.Checkout.MailingLists` | Mailing List Welcome Coupon (needs Checkout and Mailing Lists) | [Mailing Lists](modules/mailing-lists.md#welcome-coupon) |
| `CrestApps.OrchardCore.Markets` | Markets | [Markets](modules/markets.md) |
| `CrestApps.OrchardCore.Accounts.B2B` | Accounts B2B | [Accounts B2B](modules/accounts-b2b.md) |
| `CrestApps.OrchardCore.Marketing` | Marketing | [Marketing](modules/marketing.md) |
| `CrestApps.OrchardCore.Carts.Wishlists` | Wishlists | [Carts and Orders](modules/carts-and-orders.md#wishlists) |
| `CrestApps.OrchardCore.Reports.Subscriptions` | Report Subscriptions | [Reports](modules/reports.md#report-subscriptions) |
| `CrestApps.OrchardCore.Products.Api` | Catalog API | [Products](modules/products.md#api) |
| `CrestApps.OrchardCore.Carts.Api` | Cart API | [Carts and Orders](modules/carts-and-orders.md#api) |
| `CrestApps.OrchardCore.Checkout.Api` | Checkout API | [Checkout](modules/checkout.md#the-commerce-api) |
| `CrestApps.OrchardCore.Orders.Api` | Orders API | [Carts and Orders](modules/carts-and-orders.md#api) |
| `CrestApps.OrchardCore.Customers.Api` | Customers API | [Customers](modules/customers.md#api) |
| `CrestApps.OrchardCore.Shipping.Api` | Shipping API | [Shipping](modules/shipping.md#api) |
| `CrestApps.OrchardCore.Fulfillment` | Fulfillment Partners | [Fulfillment Partners](modules/fulfillment-partners.md) |
| `CrestApps.OrchardCore.Inventory.Api` | Inventory API | [Inventory](modules/inventory.md#api) |
| `CrestApps.OrchardCore.Commerce.Webhooks` | Commerce Webhooks | [Commerce Webhooks](modules/commerce-webhooks.md) |
| `CrestApps.OrchardCore.AgenticCommerce` | Agentic Commerce | [Agentic Commerce](modules/agentic-commerce.md) |
| `CrestApps.OrchardCore.AgenticCommerce.Ucp` | Universal Commerce Protocol | [Agentic Commerce](modules/agentic-commerce.md#ucp-profile-and-negotiation) |
| `CrestApps.OrchardCore.AgenticCommerce.Ucp.IdentityLinking` | UCP Account Linking | [Agentic Commerce](modules/agentic-commerce.md#account-linking-ucp) |
| `CrestApps.OrchardCore.AgenticCommerce.Ucp.Catalog` | UCP Catalog and Cart | [Agentic Commerce](modules/agentic-commerce.md#catalog-and-cart-ucp) |
| `CrestApps.OrchardCore.AgenticCommerce.Ucp.Mcp` | UCP over MCP | [Agentic Commerce](modules/agentic-commerce.md#ucp-over-mcp) |
| `CrestApps.OrchardCore.AgenticCommerce.Ucp.A2a` | UCP over A2A | [Agentic Commerce](modules/agentic-commerce.md#ucp-over-a2a) |
| `CrestApps.OrchardCore.AgenticCommerce.Acp` | Agentic Commerce Protocol | [Agentic Commerce](modules/agentic-commerce.md#acp-discovery-and-versions) |
| `CrestApps.OrchardCore.AgenticCommerce.Acp.Mcp` | ACP over MCP | [Agentic Commerce](modules/agentic-commerce.md#acp-over-mcp) |
| `CrestApps.OrchardCore.AgenticCommerce.Feeds` | Agent Product Feeds | [Agentic Commerce](modules/agentic-commerce.md#agent-product-feeds) |
| `CrestApps.OrchardCore.AgenticCommerce.Ap2` | Agent Payments Protocol (Preview) | [Agentic Commerce](modules/agentic-commerce.md#ap2-mandates-preview) |
| `CrestApps.OrchardCore.Webhooks` | Webhooks | [Webhooks](modules/webhooks.md#outbound-webhooks) |
| `CrestApps.OrchardCore.PointOfSale` | Point of Sale | [Point of Sale](modules/point-of-sale.md) |
| `CrestApps.OrchardCore.PointOfSale.WebRegister` | Point of Sale Web Register | [Point of Sale](modules/point-of-sale.md#web-register) |
| `CrestApps.OrchardCore.PayLater` | Pay Later | [Pay Later](modules/pay-later.md) |
| `CrestApps.OrchardCore.Receipts` | Receipts | [Receipts](modules/receipts.md) |
| `CrestApps.OrchardCore.BusinessDocuments` | Business Documents | [Business Documents](modules/business-documents.md) |
| `CrestApps.OrchardCore.BusinessDocuments.Pdf` | Business Documents PDF | [Business Documents](modules/business-documents.md#the-pdf) |
| `CrestApps.OrchardCore.Invoicing` | Invoicing | [Invoicing](modules/invoicing.md) |
| `CrestApps.OrchardCore.Invoicing.Estimates` | Invoicing Estimates | [Invoicing](modules/invoicing.md#estimates) |
| `CrestApps.OrchardCore.Invoicing.Api` | Invoicing API | [Invoicing](modules/invoicing.md#api) |
| `CrestApps.OrchardCore.Invoicing.Billing` | Invoicing Billing | [Invoicing](modules/invoicing.md#billing-work-and-costs), [usage](modules/invoicing.md#usage-meters-and-tiers) |
| `CrestApps.OrchardCore.Invoicing.Collections` | Invoicing Collections | [Invoicing](modules/invoicing.md#late-fees-and-debit-notes) |
| `CrestApps.OrchardCore.Invoicing.Recurring` | Invoicing Recurring | [Invoicing](modules/invoicing.md#recurring-plans) |
| `CrestApps.OrchardCore.ExchangeRates` | Exchange Rates | [Exchange Rates](modules/exchange-rates.md) |
| `CrestApps.OrchardCore.Taxation` | Sales Tax | [Taxation](modules/taxation.md) |
| `CrestApps.OrchardCore.Taxation.Tables` | Tax Tables | [Taxation](modules/taxation.md#features) |
| `CrestApps.OrchardCore.Taxation.TaxJar` | TaxJar | [Taxation](modules/taxation.md#taxjar) |
| `CrestApps.OrchardCore.Taxation.Returns` | Tax Returns | [Taxation](modules/taxation.md#tax-returns) |
| `CrestApps.OrchardCore.Taxation.EFiling` | Tax E-Filing | [Taxation](modules/taxation.md#e-filing) |
| `CrestApps.OrchardCore.Transactions` | Transactions | [Transactions](modules/transactions.md) |
| `CrestApps.OrchardCore.Transactions.Notification` | Transaction Reminders | [Transactions](modules/transactions.md) |
| `CrestApps.OrchardCore.Transactions.Receipts` | Send Payment Receipts | [Transactions](modules/transactions.md#payment-receipts) |
| `CrestApps.OrchardCore.Transactions.PaymentTerms` | Payment Terms | [Transactions](modules/transactions.md#payment-terms) |
| `CrestApps.OrchardCore.AccountingSync` | Accounting Sync | [Accounting Sync](modules/accounting-sync.md) |
| `CrestApps.OrchardCore.AccountingSync.QuickBooksOnline` | Accounting Sync - QuickBooks Online | [Accounting Sync](modules/accounting-sync.md#providers) |
| `CrestApps.OrchardCore.AccountingSync.Xero` | Accounting Sync - Xero | [Accounting Sync](modules/accounting-sync.md#providers) |
| `CrestApps.OrchardCore.Expenses` | Expenses | [Expenses](modules/expenses.md) |
| `CrestApps.OrchardCore.Expenses.Billing` | Expense Billing | [Expenses](modules/expenses.md#outputs) |
| `CrestApps.OrchardCore.Inventory.Requisitions` | Purchase Requisitions | [Inventory](modules/inventory.md#purchase-requisitions) |
| `CrestApps.OrchardCore.Inventory.Tracking` | Serial and Lot Tracking | [Inventory](modules/inventory.md#serial-and-lot-tracking) |

## Payment Providers

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.Stripe` | Stripe | [Payments](modules/payments.md) |
| `CrestApps.OrchardCore.Checkout.TestProvider` | Test payments | [Checkout](modules/checkout.md#test-payments) |

## Subscriptions

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.Subscriptions` | Subscriptions | [Subscriptions](modules/subscriptions.md) |
| `CrestApps.OrchardCore.Subscriptions.Tenants` | Subscriptions - Sites | [Subscriptions](modules/subscriptions.md) |
| `CrestApps.OrchardCore.Subscriptions.Installments` | Subscriptions - Installment Plans | [Installment Plans](modules/installment-plans.md) |

## Communication

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.SignalR` | SignalR (Deprecated) | [SignalR](modules/signalr.md) |
| `CrestApps.OrchardCore.SignalR.Redis` | SignalR Redis Backplane (Deprecated) | [SignalR](modules/signalr.md) |
| `CrestApps.OrchardCore.SignalR.Azure` | SignalR Azure Backplane (Deprecated) | [SignalR](modules/signalr.md) |
| `CrestApps.OrchardCore.Telnyx.Sms` | Telnyx SMS | [Telnyx SMS](telephony/telnyx.md#telnyx-sms) |
| `CrestApps.OrchardCore.Outreach` | Outreach (dependency only) | [Outreach](modules/outreach.md) |
| `CrestApps.OrchardCore.Consent` | E-mail Preferences (dependency only) | [E-mail Preferences and Consent](modules/consent.md) |
| `CrestApps.OrchardCore.EmailOutbox` | E-mail Outbox (dependency only) | [Templated e-mails](modules/templated-emails.md#sending-an-e-mail-that-must-not-be-lost) |
| `CrestApps.OrchardCore.MailingLists` | Mailing Lists | [Mailing Lists](modules/mailing-lists.md) |
| `CrestApps.OrchardCore.MailingLists.SignupWidget` | Mailing List Sign-up Widget | [Mailing Lists](modules/mailing-lists.md#sign-up-widget) |
| `CrestApps.OrchardCore.MailingLists.Mailchimp` | Mailing Lists Mailchimp (Preview) | [Mailchimp](modules/mailing-lists-mailchimp.md) |

## Users

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.Users` | Users Core Components (dependency only) | [Users](modules/users.md) |
| `CrestApps.OrchardCore.Users.DisplayName` | User Display Name | [Users](modules/users.md) |
| `CrestApps.OrchardCore.Users.Avatars` | User Avatar | [Users](modules/users.md) |
| `CrestApps.OrchardCore.Users.Audiences` | User Audiences | [Users](modules/users.md#user-audiences) |
| `CrestApps.OrchardCore.Users.Cohorts` | Cohorts | [Users](modules/users.md#cohorts) |
| `CrestApps.OrchardCore.Users.SessionPolicy` | Session Policy | [Users](modules/users.md#session-policy) |
| `CrestApps.OrchardCore.Users.AccessReview` | Access Review | [Users](modules/users.md#access-review) |

## Multi-Tenancy

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.TenantHierarchy.Platform` | Tenant Hierarchy Platform (Default tenant only) | [Tenant Hierarchy](modules/tenant-hierarchy.md) |
| `CrestApps.OrchardCore.TenantHierarchy.Parent` | Parent Tenant (turned on by the platform) | [Tenant Hierarchy](modules/tenant-hierarchy.md) |
| `CrestApps.OrchardCore.TenantHierarchy.Child` | Child Tenant (turned on by the platform) | [Tenant Hierarchy](modules/tenant-hierarchy.md) |

## Infrastructure, Resources, and Roles

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.Recipes` | CrestApps Recipes | [Recipes](modules/recipes.md) |
| `CrestApps.OrchardCore.TimeZones` | Time Zones | [Time Zones](modules/time-zones.md) |
| `CrestApps.OrchardCore.Resources` | CrestApps Resources | [Resources](modules/resources.md) |
| `CrestApps.OrchardCore.SiteResources` | Site Resources | [Site Resources](modules/site-resources.md) |
| `CrestApps.OrchardCore.Roles` | Enhanced Roles | [Roles](modules/roles.md) |
| `CrestApps.OrchardCore.WebSockets` | WebSockets (dependency only) | [WebSockets](modules/websockets.md) |

## Theming

| Feature ID | Name | Docs |
| --- | --- | --- |
| `CrestApps.OrchardCore.Theming` | Theming (dependency only) | [CrestApps Theme](modules/theming.md) |

## Settings groups and the permissions that open them

Orchard Core's settings screen (`/Admin/Settings/{groupId}`) authorizes `SettingsPermissions.ManageGroupSettings` with the group id as the resource, and `SiteSettingsAuthorizationHandler` grants it only through the permissions registered for that group with `services.AddSiteSettingsPermission(groupId, permission)` (in `OrchardCore.Settings.Core`), besides `ManageSettings` itself. Every CrestApps settings group whose display driver checks a module permission registers that permission for its group, in the same startup (and therefore the same feature) that registers the driver, so a role that holds only the module permission and `AccessAdminPanel` can open the page.

| Group id | Permission keys | Registered by |
| --- | --- | --- |
| `site-theme` | `ManageSiteTheme` | Theming |
| `stripe` | `ManageStripeSettings` | Stripe |
| `transactions` | `ManageTransactionSettings` | Transaction Reminders (`CrestApps.OrchardCore.Transactions.Notification`) |
| `paylater` | `ManageTransactionSettings` | Pay Later |
| `receipts` | `ManageReceiptSettings` | Receipts |
| `number-series` | `ManageNumberSeries` | Business Documents |
| `invoicing` | `ManageInvoicingSettings` | Invoicing |
| `exchangeRates` | `ManageExchangeRates` | Exchange Rates |
| `tax-origin`, `tax-calculation` | `ManageTaxation` | Taxation |
| `inventory` | `ManageInventory` | Inventory |
| `shipping` | `ManageShipping` | Shipping |
| `taxjar` | `ManageTaxation` | TaxJar (`CrestApps.OrchardCore.Taxation.TaxJar`) |
| `address-suggestions` | `ManageAddressSuggestions` | Address Suggestions (Google Places) (`CrestApps.OrchardCore.Addresses.GooglePlaces`) |
| `subscriptions` | `ManageSubscriptionSettings` | Subscriptions, and its roles, Stripe currency and installment plan features |
| `telephony` | `ManageTelephonySettings` | Telephony, the soft phone widget, Asterisk and Telnyx |
| `sms` | `ManageSmsSettings` | Telnyx SMS (`CrestApps.OrchardCore.Telnyx.Sms`), whose settings section now also requires this permission, as Orchard Core's own SMS and Twilio sections do |
| `contactcenter` | `ManageContactCenter` | Contact Center, its agent numbers, recording and secure capture features |
| `ai-settings` | `ManageAIProfiles`, `ManageChatInteractionSettings`, `EditChatInteractions`, `ManageCopilotSettings`, `ManageClaudeSettings`, `ManageMcpServerSettings` | Each AI feature registers the permission its own section checks (AI, AI Chat, AI Chat admin widget, AI Data Sources, AI Documents, AI Memory, Chat Interactions, Copilot, Claude, MCP Server) |
| DNC registry groups (`ImportContentSettings`, `UsaFtcRegistry`, `CanadaDnclRegistry` in `DncRegistryConstants.SettingsGroupIds`) | `ManageDncRegistrySettings` | DNC Registry and its USA FTC and Canada DNCL features |
| `PhoneNumberVerificationsConstants.SettingsGroupIds.Verifications` | `ManagePhoneNumberVerificationSettings` | Phone Number Verifications and each provider feature |
| `mailing-lists` | `ManageMailingListSettings` | Mailing Lists (the e-mail templates) and Mailing Lists Mailchimp (the Mailchimp connection) |
| `userDisplayName` | `ManageDisplaySettings` | User Display Name |
| `avatarOptions` | `ManageAvatarSettings` | User Avatars |

The `orders` and `customers` groups are registered by their own change. Registering one permission for a shared group (such as `ai-settings`) opens the page; each section on it still checks its own permission, so the holder sees only the sections that permission covers.

A module that adds a settings driver with its own permission must call `AddSiteSettingsPermission` next to the driver registration, and reference `OrchardCore.Settings.Core`. The `SiteSettingsGroupPermissionRegistrationTests` architecture test scans every `SiteDisplayDriver` under `src/Modules` and fails when the startup that registers a driver does not register the driver's permission for its group.
