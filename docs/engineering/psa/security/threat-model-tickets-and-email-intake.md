# Threat model: tickets and e-mail intake

STRIDE model of WP16-T01. Shared controls are in the [README](README.md#shared-controls).

## Scope

Tickets (`CrestApps.OrchardCore.Tickets` with its portal, web form, API, AI tools and data sets), Tickets.Email (`CrestApps.OrchardCore.Tickets.Email`), Tickets.Changes and the CMDB links, and the e-mail channel that feeds them (`CrestApps.OrchardCore.Omnichannel.Messaging.Email`: mailbox readers, push and inbound webhooks, quarantine).

## Entry points

| Entry point | Who | Implemented in |
| --- | --- | --- |
| Admin ticket pages, list, panel, boards, desks, views | Staff with per-desk permissions | `src/Modules/CrestApps.OrchardCore.Tickets/Controllers/TicketsController.cs` and the other controllers in that folder |
| Ticket API (`MapModuleApi`) | API clients with scopes | `src/Modules/CrestApps.OrchardCore.Tickets/Api/TicketApiEndpoints.cs` |
| Portal: my requests, new request, reply, guest link | Portal users and guests with a signed link | `src/Modules/CrestApps.OrchardCore.Tickets/Portal/TicketPortalController.cs`, `TicketPortalAccess.cs`, `TicketPortalLinks.cs` |
| Public ticket web form | Anonymous visitors | `src/Modules/CrestApps.OrchardCore.Tickets/WebForm/TicketFormController.cs` |
| Ticket AI tools and assistant | Whoever may use the AI profile or agent that includes them (the tools check no permission) | `src/Modules/CrestApps.OrchardCore.Tickets/AI/TicketAITools.cs`, `TicketAssistant.cs` |
| Ticket data sets (reports, pipelines) | Report readers | `src/Modules/CrestApps.OrchardCore.Tickets/DataSourcesStartup.cs` and `Reports/` |
| Mailbox polling (IMAP, Microsoft Graph, Gmail) | Mail from anyone | `src/Modules/CrestApps.OrchardCore.Omnichannel.Messaging.Email/BackgroundTasks/EmailMailboxBackgroundTask.cs` |
| Push and inbound webhooks (Gmail push, Graph notifications, Mailgun, Postmark, Amazon SES/SNS) | Mail providers | `src/Modules/CrestApps.OrchardCore.Omnichannel.Messaging.Email/Endpoints/` |
| E-mail to ticket routing | The e-mail channel | `src/Modules/CrestApps.OrchardCore.Tickets.Email/Services/TicketEmailIntake.cs`, `TicketEmailThreads.cs`, `TicketEmailReferences.cs` |
| Attachments of tickets and e-mails | Staff, requesters, guests with a signed link | `src/Modules/CrestApps.OrchardCore.Attachments/Endpoints/AttachmentDownloadEndpoint.cs` |

## Trust boundaries

1. Internet to tenant: e-mail (forgeable headers), the web form and guest links (anonymous), provider webhooks.
2. Requester to agents: what a requester shares versus what agents keep (internal notes, protected information).
3. Desk to desk: per-desk permissions (view all, team, mine; reply, note, edit, assign).
4. Account to account: tickets of one account never reach another account's users.
5. AI model to tools: the model proposes, the tool acts for whoever uses the AI profile, without checking their permissions.

## Data stores

Ticket content items with `TicketIndex` and related indexes, the timeline (`TimelineEntry`), the e-mail log and quarantine, encrypted attachment store, the ticket desks, statuses and views catalogs, service-level timers.

## Controls

| Control | Implemented in |
| --- | --- |
| Desk-scoped access: per-desk permissions to view all, team or own tickets, applied in SQL | `src/Core/CrestApps.OrchardCore.Tickets.Core/Services/DefaultTicketAccessService.cs`, `TicketScopeFilter.cs` |
| Portal access: own requests, the account's when shared, never internal desks through the account | `src/Modules/CrestApps.OrchardCore.Tickets/Portal/TicketPortalAccess.cs` |
| Guest links: signed, bound to the requester, stop after a requester change, a merge or their time | `TicketPortalLinks.cs` with `SignedTokenService` |
| Rate limits on the portal and the web form | `src/Modules/CrestApps.OrchardCore.Tickets/Portal/RateLimitsStartup.cs` |
| Timeline visibility: requesters read public entries of their own ticket; redacted entries' text and files never show | `src/Core/CrestApps.OrchardCore.Timeline.Core/Services/DefaultTimelineAccessService.cs` and the ticket timeline provider |
| Protected information: agents see values only with the desk permission and the password, until hidden | `TicketsController.cs` |
| E-mail sender authentication: DMARC/DKIM results only from the mailbox host or a trusted server | `src/Core/CrestApps.OrchardCore.Omnichannel.Messaging.Email.Core/Inbound/` |
| Threading by the signed reference, never by the subject | `TicketEmailReferences.cs`, `TicketEmailThreads.cs` |
| Inbound throttle per sender and quarantine | `src/Core/CrestApps.OrchardCore.Omnichannel.Messaging.Email.Core/Inbound/InboundSenderThrottle.cs` |
| Webhook signatures (Mailgun HMAC with timestamp, SNS certificate and topic allow-list, Graph client state) | `src/Core/CrestApps.OrchardCore.Omnichannel.Messaging.Email.Core/Webhooks/` |
| Subject cleaning against header injection | Messaging subjects helper of the e-mail core |

## Threats

| ID | STRIDE | Threat | Mitigation | Proof |
| --- | --- | --- | --- | --- |
| TKT-S1 | Spoofing | A forged e-mail claiming the business's own address makes the system write to a stranger | The site's own addresses are recognized and the reply-to stranger is never written to | `CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.EmailInboundReceiverTests.ReceiveAsync_AForgedEmailFromTheBusinessOwnAddress_NeverWritesToTheReplyToStranger`, `CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.EmailInboundReceiverTests.ReceiveAsync_MailFromOneOfTheBusinessesOwnAddresses_IsIgnoredSoItCannotLoop` |
| TKT-S2 | Spoofing | A sender fakes a DMARC pass in a header | Only the mailbox host's own (or a trusted server's) authentication results count | `CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.ImapEmailMailboxReaderTests.ReceiveBatchAsync_TrustsOnlyTheMailboxHostsOwnAuthenticationResults`, `CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.ImapEmailMailboxReaderTests.ReceiveBatchAsync_AnEncodedWordTheSenderPutInTheHostsHeader_NeverFakesAPass`, `CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.InboundEmailAuthenticationTests.HasDmarcPass_OnlyADmarcPassForTheFromDomainCounts` |
| TKT-S3 | Spoofing | An unknown sender is treated as a known contact | A new thread from an unknown sender is unverified unless contacts are made | `CrestApps.OrchardCore.Tests.Tickets.TicketEmailIntakeTests.NewThread_FromAnUnknownSender_IsUnverified_UnlessContactsAreMade` |
| TKT-S4 | Spoofing | A forged webhook call injects mail | Signatures checked, old Mailgun calls refused, SNS only from Amazon hosts and listed topics | `CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.InboundEmailWebhookParserTests.Mailgun_IsSignatureValid_RefusesAWrongKey`, `CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.InboundEmailWebhookParserTests.Mailgun_IsSignatureValid_RefusesAReplayedOldCall`, `CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.InboundEmailWebhookParserTests.AmazonSns_IsAmazonSnsUrl_OnlyTrustsAmazonSnsHostsOverHttps`, `CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.InboundEmailWebhookParserTests.AmazonSes_ASubscriptionFromATopicNotListed_IsRefusedWithoutBeingConfirmed`, `CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.MicrosoftGraphInboundSourceTests.TheSubscription_IsMadeWithASecretClientState_OnlyOnHttps` |
| TKT-S5 | Spoofing | A forwarded guest link opens a ticket for someone else | The link is traded for a cookie, bound to the requester, and stops after a change of requester, a merge or its time | `CrestApps.OrchardCore.Tests.Tickets.TicketPortalControllerTests.AGuestsLink_IsTradedForACookie_AndALinkForAnEarlierRequesterOpensNothing`, `CrestApps.OrchardCore.Tests.Tickets.TicketPortalTests.AGuestsLink_OpensOnlyItsRequest_AndStopsAfterARequesterChangeAMergeOrItsTime` |
| TKT-T1 | Tampering | A reply is threaded into another ticket by copying its subject | Threading uses the signed reference only | `CrestApps.OrchardCore.Tests.Tickets.TicketEmailIntakeTests.Reply_ThreadsByTheSignedReference_NeverByTheSubject` |
| TKT-T2 | Tampering | A subject with line breaks injects a header in outgoing mail | Line breaks are folded | `CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.MessagingSubjectsTests.Clean_FoldsLineBreaksSoASubjectCannotInjectAHeader` |
| TKT-T3 | Tampering | A customer sets agent-only fields from the portal | The portal applies only the fields customers fill in | `CrestApps.OrchardCore.Tests.Tickets.TicketPortalControllerTests.ACustomer_SetsOnlyTheFieldsCustomersFillIn` |
| TKT-T4 | Tampering | Two agents overwrite each other's change in the panel | The panel applies only what the user changed and refuses a value changed meanwhile | `CrestApps.OrchardCore.Tests.Tickets.TicketsControllerTests.ThePanel_AppliesOnlyWhatTheUserChanged_AndRefusesAValueChangedMeanwhile` |
| TKT-T5 | Tampering | An e-mail reusing a message id overwrites another e-mail's files | Files are stored per e-mail | `CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.EmailInboundReceiverTests.ReceiveAsync_AnotherEmailReusingAMessageId_NeverStoresItsFilesOverTheFirstEmailsFiles` |
| TKT-R1 | Repudiation | An agent denies moving a ticket to another desk | The Audit Trail records desk moves with ids and the workflow actor | `CrestApps.OrchardCore.Tests.Tickets.TicketWebhookTests.TheAuditTrail_RecordsADeskMoveWithIdsAndTheWorkflowActor_AndNotOtherChanges` |
| TKT-R2 | Repudiation | Who changed a status or wrote a note is lost | Every change is a timeline entry with its author | `CrestApps.OrchardCore.Tests.Tickets.TicketTimelineAccessTests.WhoeverMayViewTheTicket_ReadsItsRepliesAndNotes_AndNobodyElseReadsAnything` |
| TKT-I1 | Information disclosure | An agent lists tickets of a desk they may not view | Per-desk scopes in SQL; nobody with no scope gets anything | `CrestApps.OrchardCore.Tests.Tickets.TicketAccessTests.ViewScopes_ComeFromThePerDeskPermissions`, `CrestApps.OrchardCore.Tests.Tickets.TicketAccessTests.ATeamScope_SeesItsTeamsTickets_AndItsOwn_ButNotOthers`, `CrestApps.OrchardCore.Tests.Tickets.TicketAccessTests.AScopedQuery_ListsTheDesksByScope_AndAUserWhoMayViewNoneGetsNothing` |
| TKT-I2 | Information disclosure | The API returns a ticket out of scope | Out of scope is not found, also for replies | `CrestApps.OrchardCore.Tests.Tickets.TicketApiTests.ATicketOutOfScope_IsNotFound_AndATicketIsFoundByNumber`, `CrestApps.OrchardCore.Tests.Tickets.TicketApiTests.ACallerWithoutScope_CantList_AndAListPassesTheFilters`, `CrestApps.OrchardCore.Tests.Tickets.TicketApiTests.AnUnknownStatus_IsRefused_InsteadOfListingEveryTicket` |
| TKT-I3 | Information disclosure | A requester reads internal notes or another person's requests | Requesters read only public entries of their own ticket; the portal lists only their requests (or the account's when shared), never internal desks | `CrestApps.OrchardCore.Tests.Tickets.TicketTimelineAccessTests.TheRequester_ReadsOnlyThePublicEntriesOfTheirOwnTicket`, `CrestApps.OrchardCore.Tests.Tickets.TicketPortalTests.ARequesterSeesTheirOwnRequests_AndNotAnotherPersons`, `CrestApps.OrchardCore.Tests.Tickets.TicketPortalTests.ATicketOnAnInternalDesk_ShowsOnlyToItsRequester_WhenStaff_NeverThroughTheAccount`, `CrestApps.OrchardCore.Tests.Psa.PsaPortalTests.PortalUser_OwnTicketsOnly_WhenSharingOff` |
| TKT-I4 | Information disclosure | A Cc of another account becomes a participant and reads the ticket | A Cc from another account is not added | `CrestApps.OrchardCore.Tests.Tickets.TicketEmailIntakeTests.CcOtherAccount_NotParticipant` |
| TKT-I5 | Information disclosure | Protected information (passwords a requester shares) is shown widely | Only with the desk permission and the agent's password, until hidden; requesters reach only what they shared | `CrestApps.OrchardCore.Tests.Tickets.TicketsControllerTests.ShowingProtectedInformation_NeedsThePermissionOnTheDesk`, `CrestApps.OrchardCore.Tests.Tickets.TicketsControllerTests.TheRightPassword_ShowsTheValues_ToThatAgentForThatTicket_UntilHidden`, `CrestApps.OrchardCore.Tests.Tickets.TicketProtectedInformationTests.TheRequester_ReachesOnlyWhatTheyShared_NeverWhatAgentsKeepOnTheirTicket` |
| TKT-I6 | Information disclosure | Files of a private or redacted entry are downloadable | A ticket's files follow their entry's visibility | `CrestApps.OrchardCore.Tests.Tickets.TicketFilesTests.ATicketsFiles_FollowTheirEntriesVisibility_AndRedactedEntriesFilesNeverShow`, `CrestApps.OrchardCore.Tests.Attachments.AttachmentTests.ADownload_NeedsTheOwnersPermission_OrAGenuineSignedLink` |
| TKT-I7 | Information disclosure | A ticket data set leaks tickets out of the reader's scope | Every ticket data set applies the same scope; a reader who loses access gets nothing on the next run | `CrestApps.OrchardCore.Tests.Tickets.TicketReportDataSourceTests.EntriesChangesLinksAndBacklog_FollowTheSameScope`, `CrestApps.OrchardCore.Tests.Tickets.TicketReportDataSourceTests.AReaderWhoLosesAccess_GetsNothingOnTheNextRun`, `CrestApps.OrchardCore.Tests.Tickets.TicketReportDataSourceTests.ARedactedEntrysText_IsEmptyInTheEntriesDataSet` |
| TKT-I8 | Information disclosure | An anonymous visitor views a ticket through Orchard Core's content routes | Tickets refuse anonymous viewing even with View Content | `CrestApps.OrchardCore.Tests.Tickets.TicketContentAuthorizationTests.AnAnonymousVisitor_CantViewATicket_EvenWithViewContent` |
| TKT-D1 | Denial of service | A sender floods the desk | Per-sender throttle quarantines over the threshold | `CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.InboundSenderThrottleTests.OverThreshold_Quarantined`, `CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.InboundSenderThrottleTests.AnotherSender_IsCountedApart` |
| TKT-D2 | Denial of service | The web form or the portal is flooded | Rate-limit groups; the features depend on Rate Limits | `CrestApps.OrchardCore.Tests.PublicForms.TicketFormRateLimitTests.AVisitor_IsHeldToFiveRequestsInTenMinutes_ByTheFormsRateLimitsGroup`, `CrestApps.OrchardCore.Tests.Tickets.TicketPortalControllerTests.TheFeaturesWithAnonymousPosts_TurnOnRateLimits_SoTheirLimitsAlwaysApply` |
| TKT-D3 | Denial of service | Huge e-mails exhaust the reader | E-mails above the size limit are passed over without download | `CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.ImapEmailMailboxReaderTests.ReceiveBatchAsync_AnEmailAboveTheSizeLimit_IsPassedOverWithoutBeingDownloaded` |
| TKT-D4 | Denial of service | A redelivered e-mail or notification makes duplicates | Duplicates are detected and not dispatched again | `CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.EmailInboundReceiverTests.ReceiveAsync_ARedeliveredEmail_IsReportedAsADuplicateAndNotDispatchedAgain`, `CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.GmailInboundSourceTests.DuplicateNotification_OnceOnly` |
| TKT-E1 | Elevation of privilege | An agent with reply rights sets a status, assigns or moves desks | Each needs its own permission on the desk | `CrestApps.OrchardCore.Tests.Tickets.TicketsControllerTests.AReplyThatSetsAStatus_NeedsTheEditPermission_AndTheDraftStaysANote`, `CrestApps.OrchardCore.Tests.Tickets.TicketsControllerTests.ADeskMove_NeedsTheEditPermissionOnTheNewDesk`, `CrestApps.OrchardCore.Tests.Tickets.TicketApiTests.AssigningNeedsTheAssignPermission`, `CrestApps.OrchardCore.Tests.Tickets.TicketApiTests.ANoteNeedsTheNotePermission_AndNeverChangesTheStatus` |
| TKT-E2 | Elevation of privilege | An AI tool acts beyond the user's rights | Accepted by design ([#1590](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1590)): the ticket tools and the AI suggestion tools check no permission and read every ticket; who may use them is decided by the AI profile or agent. The suggestion tools still need someone signed in, and accepting a suggestion on its page checks the user | `CrestApps.OrchardCore.Tests.Tickets.TicketPersonalDataAndAIToolTests.TheTools_RunForAnAnonymousCaller_AndForASignedInUserWithoutPermissions` |
| TKT-E3 | Elevation of privilege | An imported desk grants its permission to another tenant's desk of the same id | A desk permission follows its name | `CrestApps.OrchardCore.Tests.Tickets.TicketSettingsValidationTests.ADesksPermission_FollowsItsName_EvenWhenAnotherTenantHasADeskWithTheSameId` |

## Gaps and follow-ups

- None open in this context beyond the shared ones. Audit Trail events other than desk moves (status changes, merges) are on the timeline, not the Audit Trail; the timeline is the record history for tickets by design (plan 16.3).
