# Inventory: main since v2.1.5

Generated from the source of `v2.1.5` (`34dd7a89c3`) and of `c194aa8ea1` by `CrestApps.OrchardCore.Verification inventory`. Don't edit it by hand.

A row says what a module declares and which kinds of test name it. A test that names a module doesn't prove it, so the last column says what is missing.

| Measure | Count |
| --- | --- |
| Modules and themes: new | 124 |
| Modules and themes: changed | 49 |
| Modules and themes: same | 0 |
| Modules and themes: gone | 1 |
| Features | 370 |
| Migration classes | 317 |
| Migration steps only an existing site runs | 29 |
| Recipe steps | 164 |
| Permissions | 460 |
| Modules no test on a site names | 56 |

## What the older side has and the newer one doesn't

- Features: `CrestApps.OrchardCore.DialPad`, `CrestApps.OrchardCore.Telephony.Admin`
- Migration classes: none
- Recipe steps: none
- Permissions: none

## Modules

| Module | State | Features | Migration classes | Steps for an existing site | Recipe steps | Permissions | Public types | Named by tests | Not proven |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| AI | Changed | 9 (+4, -0) | 30 (+11, -0) | 5 | 8 (+1, -0) | 43 (+17, -0) | 671 (+534, -11) | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| AI.A2A | Changed | 2 | 1 | 0 | 1 | 3 (+1, -0) | 25 (+12, -0) | Browser, Unit | Named by tests on a site; the module check has not run |
| AI.Agent | Changed | 1 | 0 | 0 | 0 | 27 (+22, -1) | 294 (+227, -0) | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| AI.Chat | Changed | 4 (+1, -0) | 3 (+1, -0) | 0 | 0 | 1 (+0, -1) | 117 (+55, -34) | Browser, Activation, Unit | Named by tests on a site; the module check has not run |
| AI.Chat.Claude | Changed | 1 | 0 | 0 | 0 | 1 | 8 (+2, -0) | Unit | No test on a site names it |
| AI.Chat.Copilot | Changed | 1 | 0 | 0 | 0 | 1 | 10 (+2, -0) | Unit | No test on a site names it |
| AI.Chat.Interactions | Changed | 2 (+1, -0) | 5 (+2, -0) | 0 | 0 | 0 | 65 (+38, -1) | Activation, Unit | Named by tests on a site; the module check has not run |
| AI.DataSources | Changed | 1 | 2 | 0 | 1 | 0 | 34 (+11, -0) | Integration, Unit | Named by tests on a site; the module check has not run |
| AI.DataSources.AzureAI | Changed | 1 | 0 | 0 | 0 | 0 | 2 | Unit | No test on a site names it |
| AI.DataSources.Elasticsearch | Changed | 1 | 0 | 0 | 0 | 0 | 4 (+2, -0) | Unit | No test on a site names it |
| AI.DataSources.PostgreSQL | Changed | 1 | 0 | 0 | 0 | 0 | 4 (+2, -0) | Unit | No test on a site names it |
| AI.Documents | Changed | 4 | 3 | 0 | 0 | 0 | 30 (+9, -1) | Unit | No test on a site names it |
| AI.Documents.Azure | Changed | 1 | 0 | 0 | 0 | 0 | 1 (+0, -2) | None | No test names it |
| AI.Documents.AzureAI | Changed | 1 | 0 | 0 | 0 | 0 | 4 | Unit | No test on a site names it |
| AI.Documents.Elasticsearch | Changed | 1 | 0 | 0 | 0 | 0 | 4 | None | No test names it |
| AI.Documents.OpenXml | Changed | 1 | 0 | 0 | 0 | 0 | 1 | Unit | No test on a site names it |
| AI.Documents.Pdf | Changed | 1 | 0 | 0 | 0 | 0 | 1 | Unit | No test on a site names it |
| AI.FileSources | New | 1 | 1 | 0 | 1 | 1 | 18 | Activation, Unit | Named by tests on a site; the module check has not run |
| AI.FileSources.Ftp | New | 1 | 0 | 0 | 0 | 0 | 2 | Unit | No test on a site names it |
| AI.FileSources.Sftp | New | 1 | 0 | 0 | 0 | 0 | 2 | Unit | No test on a site names it |
| AI.Mcp | Changed | 3 | 3 (+1, -0) | 0 | 4 (+1, -0) | 2 | 73 (+26, -0) | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| AI.Mcp.Resources.Ftp | Changed | 1 | 0 | 0 | 0 | 0 | 3 (+0, -3) | Browser, Unit | Named by tests on a site; the module check has not run |
| AI.Mcp.Resources.Sftp | Changed | 1 | 0 | 0 | 0 | 0 | 3 (+0, -3) | Browser, Unit | Named by tests on a site; the module check has not run |
| AI.Memory | Changed | 1 | 2 | 0 | 0 | 0 | 19 (+2, -2) | Unit | No test on a site names it |
| AI.Memory.AzureAI | Changed | 1 | 0 | 0 | 0 | 0 | 4 | Unit | No test on a site names it |
| AI.Memory.Elasticsearch | Changed | 1 | 0 | 0 | 0 | 0 | 4 | Activation | Named by tests on a site; the module check has not run |
| AI.Prompting | Changed | 1 | 0 | 0 | 0 | 0 | 8 (+0, -4) | Unit | No test on a site names it |
| AI.WebCrawlers | New | 1 | 1 | 0 | 1 | 1 | 15 | Activation, Unit | Named by tests on a site; the module check has not run |
| AI.WebMcp | New | 1 | 1 | 0 | 0 | 2 | 22 | Browser, Unit | Named by tests on a site; the module check has not run |
| Accounts | New | 5 | 6 | 0 | 1 | 2 | 99 | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| Accounts.B2B | New | 1 | 1 | 0 | 1 | 1 | 71 | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| Addresses | New | 3 | 3 | 0 | 0 | 1 | 64 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| AgenticCommerce | New | 10 | 1 | 0 | 1 | 3 | 260 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| Agreements | New | 1 | 1 | 0 | 3 | 6 | 235 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| Agreements.Invoicing | New | 1 | 1 | 0 | 0 | 1 | 48 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| Approvals | New | 1 | 1 | 0 | 2 | 3 | 98 | Browser, Activation, Unit | Named by tests on a site; the module check has not run |
| Assets | New | 2 | 1 | 0 | 1 | 2 | 62 | Integration, Unit | Named by tests on a site; the module check has not run |
| Asterisk | New | 1 | 3 | 0 | 1 | 0 | 38 | Activation, Unit | Named by tests on a site; the module check has not run |
| Attachments | New | 1 | 1 | 0 | 0 | 0 | 23 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| AzureAIInference | Changed | 1 | 0 | 0 | 0 | 0 | 5 | Unit | No test on a site names it |
| Banking | New | 6 | 6 | 0 | 6 | 15 | 443 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| Bookings | New | 1 | 1 | 0 | 1 | 1 | 123 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| BusinessDocuments | New | 2 | 1 | 0 | 1 | 2 | 47 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| BusinessHours | New | 1 | 0 | 0 | 1 | 1 | 36 | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| Calendars | New | 9 | 3 | 0 | 1 | 8 | 253 | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| Cartesia | New | 1 | 0 | 0 | 0 | 0 | 2 | Unit | No test on a site names it |
| Carts | New | 3 | 2 | 0 | 0 | 1 | 71 | Integration, Unit | Named by tests on a site; the module check has not run |
| Checkout | New | 4 | 4 | 0 | 1 | 4 | 348 | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| Checkout.BankDebits | New | 1 | 0 | 0 | 0 | 0 | 15 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| Checkout.MailingLists | New | 1 | 0 | 0 | 0 | 0 | 9 | Unit | No test on a site names it |
| Classifieds | New | 1 | 1 | 0 | 0 | 2 | 28 | Integration, Unit | Named by tests on a site; the module check has not run |
| Commerce | New | 2 | 0 | 0 | 0 | 7 | 43 | Integration, Unit | Named by tests on a site; the module check has not run |
| Commerce.StoreProfile | New | 1 | 0 | 0 | 0 | 1 | 7 | Integration, Unit | Named by tests on a site; the module check has not run |
| Commerce.Webhooks | New | 1 | 0 | 0 | 0 | 0 | 0 | Integration, Unit | Named by tests on a site; the module check has not run |
| Consent | New | 1 | 1 | 0 | 1 | 0 | 39 | Unit | No test on a site names it |
| ContactCenter | New | 19 | 36 | 0 | 9 | 22 | 1378 | Browser, Activation, Distributed, Unit | Named by tests on a site; the module check has not run |
| ContentAccessControl | Changed | 1 | 1 (+1, -0) | 0 | 0 | 0 | 25 (+20, -0) | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| ContentFields | Changed | 3 (+2, -0) | 1 (+1, -0) | 0 | 0 | 0 | 40 (+30, -0) | Unit | No test on a site names it |
| ContentTransfer | Changed | 1 | 1 | 0 | 0 | 6 | 153 (+26, -0) | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| ContentTransfer.Azure | New | 1 | 0 | 0 | 0 | 0 | 1 | None | No test names it |
| ContentTransfer.OpenXml | Changed | 1 | 0 | 0 | 0 | 0 | 2 | Unit | No test on a site names it |
| CrestAppsTheme | New | 1 | 0 | 0 | 0 | 0 | 1 | Browser, Integration | Named by tests on a site; the module check has not run |
| Customers | New | 6 | 5 | 0 | 4 | 3 | 208 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| DataConnectors | New | 4 | 1 | 0 | 2 | 5 | 118 | Browser, Unit | Named by tests on a site; the module check has not run |
| DataConnectors.SqlServer | New | 1 | 0 | 0 | 0 | 0 | 6 | Browser, Unit | Named by tests on a site; the module check has not run |
| DialPad | Gone | 1 | 0 | 0 | 0 | 0 | 10 | Unit | - |
| Dispatch | New | 3 | 2 | 0 | 0 | 3 | 176 | Unit | No test on a site names it |
| DncRegistry | Changed | 4 | 1 | 1 | 1 (+1, -0) | 1 | 54 (+10, -0) | Browser, Activation, Unit | Named by tests on a site; the module check has not run |
| DncRegistry.Azure | Changed | 1 | 0 | 0 | 0 | 0 | 1 (+0, -2) | None | No test names it |
| Downloads | New | 1 | 2 | 0 | 1 | 1 | 42 | Unit | No test on a site names it |
| ElevenLabs | New | 1 | 0 | 0 | 0 | 0 | 2 | Unit | No test on a site names it |
| EmailOutbox | New | 1 | 0 | 0 | 0 | 0 | 1 | Activation | Named by tests on a site; the module check has not run |
| ExchangeRates | New | 1 | 1 | 0 | 1 | 1 | 31 | Unit | No test on a site names it |
| FollowUps | New | 1 | 1 | 0 | 0 | 3 | 82 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| Fulfillment | New | 1 | 1 | 0 | 0 | 1 | 46 | Unit | No test on a site names it |
| Fundraising | New | 1 | 1 | 0 | 0 | 1 | 25 | Unit | No test on a site names it |
| Geo | New | 1 | 1 | 0 | 1 | 2 | 66 | Activation, Unit | Named by tests on a site; the module check has not run |
| Geo.AzureMaps | New | 1 | 0 | 0 | 0 | 0 | 6 | Unit | No test on a site names it |
| Geo.GoogleMaps | New | 1 | 0 | 0 | 0 | 0 | 6 | Unit | No test on a site names it |
| Geo.Osrm | New | 1 | 0 | 0 | 0 | 0 | 7 | Unit | No test on a site names it |
| Inventory | New | 4 | 4 | 0 | 2 | 2 | 152 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| Invoicing | New | 6 | 6 | 0 | 6 | 11 | 425 | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| KnowledgeBase | New | 1 | 1 | 0 | 1 | 1 | 35 | Activation, Unit | Named by tests on a site; the module check has not run |
| Learning | New | 5 | 3 | 0 | 1 | 8 | 294 | Integration, Unit | Named by tests on a site; the module check has not run |
| Learning.AI | New | 2 | 1 | 0 | 0 | 2 | 49 | Integration, Unit | Named by tests on a site; the module check has not run |
| Learning.Assessments | New | 3 | 1 | 0 | 1 | 3 | 66 | Integration, Unit | Named by tests on a site; the module check has not run |
| Learning.Certifications | New | 2 | 2 | 0 | 2 | 2 | 137 | Integration, Unit | Named by tests on a site; the module check has not run |
| Learning.Classes | New | 1 | 1 | 0 | 0 | 1 | 33 | Integration, Unit | Named by tests on a site; the module check has not run |
| Learning.Commerce | New | 1 | 2 | 0 | 0 | 0 | 57 | Integration, Unit | Named by tests on a site; the module check has not run |
| Learning.Coursework | New | 1 | 1 | 0 | 1 | 0 | 66 | Integration, Unit | Named by tests on a site; the module check has not run |
| Learning.Credentials | New | 1 | 1 | 0 | 1 | 3 | 93 | Integration, Unit | Named by tests on a site; the module check has not run |
| Learning.Lti | New | 1 | 1 | 0 | 1 | 1 | 90 | Integration, Unit | Named by tests on a site; the module check has not run |
| Learning.Packages | New | 2 | 2 | 0 | 1 | 2 | 110 | Integration, Unit | Named by tests on a site; the module check has not run |
| Learning.Programs | New | 3 | 1 | 0 | 1 | 3 | 115 | Integration, Unit | Named by tests on a site; the module check has not run |
| Learning.Surveys | New | 1 | 1 | 0 | 0 | 0 | 16 | Integration, Unit | Named by tests on a site; the module check has not run |
| Learning.Xapi | New | 1 | 1 | 0 | 1 | 4 | 84 | Integration, Unit | Named by tests on a site; the module check has not run |
| MailingLists | New | 2 | 2 | 0 | 2 | 4 | 146 | Browser, Activation, Unit | Named by tests on a site; the module check has not run |
| MailingLists.Mailchimp | New | 1 | 0 | 0 | 0 | 0 | 37 | Browser, Unit | Named by tests on a site; the module check has not run |
| Marketing | New | 1 | 2 | 0 | 2 | 1 | 51 | Browser, Unit | Named by tests on a site; the module check has not run |
| Marketplace | New | 2 | 1 | 0 | 1 | 1 | 55 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| Markets | New | 1 | 1 | 0 | 1 | 1 | 24 | Integration, Unit | Named by tests on a site; the module check has not run |
| Memberships | New | 1 | 1 | 0 | 1 | 2 | 49 | Browser, Unit | Named by tests on a site; the module check has not run |
| NLWeb | New | 1 | 0 | 0 | 0 | 2 | 60 | Unit | No test on a site names it |
| Ollama | Changed | 1 | 0 | 0 | 0 | 0 | 1 | Unit | No test on a site names it |
| Omnichannel | Changed | 2 | 2 | 5 | 0 | 20 (+6, -0) | 237 (+142, -0) | Activation, Unit | Named by tests on a site; the module check has not run |
| Omnichannel.Email | New | 1 | 0 | 0 | 0 | 0 | 4 | Activation, Unit | Named by tests on a site; the module check has not run |
| Omnichannel.EventGrid | Changed | 1 | 0 | 0 | 0 | 0 | 10 (+7, -0) | Unit | No test on a site names it |
| Omnichannel.Managements | Changed | 4 (+2, -0) | 13 (+9, -0) | 15 | 8 (+3, -0) | 1 | 232 (+140, -2) | Integration, Activation, Distributed, Unit | Named by tests on a site; the module check has not run |
| Omnichannel.Messaging | New | 2 | 4 | 0 | 3 | 8 | 251 | Activation, Unit | Named by tests on a site; the module check has not run |
| Omnichannel.Messaging.Azure | New | 1 | 0 | 0 | 0 | 0 | 1 | None | No test names it |
| Omnichannel.Messaging.Email | New | 1 | 2 | 0 | 1 | 0 | 129 | Activation, Unit | Named by tests on a site; the module check has not run |
| Omnichannel.Messaging.Sms | New | 1 | 0 | 0 | 0 | 0 | 25 | Activation, Unit | Named by tests on a site; the module check has not run |
| Omnichannel.Sms | Changed | 1 | 1 | 0 | 0 | 0 | 10 (+6, -0) | Activation, Unit | Named by tests on a site; the module check has not run |
| Omnichannel.Voice | New | 1 | 0 | 0 | 0 | 0 | 69 | Activation, Unit | Named by tests on a site; the module check has not run |
| OpenAI | Changed | 1 | 0 | 0 | 0 | 0 | 4 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| OpenAI.Azure | Changed | 1 | 3 | 0 | 0 | 0 | 6 | Unit | No test on a site names it |
| OrTools | New | 2 | 0 | 0 | 0 | 0 | 8 | Unit | No test on a site names it |
| Orders | New | 4 | 6 | 0 | 0 | 3 | 331 | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| Outreach | New | 1 | 1 | 0 | 0 | 0 | 41 | Unit | No test on a site names it |
| PayLater | New | 1 | 0 | 0 | 0 | 0 | 28 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| PaymentAuthorizations | New | 1 | 1 | 0 | 1 | 3 | 79 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| Payroll | New | 8 | 7 | 0 | 9 | 17 | 515 | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| PhoneNumbers | Changed | 1 | 0 | 0 | 0 | 3 | 33 (+2, -0) | Unit | No test on a site names it |
| PhoneNumbers.Verifications | Changed | 4 | 1 | 0 | 0 | 0 | 50 (+18, -1) | Unit | No test on a site names it |
| Plaid | New | 2 | 1 | 0 | 0 | 1 | 67 | Browser, Unit | Named by tests on a site; the module check has not run |
| PointOfSale | New | 2 | 1 | 0 | 2 | 3 | 98 | Integration, Unit | Named by tests on a site; the module check has not run |
| Products | New | 8 | 6 | 0 | 1 | 2 | 300 | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| Products.AzureAI | New | 1 | 0 | 0 | 0 | 0 | 5 | Unit | No test on a site names it |
| Products.Elasticsearch | New | 1 | 0 | 0 | 0 | 0 | 3 | Unit | No test on a site names it |
| Products.Lucene | New | 1 | 0 | 0 | 0 | 0 | 3 | Unit | No test on a site names it |
| Proposals | New | 1 | 1 | 0 | 0 | 1 | 42 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| ProtectedFiles.Azure | New | 1 | 0 | 0 | 0 | 0 | 1 | Unit | No test on a site names it |
| Receipts | New | 1 | 1 | 0 | 0 | 1 | 19 | Unit | No test on a site names it |
| Recipes | Changed | 1 | 0 | 0 | 0 | 0 | 750 (+237, -30) | Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| Reports | Changed | 3 (+2, -0) | 6 (+6, -0) | 0 | 1 (+1, -0) | 6 (+6, -0) | 339 (+305, -0) | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| Reports.OpenXml | Changed | 1 | 0 | 0 | 0 | 0 | 2 | Unit | No test on a site names it |
| Reports.Pdf | New | 1 | 0 | 0 | 0 | 0 | 2 | Unit | No test on a site names it |
| Resources | Changed | 1 | 0 | 0 | 0 | 0 | 12 (+9, -0) | Browser, Unit | Named by tests on a site; the module check has not run |
| Reviews | New | 1 | 2 | 0 | 0 | 2 | 41 | Integration, Unit | Named by tests on a site; the module check has not run |
| Roles | Changed | 1 | 1 | 0 | 0 | 0 | 13 (+5, -0) | Unit | No test on a site names it |
| Scheduling | New | 3 | 1 | 0 | 1 | 3 | 134 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| Seo | New | 1 | 3 | 0 | 0 | 3 | 108 | Activation, Unit | Named by tests on a site; the module check has not run |
| ServiceLevels | New | 1 | 1 | 0 | 1 | 1 | 51 | Activation, Unit | Named by tests on a site; the module check has not run |
| Shipping | New | 3 | 2 | 0 | 1 | 3 | 159 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| SignalR | Changed | 3 (+1, -0) | 0 | 0 | 0 | 0 | 5 (+2, -4) | Unit | No test on a site names it |
| Signatures | New | 1 | 1 | 0 | 0 | 2 | 74 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| SiteResources | New | 1 | 0 | 0 | 1 | 1 | 25 | Unit | No test on a site names it |
| Skills | New | 2 | 2 | 0 | 1 | 4 | 139 | Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| Staff | New | 4 | 1 | 0 | 1 | 6 | 134 | Browser, Activation, Unit | Named by tests on a site; the module check has not run |
| Stripe | New | 1 | 2 | 0 | 1 | 3 | 119 | Integration, Unit | Named by tests on a site; the module check has not run |
| Subscriptions | New | 3 | 8 | 0 | 0 | 4 | 282 | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| Surveys | New | 5 | 8 | 0 | 6 | 20 | 774 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| Surveys.AI | New | 1 | 0 | 0 | 0 | 0 | 29 | Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| Taxation | New | 9 | 7 | 0 | 11 | 6 | 363 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| Teams | New | 1 | 1 | 0 | 1 | 1 | 51 | Browser, Activation, Unit | Named by tests on a site; the module check has not run |
| Telephony | Changed | 4 (+2, -1) | 5 (+4, -0) | 3 | 1 (+1, -0) | 3 (+1, -0) | 235 (+123, -4) | Browser, Activation, Distributed, Unit | Named by tests on a site; the module check has not run |
| Telephony.Azure | New | 1 | 0 | 0 | 0 | 0 | 1 | Activation | Named by tests on a site; the module check has not run |
| Telnyx | New | 3 | 2 | 0 | 2 | 0 | 153 | Activation, Unit | Named by tests on a site; the module check has not run |
| TenantHierarchy | New | 3 | 2 | 0 | 2 | 9 | 179 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| Theming | New | 1 | 1 | 0 | 1 | 1 | 25 | Browser, Unit | Named by tests on a site; the module check has not run |
| Tickets | New | 5 | 4 | 0 | 5 | 15 | 364 | Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| Tickets.ContactCenter | New | 1 | 0 | 0 | 0 | 0 | 7 | Unit | No test on a site names it |
| TimeTracker | New | 1 | 1 | 0 | 1 | 6 | 66 | Browser, Activation, Unit | Named by tests on a site; the module check has not run |
| TimeZones | Changed | 1 | 1 | 0 | 1 | 1 | 16 (+1, -0) | Unit | No test on a site names it |
| Timeline | New | 1 | 1 | 0 | 1 | 1 | 57 | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| Transactions | New | 4 | 2 | 0 | 2 | 5 | 260 | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| Users | Changed | 8 (+5, -0) | 2 (+1, -0) | 0 | 3 (+2, -0) | 6 (+4, -0) | 202 (+153, -2) | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| Waivers | New | 2 | 1 | 0 | 2 | 4 | 58 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
| WebSockets | New | 1 | 0 | 0 | 0 | 0 | 7 | Activation, Distributed, Unit | Named by tests on a site; the module check has not run |
| Webhooks | New | 2 | 2 | 0 | 1 | 1 | 99 | Browser, Activation, Distributed, Unit | Named by tests on a site; the module check has not run |
| Wizard | New | 1 | 2 | 0 | 0 | 2 | 78 | Unit | No test on a site names it |
| WorkOrders | New | 2 | 2 | 0 | 1 | 3 | 126 | Activation, Unit | Named by tests on a site; the module check has not run |
| Workforce | New | 7 | 7 | 0 | 5 | 29 | 505 | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| Workforce.ContactCenter | New | 6 | 4 | 0 | 2 | 0 | 174 | Unit | No test on a site names it |
