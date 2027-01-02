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
| Migration classes | 318 |
| Migration classes added to projects that both sides have | 38 |
| Migration steps only an existing site runs | 29 |
| Recipe steps | 164 |
| Permissions, by name | 451 |
| Projects of no module that changed or are new | 23 |
| Modules no test on a site names | 55 |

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
| Attachments | New | 1 | 1 | 0 | 0 | 0 | 24 | Browser, Integration, Unit | Named by tests on a site; the module check has not run |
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
| Reports | Changed | 3 (+2, -0) | 6 (+6, -0) | 0 | 1 (+1, -0) | 6 (+6, -0) | 340 (+306, -0) | Browser, Integration, Activation, Unit | Named by tests on a site; the module check has not run |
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
| Workforce.ContactCenter | New | 6 | 4 | 0 | 2 | 0 | 174 | Activation, Unit | Named by tests on a site; the module check has not run |

## Projects that belong to no module

Shared libraries and hosts. A change in a shared library reaches every module that uses it.

| Module | State | Features | Migration classes | Steps for an existing site | Recipe steps | Permissions | Public types | Named by tests | Not proven |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| CrestApps.Aspire.AppHost | Changed | 0 | 0 | 0 | 0 | 0 | 0 | Activation, Unit | Named by tests on a site; the module check has not run |
| AI.FileTransfer.Core | New | 0 | 0 | 0 | 0 | 0 | 12 | Unit | No test on a site names it |
| Abstractions | Changed | 0 | 0 | 0 | 0 | 0 | 159 (+154, -1) | Unit | No test on a site names it |
| Ach.Abstractions | New | 0 | 0 | 0 | 0 | 0 | 43 | Unit | No test on a site names it |
| Ach.Core | New | 0 | 0 | 0 | 0 | 0 | 6 | Unit | No test on a site names it |
| Asterisk.Web | New | 0 | 0 | 0 | 0 | 0 | 19 | Unit | No test on a site names it |
| Cms.Web | Changed | 0 | 0 | 0 | 0 | 0 | 0 | Activation, Unit | Named by tests on a site; the module check has not run |
| Commerce.Api.Core | New | 0 | 0 | 0 | 0 | 0 | 5 | Unit | No test on a site names it |
| Core | Changed | 0 | 1 (+1, -0) | 0 | 0 | 3 (+3, -0) | 143 (+121, -0) | Integration, Activation, Unit | Named by tests on a site; the module check has not run |
| FileStorage.Abstractions | New | 0 | 0 | 0 | 0 | 0 | 5 | Unit | No test on a site names it |
| FileStorage.Core | New | 0 | 0 | 0 | 0 | 0 | 11 | Unit | No test on a site names it |
| Omnichannel.Automation.Core | New | 0 | 0 | 0 | 0 | 0 | 11 | Unit | No test on a site names it |
| Parties.Abstractions | New | 0 | 0 | 0 | 0 | 0 | 21 | Unit | No test on a site names it |
| Payments.Abstractions | New | 0 | 0 | 0 | 0 | 0 | 29 | Unit | No test on a site names it |
| Pdf.Abstractions | New | 0 | 0 | 0 | 0 | 0 | 12 | None | No test names it |
| Pdf.Core | New | 0 | 0 | 0 | 0 | 0 | 11 | Unit | No test on a site names it |
| PersonalData.Abstractions | New | 0 | 0 | 0 | 0 | 0 | 9 | None | No test names it |
| PersonalData.Core | New | 0 | 0 | 0 | 0 | 0 | 2 | Unit | No test on a site names it |
| Samples.A2AClient | Changed | 0 | 0 | 0 | 0 | 0 | 3 | Unit | No test on a site names it |
| Samples.McpClient | Changed | 0 | 0 | 0 | 0 | 0 | 6 | Unit | No test on a site names it |
| SigningKeys.Abstractions | New | 0 | 0 | 0 | 0 | 0 | 8 | None | No test names it |
| SigningKeys.Core | New | 0 | 0 | 0 | 0 | 0 | 7 | Integration, Unit | Named by tests on a site; the module check has not run |
| YesSql.Core | Changed | 0 | 0 | 0 | 0 | 0 | 53 (+50, -0) | Integration, Activation, Unit | Named by tests on a site; the module check has not run |

## Features

| Feature | Module | State |
| --- | --- | --- |
| `CrestApps.OrchardCore.AI` | AI | Same |
| `CrestApps.OrchardCore.AI.A2A` | AI.A2A | Same |
| `CrestApps.OrchardCore.AI.A2A.Host` | AI.A2A | Same |
| `CrestApps.OrchardCore.AI.Agent` | AI.Agent | Same |
| `CrestApps.OrchardCore.AI.Chat` | AI.Chat | Same |
| `CrestApps.OrchardCore.AI.Chat.AdminWidget` | AI.Chat | Same |
| `CrestApps.OrchardCore.AI.Chat.Analytics` | AI.Chat | Same |
| `CrestApps.OrchardCore.AI.Chat.Api` | AI | Same |
| `CrestApps.OrchardCore.AI.Chat.Claude` | AI.Chat.Claude | Same |
| `CrestApps.OrchardCore.AI.Chat.Copilot` | AI.Chat.Copilot | Same |
| `CrestApps.OrchardCore.AI.Chat.Core` | AI | Same |
| `CrestApps.OrchardCore.AI.Chat.Interactions` | AI.Chat.Interactions | Same |
| `CrestApps.OrchardCore.AI.Chat.Interactions.ProfileBuilder` | AI.Chat.Interactions | New |
| `CrestApps.OrchardCore.AI.ConnectionManagement` | AI | Same |
| `CrestApps.OrchardCore.AI.CustomLlm` | AI | New |
| `CrestApps.OrchardCore.AI.DataSources` | AI.DataSources | Same |
| `CrestApps.OrchardCore.AI.DataSources.AzureAI` | AI.DataSources.AzureAI | Same |
| `CrestApps.OrchardCore.AI.DataSources.Elasticsearch` | AI.DataSources.Elasticsearch | Same |
| `CrestApps.OrchardCore.AI.DataSources.PostgreSQL` | AI.DataSources.PostgreSQL | Same |
| `CrestApps.OrchardCore.AI.Documents` | AI.Documents | Same |
| `CrestApps.OrchardCore.AI.Documents.Azure` | AI.Documents.Azure | Same |
| `CrestApps.OrchardCore.AI.Documents.AzureAI` | AI.Documents.AzureAI | Same |
| `CrestApps.OrchardCore.AI.Documents.ChatInteractions` | AI.Documents | Same |
| `CrestApps.OrchardCore.AI.Documents.ChatSessions` | AI.Documents | Same |
| `CrestApps.OrchardCore.AI.Documents.Elasticsearch` | AI.Documents.Elasticsearch | Same |
| `CrestApps.OrchardCore.AI.Documents.OpenXml` | AI.Documents.OpenXml | Same |
| `CrestApps.OrchardCore.AI.Documents.Pdf` | AI.Documents.Pdf | Same |
| `CrestApps.OrchardCore.AI.Documents.Profiles` | AI.Documents | Same |
| `CrestApps.OrchardCore.AI.FileSources` | AI.FileSources | New |
| `CrestApps.OrchardCore.AI.FileSources.Ftp` | AI.FileSources.Ftp | New |
| `CrestApps.OrchardCore.AI.FileSources.Sftp` | AI.FileSources.Sftp | New |
| `CrestApps.OrchardCore.AI.Mcp` | AI.Mcp | Same |
| `CrestApps.OrchardCore.AI.Mcp.Resources.Ftp` | AI.Mcp.Resources.Ftp | Same |
| `CrestApps.OrchardCore.AI.Mcp.Resources.Sftp` | AI.Mcp.Resources.Sftp | Same |
| `CrestApps.OrchardCore.AI.Mcp.Server` | AI.Mcp | Same |
| `CrestApps.OrchardCore.AI.Mcp.Stdio` | AI.Mcp | Same |
| `CrestApps.OrchardCore.AI.Memory.AzureAI` | AI.Memory.AzureAI | Same |
| `CrestApps.OrchardCore.AI.Memory.Elasticsearch` | AI.Memory.Elasticsearch | Same |
| `CrestApps.OrchardCore.AI.Personas` | AI | New |
| `CrestApps.OrchardCore.AI.Prompting` | AI.Prompting | Same |
| `CrestApps.OrchardCore.AI.Quality` | AI | New |
| `CrestApps.OrchardCore.AI.ToolInstances` | AI | Same |
| `CrestApps.OrchardCore.AI.UsageAnalytics` | AI.Chat | New |
| `CrestApps.OrchardCore.AI.WebCrawlers` | AI.WebCrawlers | New |
| `CrestApps.OrchardCore.AI.WebMcp` | AI.WebMcp | New |
| `CrestApps.OrchardCore.AI.Webhooks` | AI | New |
| `CrestApps.OrchardCore.Accounts` | Accounts | New |
| `CrestApps.OrchardCore.Accounts.B2B` | Accounts.B2B | New |
| `CrestApps.OrchardCore.Accounts.EmailDomains` | Accounts | New |
| `CrestApps.OrchardCore.Accounts.Locations` | Accounts | New |
| `CrestApps.OrchardCore.Accounts.Members` | Accounts | New |
| `CrestApps.OrchardCore.Accounts.Team` | Accounts | New |
| `CrestApps.OrchardCore.Addresses` | Addresses | New |
| `CrestApps.OrchardCore.Addresses.Countries` | Addresses | New |
| `CrestApps.OrchardCore.Addresses.GooglePlaces` | Addresses | New |
| `CrestApps.OrchardCore.AgenticCommerce` | AgenticCommerce | New |
| `CrestApps.OrchardCore.AgenticCommerce.Acp` | AgenticCommerce | New |
| `CrestApps.OrchardCore.AgenticCommerce.Acp.Mcp` | AgenticCommerce | New |
| `CrestApps.OrchardCore.AgenticCommerce.Ap2` | AgenticCommerce | New |
| `CrestApps.OrchardCore.AgenticCommerce.Feeds` | AgenticCommerce | New |
| `CrestApps.OrchardCore.AgenticCommerce.Ucp` | AgenticCommerce | New |
| `CrestApps.OrchardCore.AgenticCommerce.Ucp.A2a` | AgenticCommerce | New |
| `CrestApps.OrchardCore.AgenticCommerce.Ucp.Catalog` | AgenticCommerce | New |
| `CrestApps.OrchardCore.AgenticCommerce.Ucp.IdentityLinking` | AgenticCommerce | New |
| `CrestApps.OrchardCore.AgenticCommerce.Ucp.Mcp` | AgenticCommerce | New |
| `CrestApps.OrchardCore.Agreements` | Agreements | New |
| `CrestApps.OrchardCore.Agreements.Invoicing` | Agreements.Invoicing | New |
| `CrestApps.OrchardCore.Approvals` | Approvals | New |
| `CrestApps.OrchardCore.Assets` | Assets | New |
| `CrestApps.OrchardCore.Assets.Fleet` | Assets | New |
| `CrestApps.OrchardCore.Asterisk` | Asterisk | New |
| `CrestApps.OrchardCore.Attachments` | Attachments | New |
| `CrestApps.OrchardCore.AzureAIInference` | AzureAIInference | Same |
| `CrestApps.OrchardCore.Banking` | Banking | New |
| `CrestApps.OrchardCore.Banking.AchOrigination` | Banking | New |
| `CrestApps.OrchardCore.Banking.BankDebits` | Banking | New |
| `CrestApps.OrchardCore.Banking.Checks` | Banking | New |
| `CrestApps.OrchardCore.Banking.DirectDeposit` | Banking | New |
| `CrestApps.OrchardCore.Banking.Disbursements` | Banking | New |
| `CrestApps.OrchardCore.Bookings` | Bookings | New |
| `CrestApps.OrchardCore.BusinessDocuments` | BusinessDocuments | New |
| `CrestApps.OrchardCore.BusinessDocuments.Pdf` | BusinessDocuments | New |
| `CrestApps.OrchardCore.BusinessHours` | BusinessHours | New |
| `CrestApps.OrchardCore.Calendars` | Calendars | New |
| `CrestApps.OrchardCore.Calendars.Api` | Calendars | New |
| `CrestApps.OrchardCore.Calendars.External` | Calendars | New |
| `CrestApps.OrchardCore.Calendars.Feeds` | Calendars | New |
| `CrestApps.OrchardCore.Calendars.Invitations` | Calendars | New |
| `CrestApps.OrchardCore.Calendars.Office` | Calendars | New |
| `CrestApps.OrchardCore.Calendars.Reminders` | Calendars | New |
| `CrestApps.OrchardCore.Calendars.Resources` | Calendars | New |
| `CrestApps.OrchardCore.Calendars.Teams` | Calendars | New |
| `CrestApps.OrchardCore.Cartesia` | Cartesia | New |
| `CrestApps.OrchardCore.Carts` | Carts | New |
| `CrestApps.OrchardCore.Carts.Api` | Carts | New |
| `CrestApps.OrchardCore.Carts.Wishlists` | Carts | New |
| `CrestApps.OrchardCore.Checkout` | Checkout | New |
| `CrestApps.OrchardCore.Checkout.Api` | Checkout | New |
| `CrestApps.OrchardCore.Checkout.BankDebits` | Checkout.BankDebits | New |
| `CrestApps.OrchardCore.Checkout.MailingLists` | Checkout.MailingLists | New |
| `CrestApps.OrchardCore.Checkout.RateLimits` | Checkout | New |
| `CrestApps.OrchardCore.Checkout.TestProvider` | Checkout | New |
| `CrestApps.OrchardCore.Classifieds` | Classifieds | New |
| `CrestApps.OrchardCore.Commerce` | Commerce | New |
| `CrestApps.OrchardCore.Commerce.Foundation` | Commerce | New |
| `CrestApps.OrchardCore.Commerce.StoreProfile` | Commerce.StoreProfile | New |
| `CrestApps.OrchardCore.Commerce.Webhooks` | Commerce.Webhooks | New |
| `CrestApps.OrchardCore.Consent` | Consent | New |
| `CrestApps.OrchardCore.ContactCenter` | ContactCenter | New |
| `CrestApps.OrchardCore.ContactCenter.AITools` | ContactCenter | New |
| `CrestApps.OrchardCore.ContactCenter.AgentEntitlements` | ContactCenter | New |
| `CrestApps.OrchardCore.ContactCenter.AgentServices` | ContactCenter | New |
| `CrestApps.OrchardCore.ContactCenter.Agents` | ContactCenter | New |
| `CrestApps.OrchardCore.ContactCenter.BusinessHours` | ContactCenter | New |
| `CrestApps.OrchardCore.ContactCenter.Dialer` | ContactCenter | New |
| `CrestApps.OrchardCore.ContactCenter.Dialer.Paced` | ContactCenter | New |
| `CrestApps.OrchardCore.ContactCenter.EntryPoints` | ContactCenter | New |
| `CrestApps.OrchardCore.ContactCenter.InboundVoice` | ContactCenter | New |
| `CrestApps.OrchardCore.ContactCenter.IntervalStatistics` | ContactCenter | New |
| `CrestApps.OrchardCore.ContactCenter.ProviderInbox` | Webhooks | New |
| `CrestApps.OrchardCore.ContactCenter.Queues` | ContactCenter | New |
| `CrestApps.OrchardCore.ContactCenter.RealTime` | ContactCenter | New |
| `CrestApps.OrchardCore.ContactCenter.Recording` | ContactCenter | New |
| `CrestApps.OrchardCore.ContactCenter.Recording.Core` | ContactCenter | New |
| `CrestApps.OrchardCore.ContactCenter.SecureCapture` | ContactCenter | New |
| `CrestApps.OrchardCore.ContactCenter.Supervision` | ContactCenter | New |
| `CrestApps.OrchardCore.ContactCenter.Voice` | ContactCenter | New |
| `CrestApps.OrchardCore.ContactCenter.Voice.Media` | ContactCenter | New |
| `CrestApps.OrchardCore.ContentAccessControl` | ContentAccessControl | Same |
| `CrestApps.OrchardCore.ContentFields` | ContentFields | Same |
| `CrestApps.OrchardCore.ContentFields.Address` | ContentFields | New |
| `CrestApps.OrchardCore.ContentFields.ConditionalFields` | ContentFields | New |
| `CrestApps.OrchardCore.ContentTransfer` | ContentTransfer | Same |
| `CrestApps.OrchardCore.ContentTransfer.Azure` | ContentTransfer.Azure | New |
| `CrestApps.OrchardCore.ContentTransfer.OpenXml` | ContentTransfer.OpenXml | Same |
| `CrestApps.OrchardCore.CrestAppsTheme` | CrestAppsTheme | New |
| `CrestApps.OrchardCore.Customers` | Customers | New |
| `CrestApps.OrchardCore.Customers.Api` | Customers | New |
| `CrestApps.OrchardCore.Customers.CheckoutDetails` | Customers | New |
| `CrestApps.OrchardCore.Customers.Loyalty` | Customers | New |
| `CrestApps.OrchardCore.Customers.Referrals` | Customers | New |
| `CrestApps.OrchardCore.Customers.StoreCredit` | Customers | New |
| `CrestApps.OrchardCore.DataConnectors` | DataConnectors | New |
| `CrestApps.OrchardCore.DataConnectors.Elasticsearch` | DataConnectors | New |
| `CrestApps.OrchardCore.DataConnectors.Files` | DataConnectors | New |
| `CrestApps.OrchardCore.DataConnectors.Http` | DataConnectors | New |
| `CrestApps.OrchardCore.DataConnectors.SqlServer` | DataConnectors.SqlServer | New |
| `CrestApps.OrchardCore.DialPad` | DialPad | Gone |
| `CrestApps.OrchardCore.Dispatch` | Dispatch | New |
| `CrestApps.OrchardCore.Dispatch.Api` | Dispatch | New |
| `CrestApps.OrchardCore.Dispatch.Mobile` | Dispatch | New |
| `CrestApps.OrchardCore.DncRegistry` | DncRegistry | Same |
| `CrestApps.OrchardCore.DncRegistry.Azure` | DncRegistry.Azure | Same |
| `CrestApps.OrchardCore.DncRegistry.CanadaDncl` | DncRegistry | Same |
| `CrestApps.OrchardCore.DncRegistry.Local` | DncRegistry | Same |
| `CrestApps.OrchardCore.DncRegistry.UsaFtc` | DncRegistry | Same |
| `CrestApps.OrchardCore.Downloads` | Downloads | New |
| `CrestApps.OrchardCore.ElevenLabs` | ElevenLabs | New |
| `CrestApps.OrchardCore.EmailOutbox` | EmailOutbox | New |
| `CrestApps.OrchardCore.ExchangeRates` | ExchangeRates | New |
| `CrestApps.OrchardCore.FollowUps` | FollowUps | New |
| `CrestApps.OrchardCore.Fulfillment` | Fulfillment | New |
| `CrestApps.OrchardCore.Fundraising` | Fundraising | New |
| `CrestApps.OrchardCore.Geo` | Geo | New |
| `CrestApps.OrchardCore.Geo.AzureMaps` | Geo.AzureMaps | New |
| `CrestApps.OrchardCore.Geo.GoogleMaps` | Geo.GoogleMaps | New |
| `CrestApps.OrchardCore.Geo.Osrm` | Geo.Osrm | New |
| `CrestApps.OrchardCore.Inventory` | Inventory | New |
| `CrestApps.OrchardCore.Inventory.Api` | Inventory | New |
| `CrestApps.OrchardCore.Inventory.PurchaseOrders` | Inventory | New |
| `CrestApps.OrchardCore.Inventory.StockAlerts` | Inventory | New |
| `CrestApps.OrchardCore.Invoicing` | Invoicing | New |
| `CrestApps.OrchardCore.Invoicing.Api` | Invoicing | New |
| `CrestApps.OrchardCore.Invoicing.Billing` | Invoicing | New |
| `CrestApps.OrchardCore.Invoicing.Collections` | Invoicing | New |
| `CrestApps.OrchardCore.Invoicing.Estimates` | Invoicing | New |
| `CrestApps.OrchardCore.Invoicing.Recurring` | Invoicing | New |
| `CrestApps.OrchardCore.KnowledgeBase` | KnowledgeBase | New |
| `CrestApps.OrchardCore.Learning` | Learning | New |
| `CrestApps.OrchardCore.Learning.AI` | Learning.AI | New |
| `CrestApps.OrchardCore.Learning.AI.Authoring` | Learning.AI | New |
| `CrestApps.OrchardCore.Learning.Assessments` | Learning.Assessments | New |
| `CrestApps.OrchardCore.Learning.Assessments.Gradebook` | Learning.Assessments | New |
| `CrestApps.OrchardCore.Learning.Assessments.MoodleImport` | Learning.Assessments | New |
| `CrestApps.OrchardCore.Learning.Certifications` | Learning.Certifications | New |
| `CrestApps.OrchardCore.Learning.Classes` | Learning.Classes | New |
| `CrestApps.OrchardCore.Learning.Cohorts` | Learning | New |
| `CrestApps.OrchardCore.Learning.Commerce` | Learning.Commerce | New |
| `CrestApps.OrchardCore.Learning.Competencies` | Learning.Certifications | New |
| `CrestApps.OrchardCore.Learning.CourseCategories` | Learning | New |
| `CrestApps.OrchardCore.Learning.Coursework` | Learning.Coursework | New |
| `CrestApps.OrchardCore.Learning.Credentials` | Learning.Credentials | New |
| `CrestApps.OrchardCore.Learning.LearnerPages` | Learning | New |
| `CrestApps.OrchardCore.Learning.Lti` | Learning.Lti | New |
| `CrestApps.OrchardCore.Learning.Packages.Cmi5` | Learning.Packages | New |
| `CrestApps.OrchardCore.Learning.Packages.Scorm` | Learning.Packages | New |
| `CrestApps.OrchardCore.Learning.Programs` | Learning.Programs | New |
| `CrestApps.OrchardCore.Learning.Programs.RequiredLearning` | Learning.Programs | New |
| `CrestApps.OrchardCore.Learning.Programs.TeamLearning` | Learning.Programs | New |
| `CrestApps.OrchardCore.Learning.SelfEnrollment` | Learning | New |
| `CrestApps.OrchardCore.Learning.Surveys` | Learning.Surveys | New |
| `CrestApps.OrchardCore.Learning.Xapi` | Learning.Xapi | New |
| `CrestApps.OrchardCore.MailingLists` | MailingLists | New |
| `CrestApps.OrchardCore.MailingLists.Mailchimp` | MailingLists.Mailchimp | New |
| `CrestApps.OrchardCore.MailingLists.SignupWidget` | MailingLists | New |
| `CrestApps.OrchardCore.Marketing` | Marketing | New |
| `CrestApps.OrchardCore.Marketplace` | Marketplace | New |
| `CrestApps.OrchardCore.Marketplace.StripeConnect` | Marketplace | New |
| `CrestApps.OrchardCore.Markets` | Markets | New |
| `CrestApps.OrchardCore.Memberships` | Memberships | New |
| `CrestApps.OrchardCore.NLWeb` | NLWeb | New |
| `CrestApps.OrchardCore.Ollama` | Ollama | Same |
| `CrestApps.OrchardCore.Omnichannel` | Omnichannel | Same |
| `CrestApps.OrchardCore.Omnichannel.Activities` | Omnichannel.Managements | Same |
| `CrestApps.OrchardCore.Omnichannel.AzureCommunicationServices` | Omnichannel | Same |
| `CrestApps.OrchardCore.Omnichannel.ChannelEndpoints` | Omnichannel.Managements | New |
| `CrestApps.OrchardCore.Omnichannel.Crm` | Omnichannel.Managements | New |
| `CrestApps.OrchardCore.Omnichannel.Email` | Omnichannel.Email | New |
| `CrestApps.OrchardCore.Omnichannel.EventGrid` | Omnichannel.EventGrid | Same |
| `CrestApps.OrchardCore.Omnichannel.Managements` | Omnichannel.Managements | Same |
| `CrestApps.OrchardCore.Omnichannel.Messaging` | Omnichannel.Messaging | New |
| `CrestApps.OrchardCore.Omnichannel.Messaging.Azure` | Omnichannel.Messaging.Azure | New |
| `CrestApps.OrchardCore.Omnichannel.Messaging.Email` | Omnichannel.Messaging.Email | New |
| `CrestApps.OrchardCore.Omnichannel.Messaging.RoutedDistribution` | Omnichannel.Messaging | New |
| `CrestApps.OrchardCore.Omnichannel.Messaging.Sms` | Omnichannel.Messaging.Sms | New |
| `CrestApps.OrchardCore.Omnichannel.Sms` | Omnichannel.Sms | Same |
| `CrestApps.OrchardCore.Omnichannel.Voice` | Omnichannel.Voice | New |
| `CrestApps.OrchardCore.OpenAI` | OpenAI | Same |
| `CrestApps.OrchardCore.OpenAI.Azure` | OpenAI.Azure | Same |
| `CrestApps.OrchardCore.OrTools.Dispatch` | OrTools | New |
| `CrestApps.OrchardCore.OrTools.ShiftScheduling` | OrTools | New |
| `CrestApps.OrchardCore.Orders` | Orders | New |
| `CrestApps.OrchardCore.Orders.Api` | Orders | New |
| `CrestApps.OrchardCore.Orders.GiftCards` | Orders | New |
| `CrestApps.OrchardCore.Orders.Returns` | Orders | New |
| `CrestApps.OrchardCore.Outreach` | Outreach | New |
| `CrestApps.OrchardCore.PayLater` | PayLater | New |
| `CrestApps.OrchardCore.PaymentAuthorizations` | PaymentAuthorizations | New |
| `CrestApps.OrchardCore.Payroll` | Payroll | New |
| `CrestApps.OrchardCore.Payroll.AI` | Payroll | New |
| `CrestApps.OrchardCore.Payroll.Canada` | Payroll | New |
| `CrestApps.OrchardCore.Payroll.Garnishments` | Payroll | New |
| `CrestApps.OrchardCore.Payroll.MultipleEmployers` | Payroll | New |
| `CrestApps.OrchardCore.Payroll.PaySetup` | Payroll | New |
| `CrestApps.OrchardCore.Payroll.SelfService` | Payroll | New |
| `CrestApps.OrchardCore.Payroll.UnitedStates` | Payroll | New |
| `CrestApps.OrchardCore.PhoneNumbers` | PhoneNumbers | Same |
| `CrestApps.OrchardCore.PhoneNumbers.Verifications` | PhoneNumbers.Verifications | Same |
| `CrestApps.OrchardCore.PhoneNumbers.Verifications.AbstractApi` | PhoneNumbers.Verifications | Same |
| `CrestApps.OrchardCore.PhoneNumbers.Verifications.Twilio` | PhoneNumbers.Verifications | Same |
| `CrestApps.OrchardCore.PhoneNumbers.Verifications.Veriphone` | PhoneNumbers.Verifications | Same |
| `CrestApps.OrchardCore.Plaid` | Plaid | New |
| `CrestApps.OrchardCore.Plaid.Transfer` | Plaid | New |
| `CrestApps.OrchardCore.PointOfSale` | PointOfSale | New |
| `CrestApps.OrchardCore.PointOfSale.WebRegister` | PointOfSale | New |
| `CrestApps.OrchardCore.Products` | Products | New |
| `CrestApps.OrchardCore.Products.Api` | Products | New |
| `CrestApps.OrchardCore.Products.AzureAI` | Products.AzureAI | New |
| `CrestApps.OrchardCore.Products.Bundles` | Products | New |
| `CrestApps.OrchardCore.Products.Comparison` | Products | New |
| `CrestApps.OrchardCore.Products.Elasticsearch` | Products.Elasticsearch | New |
| `CrestApps.OrchardCore.Products.Feeds` | Products | New |
| `CrestApps.OrchardCore.Products.Grouped` | Products | New |
| `CrestApps.OrchardCore.Products.Listing` | Products | New |
| `CrestApps.OrchardCore.Products.Lucene` | Products.Lucene | New |
| `CrestApps.OrchardCore.Products.Recommendations` | Products | New |
| `CrestApps.OrchardCore.Proposals` | Proposals | New |
| `CrestApps.OrchardCore.ProtectedFiles.Azure` | ProtectedFiles.Azure | New |
| `CrestApps.OrchardCore.Receipts` | Receipts | New |
| `CrestApps.OrchardCore.Recipes` | Recipes | Same |
| `CrestApps.OrchardCore.Reports` | Reports | Same |
| `CrestApps.OrchardCore.Reports.Builder` | Reports | New |
| `CrestApps.OrchardCore.Reports.OpenXml` | Reports.OpenXml | Same |
| `CrestApps.OrchardCore.Reports.Pdf` | Reports.Pdf | New |
| `CrestApps.OrchardCore.Reports.Subscriptions` | Reports | New |
| `CrestApps.OrchardCore.Resources` | Resources | Same |
| `CrestApps.OrchardCore.Reviews` | Reviews | New |
| `CrestApps.OrchardCore.Roles` | Roles | Same |
| `CrestApps.OrchardCore.Scheduling` | Scheduling | New |
| `CrestApps.OrchardCore.Scheduling.Api` | Scheduling | New |
| `CrestApps.OrchardCore.Scheduling.SelfService` | Scheduling | New |
| `CrestApps.OrchardCore.Seo` | Seo | New |
| `CrestApps.OrchardCore.ServiceLevels` | ServiceLevels | New |
| `CrestApps.OrchardCore.Shipping` | Shipping | New |
| `CrestApps.OrchardCore.Shipping.Api` | Shipping | New |
| `CrestApps.OrchardCore.Shipping.EasyPost` | Shipping | New |
| `CrestApps.OrchardCore.SignalR` | SignalR | Same |
| `CrestApps.OrchardCore.SignalR.Azure` | SignalR | New |
| `CrestApps.OrchardCore.SignalR.Redis` | SignalR | Same |
| `CrestApps.OrchardCore.Signatures` | Signatures | New |
| `CrestApps.OrchardCore.SiteResources` | SiteResources | New |
| `CrestApps.OrchardCore.Skills` | Skills | New |
| `CrestApps.OrchardCore.Skills.IssuedCertificates` | Skills | New |
| `CrestApps.OrchardCore.Staff` | Staff | New |
| `CrestApps.OrchardCore.Staff.Badges` | Staff | New |
| `CrestApps.OrchardCore.Staff.Compensation` | Staff | New |
| `CrestApps.OrchardCore.Staff.OrgChart` | Staff | New |
| `CrestApps.OrchardCore.Stripe` | Stripe | New |
| `CrestApps.OrchardCore.Subscriptions` | Subscriptions | New |
| `CrestApps.OrchardCore.Subscriptions.Installments` | Subscriptions | New |
| `CrestApps.OrchardCore.Subscriptions.Tenants` | Subscriptions | New |
| `CrestApps.OrchardCore.Surveys` | Surveys | New |
| `CrestApps.OrchardCore.Surveys.AI` | Surveys.AI | New |
| `CrestApps.OrchardCore.Surveys.Api` | Surveys | New |
| `CrestApps.OrchardCore.Surveys.Embedding` | Surveys | New |
| `CrestApps.OrchardCore.Surveys.Invitations` | Surveys | New |
| `CrestApps.OrchardCore.Surveys.Qti` | Surveys | New |
| `CrestApps.OrchardCore.Taxation` | Taxation | New |
| `CrestApps.OrchardCore.Taxation.EFiling` | Taxation | New |
| `CrestApps.OrchardCore.Taxation.IncomeTax` | Taxation | New |
| `CrestApps.OrchardCore.Taxation.IncomeTax.Canada` | Taxation | New |
| `CrestApps.OrchardCore.Taxation.IncomeTax.UnitedStates` | Taxation | New |
| `CrestApps.OrchardCore.Taxation.Returns` | Taxation | New |
| `CrestApps.OrchardCore.Taxation.Tables` | Taxation | New |
| `CrestApps.OrchardCore.Taxation.TaxForms` | Taxation | New |
| `CrestApps.OrchardCore.Taxation.TaxJar` | Taxation | New |
| `CrestApps.OrchardCore.Teams` | Teams | New |
| `CrestApps.OrchardCore.Telephony` | Telephony | Same |
| `CrestApps.OrchardCore.Telephony.Admin` | Telephony | Gone |
| `CrestApps.OrchardCore.Telephony.Azure` | Telephony.Azure | New |
| `CrestApps.OrchardCore.Telephony.SoftPhone` | Telephony | Same |
| `CrestApps.OrchardCore.Telephony.SoftPhone.Core` | Telephony | New |
| `CrestApps.OrchardCore.Telephony.SoftPhone.Extension` | Telephony | New |
| `CrestApps.OrchardCore.Telnyx` | Telnyx | New |
| `CrestApps.OrchardCore.Telnyx.AiVoice` | Telnyx | New |
| `CrestApps.OrchardCore.Telnyx.Sms` | Telnyx | New |
| `CrestApps.OrchardCore.TenantHierarchy.Child` | TenantHierarchy | New |
| `CrestApps.OrchardCore.TenantHierarchy.Parent` | TenantHierarchy | New |
| `CrestApps.OrchardCore.TenantHierarchy.Platform` | TenantHierarchy | New |
| `CrestApps.OrchardCore.Theming` | Theming | New |
| `CrestApps.OrchardCore.Tickets` | Tickets | New |
| `CrestApps.OrchardCore.Tickets.Api` | Tickets | New |
| `CrestApps.OrchardCore.Tickets.Approvals` | Tickets | New |
| `CrestApps.OrchardCore.Tickets.ContactCenter` | Tickets.ContactCenter | New |
| `CrestApps.OrchardCore.Tickets.Portal` | Tickets | New |
| `CrestApps.OrchardCore.Tickets.WebForm` | Tickets | New |
| `CrestApps.OrchardCore.TimeTracker` | TimeTracker | New |
| `CrestApps.OrchardCore.TimeZones` | TimeZones | Same |
| `CrestApps.OrchardCore.Timeline` | Timeline | New |
| `CrestApps.OrchardCore.Transactions` | Transactions | New |
| `CrestApps.OrchardCore.Transactions.Notification` | Transactions | New |
| `CrestApps.OrchardCore.Transactions.PaymentTerms` | Transactions | New |
| `CrestApps.OrchardCore.Transactions.Receipts` | Transactions | New |
| `CrestApps.OrchardCore.Users` | Users | Same |
| `CrestApps.OrchardCore.Users.Account` | Users | New |
| `CrestApps.OrchardCore.Users.Audiences` | Users | New |
| `CrestApps.OrchardCore.Users.Avatars` | Users | Same |
| `CrestApps.OrchardCore.Users.Cohorts` | Users | New |
| `CrestApps.OrchardCore.Users.DisplayName` | Users | Same |
| `CrestApps.OrchardCore.Users.EmailCodeSignIn` | Users | New |
| `CrestApps.OrchardCore.Users.EmailOwnership` | Users | New |
| `CrestApps.OrchardCore.Waivers` | Waivers | New |
| `CrestApps.OrchardCore.Waivers.SigningLinks` | Waivers | New |
| `CrestApps.OrchardCore.WebSockets` | WebSockets | New |
| `CrestApps.OrchardCore.Webhooks` | Webhooks | New |
| `CrestApps.OrchardCore.Wizard` | Wizard | New |
| `CrestApps.OrchardCore.WorkOrders` | WorkOrders | New |
| `CrestApps.OrchardCore.WorkOrders.Agreements` | WorkOrders | New |
| `CrestApps.OrchardCore.Workforce` | Workforce | New |
| `CrestApps.OrchardCore.Workforce.Adherence` | Workforce.ContactCenter | New |
| `CrestApps.OrchardCore.Workforce.Api` | Workforce | New |
| `CrestApps.OrchardCore.Workforce.ContactCenter` | Workforce.ContactCenter | New |
| `CrestApps.OrchardCore.Workforce.ContactCenter.SignInPunches` | Workforce.ContactCenter | New |
| `CrestApps.OrchardCore.Workforce.ContactCenter.TimeTracker` | Workforce.ContactCenter | New |
| `CrestApps.OrchardCore.Workforce.Forecasting` | Workforce.ContactCenter | New |
| `CrestApps.OrchardCore.Workforce.Intraday` | Workforce.ContactCenter | New |
| `CrestApps.OrchardCore.Workforce.LaborRules` | Workforce | New |
| `CrestApps.OrchardCore.Workforce.Portal` | Workforce | New |
| `CrestApps.OrchardCore.Workforce.ShiftPlanning` | Workforce | New |
| `CrestApps.OrchardCore.Workforce.TimeClock` | Workforce | New |
| `CrestApps.OrchardCore.Workforce.TimeOff` | Workforce | New |
| `MemoryConstants.Feature.Memory` | AI.Memory | Same |

## Migration classes

The last version is the one a site has after every step. "Steps for an existing site" start at these versions and run only on a site of the older side.

| Class | Module | State | Last version | Steps for an existing site |
| --- | --- | --- | --- | --- |
| `CrestApps.OrchardCore.AI.A2A.Migrations.A2AConnectionMigrations` | AI.A2A | Same | 1 | - |
| `CrestApps.OrchardCore.AI.Chat.Interactions.Migrations.ChatInteractionAIAgentUpgradeMigrations` | AI.Chat.Interactions | New | 1 | - |
| `CrestApps.OrchardCore.AI.Chat.Interactions.Migrations.ChatInteractionMigrations` | AI.Chat.Interactions | Same | 1 | - |
| `CrestApps.OrchardCore.AI.Chat.Interactions.Migrations.ChatInteractionPromptIndexMigrations` | AI.Chat.Interactions | Same | 1 | - |
| `CrestApps.OrchardCore.AI.Chat.Interactions.Migrations.DataSourceMetadataMigrations` | AI.Chat.Interactions | Same | 1 | - |
| `CrestApps.OrchardCore.AI.Chat.Interactions.Migrations.ProfileBuilderSessionIndexMigrations` | AI.Chat.Interactions | New | 1 | - |
| `CrestApps.OrchardCore.AI.Chat.Migrations.AIChatMigrations` | AI.Chat | Same | 1 | - |
| `CrestApps.OrchardCore.AI.Chat.Migrations.AIChatSessionExtractedDataMigrations` | AI.Chat | Same | 1 | - |
| `CrestApps.OrchardCore.AI.Chat.Migrations.AIUsageAnalyticsFeatureMigrations` | AI.Chat | New | 1 | - |
| `CrestApps.OrchardCore.AI.DataSources.Migrations.AIDataSourceIndexMigrations` | AI.DataSources | Same | 2 | - |
| `CrestApps.OrchardCore.AI.DataSources.Migrations.DataSourceMetadataMigrations` | AI.DataSources | Same | 4 | - |
| `CrestApps.OrchardCore.AI.Documents.Migrations.AIDocumentChunkIndexMigrations` | AI.Documents | Same | 1 | - |
| `CrestApps.OrchardCore.AI.Documents.Migrations.AIDocumentIndexMigrations` | AI.Documents | Same | 3 | - |
| `CrestApps.OrchardCore.AI.Documents.Migrations.AIDocumentLegacyTypeNameMigrations` | AI.Documents | Same | 1 | - |
| `CrestApps.OrchardCore.AI.FileSources.Migrations.FileSourceIndexMigrations` | AI.FileSources | New | 1 | - |
| `CrestApps.OrchardCore.AI.Mcp.Migrations.McpConnectionClientsMigrations` | AI.Mcp | Same | 1 | - |
| `CrestApps.OrchardCore.AI.Mcp.Migrations.McpConnectionServerMigrations` | AI.Mcp | Same | 1 | - |
| `CrestApps.OrchardCore.AI.Mcp.Migrations.McpServerApiKeyMigrations` | AI.Mcp | New | 1 | - |
| `CrestApps.OrchardCore.AI.Memory.Migrations.AIMemoryEntryMigrations` | AI.Memory | Same | 2 | - |
| `CrestApps.OrchardCore.AI.Memory.Migrations.MemoryMetadataMigrations` | AI.Memory | Same | 1 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIAgentUpgradeMigrations` | AI | New | 1 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIApiKeyIndexMigrations` | AI | New | 1 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIChatSessionIndexMigrations` | AI | Same | 6 | 4, 5 |
| `CrestApps.OrchardCore.AI.Migrations.AIChatSessionMetricsIndexMigrations` | AI | Same | 5 | 4 |
| `CrestApps.OrchardCore.AI.Migrations.AIChatSessionPromptDataMigrations` | AI | Same | 1 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIChatSessionPromptIndexMigrations` | AI | Same | 1 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIChatSessionV1PromptDataMigrations` | AI | Same | 1 | - |
| `CrestApps.OrchardCore.AI.Migrations.AICompletionUsageIndexMigrations` | AI | Same | 2 | 1 |
| `CrestApps.OrchardCore.AI.Migrations.AIContactMemoryIndexMigrations` | AI | New | 1 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIConversationEvaluationIndexMigrations` | AI | New | 1 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIDeploymentIndexMigrations` | AI | Same | 3 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIDeploymentPricingMigrations` | AI | New | 1 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIDeploymentTypeMigrations` | AI | Same | 8 | 7 |
| `CrestApps.OrchardCore.AI.Migrations.AIDeploymentV1DocumentMigrations` | AI | Same | 1 | - |
| `CrestApps.OrchardCore.AI.Migrations.AILegacyDocumentTypeNameMigrations` | AI | Same | 3 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIPersonaIndexMigrations` | AI | New | 1 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIProfileDefaultContextMigrations` | AI | Same | 1 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIProfileDocumentMigrations` | AI | Same | 3 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIProfileIndexMigrations` | AI | Same | 4 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIProfileTemplateIndexMigrations` | AI | Same | 2 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIProfileV1DocumentMigrations` | AI | Same | 1 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIProfileVersionIndexMigrations` | AI | New | 1 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIProviderConnectionIndexMigrations` | AI | Same | 3 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIQualityIndexMigrations` | AI | New | 3 | - |
| `CrestApps.OrchardCore.AI.Migrations.AISystemPromptTemplateDefaultsMigrations` | AI | New | 1 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIToolInstanceIndexMigrations` | AI | Same | 1 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIVoiceSessionSummaryIndexMigrations` | AI | New | 2 | - |
| `CrestApps.OrchardCore.AI.Migrations.AIWebhookIndexMigrations` | AI | New | 4 | - |
| `CrestApps.OrchardCore.AI.Migrations.CatalogItemMigrations` | AI | Same | 1 | - |
| `CrestApps.OrchardCore.AI.Migrations.IndexProfileEmbeddingMetadataMigrations` | AI | Same | 6 | - |
| `CrestApps.OrchardCore.AI.WebCrawlers.Migrations.WebCrawlerIndexMigrations` | AI.WebCrawlers | New | 2 | - |
| `CrestApps.OrchardCore.AI.WebMcp.Migrations.WebMcpPartMigrations` | AI.WebMcp | New | 1 | - |
| `CrestApps.OrchardCore.Accounts.B2B.Migrations.B2BAccountMigrations` | Accounts.B2B | New | 1 | - |
| `CrestApps.OrchardCore.Accounts.Migrations.AccountEmailDomainsMigrations` | Accounts | New | 1 | - |
| `CrestApps.OrchardCore.Accounts.Migrations.AccountInvitationsMigrations` | Accounts | New | 1 | - |
| `CrestApps.OrchardCore.Accounts.Migrations.AccountLocationsMigrations` | Accounts | New | 1 | - |
| `CrestApps.OrchardCore.Accounts.Migrations.AccountMembersMigrations` | Accounts | New | 1 | - |
| `CrestApps.OrchardCore.Accounts.Migrations.AccountMigrations` | Accounts | New | 1 | - |
| `CrestApps.OrchardCore.Accounts.Migrations.AccountTeamMigrations` | Accounts | New | 1 | - |
| `CrestApps.OrchardCore.Addresses.Migrations.AddressMigrations` | Addresses | New | 1 | - |
| `CrestApps.OrchardCore.Addresses.Migrations.CountryIndexMigrations` | Addresses | New | 1 | - |
| `CrestApps.OrchardCore.Addresses.Migrations.CountrySeedMigrations` | Addresses | New | 1 | - |
| `CrestApps.OrchardCore.AgenticCommerce.Migrations.AgenticCommerceMigrations` | AgenticCommerce | New | 3 | - |
| `CrestApps.OrchardCore.Agreements.Invoicing.Migrations.AgreementBillingMigrations` | Agreements.Invoicing | New | 1 | - |
| `CrestApps.OrchardCore.Agreements.Migrations.AgreementsMigrations` | Agreements | New | 5 | - |
| `CrestApps.OrchardCore.Approvals.Migrations.ApprovalsMigrations` | Approvals | New | 1 | - |
| `CrestApps.OrchardCore.Assets.Migrations.AssetsMigrations` | Assets | New | 1 | - |
| `CrestApps.OrchardCore.Asterisk.Migrations.AsteriskChannelTenantBindingMigrations` | Asterisk | New | 2 | - |
| `CrestApps.OrchardCore.Asterisk.Migrations.AsteriskPjsipCredentialLeaseMigrations` | Asterisk | New | 1 | - |
| `CrestApps.OrchardCore.Asterisk.Migrations.AsteriskRecordingIngestJobMigrations` | Asterisk | New | 1 | - |
| `CrestApps.OrchardCore.Attachments.Migrations.AttachmentsMigrations` | Attachments | New | 1 | - |
| `CrestApps.OrchardCore.Banking.AchOrigination.Migrations.AchOriginationMigrations` | Banking | New | 1 | - |
| `CrestApps.OrchardCore.Banking.BankDebits.Migrations.BankDebitsMigrations` | Banking | New | 1 | - |
| `CrestApps.OrchardCore.Banking.Checks.Migrations.ChecksMigrations` | Banking | New | 2 | - |
| `CrestApps.OrchardCore.Banking.Disbursements.Migrations.DirectDepositFeatureDependenciesMigrations` | Banking | New | 1 | - |
| `CrestApps.OrchardCore.Banking.Disbursements.Migrations.DisbursementsMigrations` | Banking | New | 2 | - |
| `CrestApps.OrchardCore.Banking.Migrations.BankingMigrations` | Banking | New | 1 | - |
| `CrestApps.OrchardCore.Bookings.Migrations.BookingMigrations` | Bookings | New | 5 | - |
| `CrestApps.OrchardCore.BusinessDocuments.Migrations.BusinessDocumentsMigrations` | BusinessDocuments | New | 1 | - |
| `CrestApps.OrchardCore.Calendars.Migrations.CalendarMigrations` | Calendars | New | 6 | - |
| `CrestApps.OrchardCore.Calendars.Migrations.CalendarReminderMigrations` | Calendars | New | 2 | - |
| `CrestApps.OrchardCore.Calendars.Migrations.CalendarWidgetMigrations` | Calendars | New | 1 | - |
| `CrestApps.OrchardCore.Carts.Migrations.CartMigrations` | Carts | New | 1 | - |
| `CrestApps.OrchardCore.Carts.Wishlists.WishlistMigrations` | Carts | New | 1 | - |
| `CrestApps.OrchardCore.Checkout.Migrations.CheckoutMigrations` | Checkout | New | 4 | - |
| `CrestApps.OrchardCore.Checkout.Migrations.CheckoutTenderMigrations` | Checkout | New | 2 | - |
| `CrestApps.OrchardCore.Checkout.Migrations.CouponMigrations` | Checkout | New | 4 | - |
| `CrestApps.OrchardCore.Checkout.Migrations.PaymentIssueMigrations` | Checkout | New | 1 | - |
| `CrestApps.OrchardCore.Classifieds.Migrations.ClassifiedMigrations` | Classifieds | New | 1 | - |
| `CrestApps.OrchardCore.Commerce.Webhooks.Migrations.WebhookMigrations` | Webhooks | New | 1 | - |
| `CrestApps.OrchardCore.Consent.Migrations.ConsentAddressOptOutMigrations` | Consent | New | 1 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.ActivityQueueGroupIndexMigrations` | ContactCenter | New | 2 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.ActivityQueueIndexMigrations` | ContactCenter | New | 3 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.ActivityReservationIndexMigrations` | ContactCenter | New | 4 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.AgentAllowedQueueIndexMigrations` | ContactCenter | New | 3 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.AgentDailyTimeSummaryIndexMigrations` | ContactCenter | New | 1 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.AgentProfileIndexMigrations` | ContactCenter | New | 2 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.AgentQueueMembershipIndexMigrations` | ContactCenter | New | 3 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.AgentSessionIndexMigrations` | ContactCenter | New | 4 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.AgentStateReasonCodeIndexMigrations` | ContactCenter | New | 2 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.BusinessHoursCalendarIndexMigrations` | ContactCenter | New | 3 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.CallQualityRecordIndexMigrations` | ContactCenter | New | 4 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.CallRecordingIndexMigrations` | ContactCenter | New | 6 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.CallSessionIndexMigrations` | ContactCenter | New | 8 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.CallSessionLegIndexMigrations` | ContactCenter | New | 2 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.CallbackRequestIndexMigrations` | ContactCenter | New | 6 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.ContactCenterEntryPointIndexMigrations` | ContactCenter | New | 2 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.ContactCenterEventMetricDeltaIndexMigrations` | ContactCenter | New | 2 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.ContactCenterEventMetricIndexMigrations` | ContactCenter | New | 4 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.ContactCenterOutboxMessageIndexMigrations` | ContactCenter | New | 4 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.ContactCenterProcessedEventIndexMigrations` | ContactCenter | New | 3 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.ContactCenterProjectionCheckpointIndexMigrations` | ContactCenter | New | 2 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.ContactCenterSkillIndexMigrations` | ContactCenter | New | 2 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.ContactCenterWorkStateIndexMigrations` | ContactCenter | New | 3 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.DialerDecisionIndexMigrations` | ContactCenter | New | 2 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.DialerPacingCycleIndexMigrations` | ContactCenter | New | 2 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.DialerProfileIndexMigrations` | ContactCenter | New | 2 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.EntryPointAddressMigrations` | ContactCenter | New | 1 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.InteractionEventIndexMigrations` | ContactCenter | New | 9 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.InteractionIndexMigrations` | ContactCenter | New | 11 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.IntervalStatisticsIndexMigrations` | ContactCenter | New | 1 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.PredictivePacingStateIndexMigrations` | ContactCenter | New | 2 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.ProviderCommandIndexMigrations` | ContactCenter | New | 3 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.ProviderWebhookInboxMessageIndexMigrations` | Webhooks | New | 4 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.QueueItemIndexMigrations` | ContactCenter | New | 10 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.SecureCaptureSessionIndexMigrations` | ContactCenter | New | 2 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.SharedVoicemailIndexMigrations` | ContactCenter | New | 3 | - |
| `CrestApps.OrchardCore.ContactCenter.Migrations.VoiceMediaItemIndexMigrations` | ContactCenter | New | 2 | - |
| `CrestApps.OrchardCore.ContentAccessControl.Migrations.ContentAccessControlMigrations` | ContentAccessControl | New | 2 | - |
| `CrestApps.OrchardCore.ContentFields.Migrations.AddressFieldIndexMigrations` | ContentFields | New | 1 | - |
| `CrestApps.OrchardCore.ContentTransfer.Migrations.ContentTransferMigrations` | ContentTransfer | Same | 2 | - |
| `CrestApps.OrchardCore.Core.Emails.TemplatedEmailOutboxMigrations` | Core | New | 1 | - |
| `CrestApps.OrchardCore.Customers.Migrations.CheckoutDetailsMigrations` | Customers | New | 1 | - |
| `CrestApps.OrchardCore.Customers.Migrations.CustomerMigrations` | Customers | New | 2 | - |
| `CrestApps.OrchardCore.Customers.Migrations.LoyaltyMigrations` | Customers | New | 1 | - |
| `CrestApps.OrchardCore.Customers.Migrations.ReferralMigrations` | Customers | New | 1 | - |
| `CrestApps.OrchardCore.Customers.Migrations.StoreCreditMigrations` | Customers | New | 2 | - |
| `CrestApps.OrchardCore.DataConnectors.Migrations.DataConnectorsMigrations` | DataConnectors | New | 1 | - |
| `CrestApps.OrchardCore.Dispatch.Migrations.DispatchMigrations` | Dispatch | New | 2 | - |
| `CrestApps.OrchardCore.Dispatch.Migrations.FieldMigrations` | Dispatch | New | 1 | - |
| `CrestApps.OrchardCore.DncRegistry.Migrations.LocalDncRegistryMigrations` | DncRegistry | Same | 4 | 3 |
| `CrestApps.OrchardCore.Downloads.Migrations.DownloadMigrations` | Downloads | New | 2 | - |
| `CrestApps.OrchardCore.Downloads.Migrations.DownloadsReportWidgetMigrations` | Downloads | New | 1 | - |
| `CrestApps.OrchardCore.ExchangeRates.Migrations.ExchangeRateMigrations` | ExchangeRates | New | 1 | - |
| `CrestApps.OrchardCore.FollowUps.Migrations.FollowUpsMigrations` | FollowUps | New | 1 | - |
| `CrestApps.OrchardCore.Fulfillment.Migrations.FulfillmentMigrations` | Fulfillment | New | 1 | - |
| `CrestApps.OrchardCore.Fundraising.Migrations.FundraisingMigrations` | Fundraising | New | 1 | - |
| `CrestApps.OrchardCore.Geo.Migrations.GeoMigrations` | Geo | New | 1 | - |
| `CrestApps.OrchardCore.Inventory.Migrations.InventoryMigrations` | Inventory | New | 3 | - |
| `CrestApps.OrchardCore.Inventory.Migrations.InventoryReportWidgetMigrations` | Inventory | New | 1 | - |
| `CrestApps.OrchardCore.Inventory.Migrations.PurchaseOrderMigrations` | Inventory | New | 2 | - |
| `CrestApps.OrchardCore.Inventory.Migrations.StockAlertMigrations` | Inventory | New | 2 | - |
| `CrestApps.OrchardCore.Invoicing.Migrations.BillableItemMigrations` | Invoicing | New | 1 | - |
| `CrestApps.OrchardCore.Invoicing.Migrations.EstimatesMigrations` | Invoicing | New | 3 | - |
| `CrestApps.OrchardCore.Invoicing.Migrations.InvoicingMigrations` | Invoicing | New | 3 | - |
| `CrestApps.OrchardCore.Invoicing.Migrations.LateFeePolicyMigrations` | Invoicing | New | 1 | - |
| `CrestApps.OrchardCore.Invoicing.Migrations.RecurringPlansMigrations` | Invoicing | New | 1 | - |
| `CrestApps.OrchardCore.Invoicing.Migrations.UsageMigrations` | Invoicing | New | 1 | - |
| `CrestApps.OrchardCore.KnowledgeBase.Migrations.KnowledgeBaseMigrations` | KnowledgeBase | New | 8 | - |
| `CrestApps.OrchardCore.Learning.AI.Migrations.LearningAIMigrations` | Learning.AI | New | 1 | - |
| `CrestApps.OrchardCore.Learning.Assessments.Migrations.AssessmentsMigrations` | Learning.Assessments | New | 4 | - |
| `CrestApps.OrchardCore.Learning.Certifications.Migrations.CertificationsMigrations` | Learning.Certifications | New | 2 | - |
| `CrestApps.OrchardCore.Learning.Certifications.Migrations.CompetenciesMigrations` | Learning.Certifications | New | 1 | - |
| `CrestApps.OrchardCore.Learning.Classes.Migrations.ClassesMigrations` | Learning.Classes | New | 2 | - |
| `CrestApps.OrchardCore.Learning.Commerce.Migrations.LearningCommerceMigrations` | Learning.Commerce | New | 3 | - |
| `CrestApps.OrchardCore.Learning.Commerce.Migrations.LearningPathProductMigrations` | Learning.Commerce | New | 1 | - |
| `CrestApps.OrchardCore.Learning.Coursework.Migrations.CourseworkMigrations` | Learning.Coursework | New | 2 | - |
| `CrestApps.OrchardCore.Learning.Credentials.Migrations.CredentialsMigrations` | Learning.Credentials | New | 1 | - |
| `CrestApps.OrchardCore.Learning.Lti.Migrations.LtiMigrations` | Learning.Lti | New | 1 | - |
| `CrestApps.OrchardCore.Learning.Migrations.CourseCategoriesMigrations` | Learning | New | 1 | - |
| `CrestApps.OrchardCore.Learning.Migrations.LearningCohortsMigrations` | Learning | New | 1 | - |
| `CrestApps.OrchardCore.Learning.Migrations.LearningMigrations` | Learning | New | 6 | - |
| `CrestApps.OrchardCore.Learning.Packages.Migrations.Cmi5Migrations` | Learning.Packages | New | 1 | - |
| `CrestApps.OrchardCore.Learning.Packages.Migrations.PackagesMigrations` | Learning.Packages | New | 2 | - |
| `CrestApps.OrchardCore.Learning.Programs.Migrations.ProgramsMigrations` | Learning.Programs | New | 1 | - |
| `CrestApps.OrchardCore.Learning.Surveys.Migrations.LearningSurveysMigrations` | Learning.Surveys | New | 1 | - |
| `CrestApps.OrchardCore.Learning.Xapi.Migrations.XapiMigrations` | Learning.Xapi | New | 2 | - |
| `CrestApps.OrchardCore.MailingLists.Migrations.MailingListSignupMigrations` | MailingLists | New | 1 | - |
| `CrestApps.OrchardCore.MailingLists.Migrations.MailingListsMigrations` | MailingLists | New | 3 | - |
| `CrestApps.OrchardCore.Marketing.Migrations.MarketingFeatureDependenciesMigrations` | Marketing | New | 1 | - |
| `CrestApps.OrchardCore.Marketing.Migrations.MarketingMigrations` | Marketing | New | 1 | - |
| `CrestApps.OrchardCore.Marketplace.Migrations.MarketplaceMigrations` | Marketplace | New | 2 | - |
| `CrestApps.OrchardCore.Markets.Migrations.MarketMigrations` | Markets | New | 1 | - |
| `CrestApps.OrchardCore.Memberships.Migrations.MembershipMigrations` | Memberships | New | 2 | - |
| `CrestApps.OrchardCore.Omnichannel.Managements.Migrations.CadenceIndexMigrations` | Omnichannel.Managements | New | 2 | - |
| `CrestApps.OrchardCore.Omnichannel.Managements.Migrations.ContactAddressOptOutIndexMigrations` | Omnichannel.Managements | New | 1 | - |
| `CrestApps.OrchardCore.Omnichannel.Managements.Migrations.ContactMethodMigrations` | Omnichannel.Managements | Same | 4 | - |
| `CrestApps.OrchardCore.Omnichannel.Managements.Migrations.CrmAccountsFeatureMigrations` | Omnichannel.Managements | New | 1 | - |
| `CrestApps.OrchardCore.Omnichannel.Managements.Migrations.CrmMigrations` | Omnichannel.Managements | New | 8 | - |
| `CrestApps.OrchardCore.Omnichannel.Managements.Migrations.DocumentTypeColumnMigrations` | Omnichannel.Managements | New | 1 | - |
| `CrestApps.OrchardCore.Omnichannel.Managements.Migrations.LeadImportLookupIndexMigrations` | Omnichannel.Managements | New | 1 | - |
| `CrestApps.OrchardCore.Omnichannel.Managements.Migrations.NotInServiceNumberIndexMigrations` | Omnichannel.Managements | New | 2 | - |
| `CrestApps.OrchardCore.Omnichannel.Managements.Migrations.OmnichannelActivityBatchIndexMigrations` | Omnichannel.Managements | Same | 6 | 3, 4, 5 |
| `CrestApps.OrchardCore.Omnichannel.Managements.Migrations.OmnichannelActivityBatchScheduleMigrations` | Omnichannel.Managements | New | 1 | - |
| `CrestApps.OrchardCore.Omnichannel.Managements.Migrations.OmnichannelActivityIndexMigrations` | Omnichannel.Managements | Same | 11 | 5, 6, 7, 8, 9, 10 |
| `CrestApps.OrchardCore.Omnichannel.Managements.Migrations.OmnichannelAddressMigrations` | Omnichannel.Managements | New | 1 | - |
| `CrestApps.OrchardCore.Omnichannel.Managements.Migrations.OmnichannelContactsMigrations` | Omnichannel.Managements | Same | 17 | 11, 12, 13, 14, 15, 16 |
| `CrestApps.OrchardCore.Omnichannel.Messaging.Email.Migrations.EmailChannelFeatureDependenciesMigrations` | Omnichannel.Messaging.Email | New | 1 | - |
| `CrestApps.OrchardCore.Omnichannel.Messaging.Email.Migrations.EmailDeliverabilityMigrations` | Omnichannel.Messaging.Email | New | 4 | - |
| `CrestApps.OrchardCore.Omnichannel.Messaging.Migrations.MessagingEntryPointMigrations` | Omnichannel.Messaging | New | 2 | - |
| `CrestApps.OrchardCore.Omnichannel.Messaging.Migrations.MessagingMigrations` | Omnichannel.Messaging | New | 10 | - |
| `CrestApps.OrchardCore.Omnichannel.Messaging.Migrations.MessagingPermissionMigrations` | Omnichannel.Messaging | New | 1 | - |
| `CrestApps.OrchardCore.Omnichannel.Messaging.Migrations.MessagingRoutingRuleIndexMigrations` | Omnichannel.Messaging | New | 1 | - |
| `CrestApps.OrchardCore.Omnichannel.Migrations.OmnichannelContactCommunicationPreferenceIndexMigrations` | Omnichannel | Same | 3 | 2 |
| `CrestApps.OrchardCore.Omnichannel.Migrations.OmnichannelMessageIndexMigrations` | Omnichannel | Same | 5 | 1, 2, 3, 4 |
| `CrestApps.OrchardCore.Omnichannel.Sms.Migrations.OminchannelActivityAIChatSessionIndexMigrations` | Omnichannel.Sms | Same | 1 | - |
| `CrestApps.OrchardCore.OpenAI.Azure.Migrations.AzureOpenAIDataSourceMetadataMigrations` | OpenAI.Azure | Same | 3 | - |
| `CrestApps.OrchardCore.OpenAI.Azure.Migrations.AzureOpenAIFeatureMigrations` | OpenAI.Azure | Same | 1 | - |
| `CrestApps.OrchardCore.OpenAI.Azure.Migrations.AzureOpenAIOwnDataAIDataSourceMigrations` | OpenAI.Azure | Same | 5 | - |
| `CrestApps.OrchardCore.Orders.Dashboard.Migrations.OrderReportWidgetMigrations` | Orders | New | 1 | - |
| `CrestApps.OrchardCore.Orders.Dashboard.SalesSummaryWidgetMigrations` | Orders | New | 1 | - |
| `CrestApps.OrchardCore.Orders.Migrations.GiftCardMigrations` | Orders | New | 2 | - |
| `CrestApps.OrchardCore.Orders.Migrations.OrderMigrations` | Orders | New | 7 | - |
| `CrestApps.OrchardCore.Orders.Migrations.OrderReturnMigrations` | Orders | New | 3 | - |
| `CrestApps.OrchardCore.Orders.Migrations.UnpaidOrderBudgetsMigrations` | Orders | New | 1 | - |
| `CrestApps.OrchardCore.Outreach.Migrations.OutreachMigrations` | Outreach | New | 1 | - |
| `CrestApps.OrchardCore.PaymentAuthorizations.Migrations.PaymentAuthorizationsMigrations` | PaymentAuthorizations | New | 1 | - |
| `CrestApps.OrchardCore.Payroll.Migrations.CanadaTaxFormsMigrations` | Payroll | New | 1 | - |
| `CrestApps.OrchardCore.Payroll.Migrations.GarnishmentsMigrations` | Payroll | New | 2 | - |
| `CrestApps.OrchardCore.Payroll.Migrations.PaySetupMigrations` | Payroll | New | 2 | - |
| `CrestApps.OrchardCore.Payroll.Migrations.PayrollMigrations` | Payroll | New | 12 | - |
| `CrestApps.OrchardCore.Payroll.Migrations.PayrollMultipleEmployersMigrations` | Payroll | New | 1 | - |
| `CrestApps.OrchardCore.Payroll.Migrations.PayrollReportWidgetMigrations` | Payroll | New | 1 | - |
| `CrestApps.OrchardCore.Payroll.Migrations.UnitedStatesTaxFormsMigrations` | Payroll | New | 1 | - |
| `CrestApps.OrchardCore.PhoneNumbers.Verifications.Migrations.PhoneNumberVerificationsMigrations` | PhoneNumbers.Verifications | Same | 3 | - |
| `CrestApps.OrchardCore.Plaid.Migrations.PlaidMigrations` | Plaid | New | 1 | - |
| `CrestApps.OrchardCore.PointOfSale.Migrations.PosMigrations` | PointOfSale | New | 4 | - |
| `CrestApps.OrchardCore.Products.Feeds.Migrations.ProductFeedMigrations` | Products | New | 1 | - |
| `CrestApps.OrchardCore.Products.Migrations.CurrencyMigrations` | Products | New | 1 | - |
| `CrestApps.OrchardCore.Products.Migrations.ProductBundleMigrations` | Products | New | 1 | - |
| `CrestApps.OrchardCore.Products.Migrations.ProductListingMigrations` | Products | New | 1 | - |
| `CrestApps.OrchardCore.Products.Migrations.ProductPartMigrations` | Products | New | 1 | - |
| `CrestApps.OrchardCore.Products.Migrations.ProductSkuMigrations` | Products | New | 1 | - |
| `CrestApps.OrchardCore.Proposals.Migrations.ProposalMigrations` | Proposals | New | 1 | - |
| `CrestApps.OrchardCore.Receipts.Migrations.ReceiptsBusinessDocumentsFeatureMigrations` | Receipts | New | 1 | - |
| `CrestApps.OrchardCore.Reports.Designer.Migrations.ReportDesignHistoryMigrations` | Reports | New | 2 | - |
| `CrestApps.OrchardCore.Reports.Designer.Migrations.ReportGroupMigrations` | Reports | New | 1 | - |
| `CrestApps.OrchardCore.Reports.Designer.Migrations.ReportViewSnapshotMigrations` | Reports | New | 1 | - |
| `CrestApps.OrchardCore.Reports.Subscriptions.Services.ReportSubscriptionMigrations` | Reports | New | 1 | - |
| `CrestApps.OrchardCore.Reports.Widgets.Migrations.ReportDesignWidgetMigrations` | Reports | New | 1 | - |
| `CrestApps.OrchardCore.Reports.Widgets.Migrations.ReportWidgetMigrations` | Reports | New | 1 | - |
| `CrestApps.OrchardCore.Reviews.Migrations.ReviewMigrations` | Reviews | New | 2 | - |
| `CrestApps.OrchardCore.Reviews.Migrations.ReviewReportWidgetMigrations` | Reviews | New | 1 | - |
| `CrestApps.OrchardCore.Roles.Migrations.RolePickerMigrations` | Roles | Same | 1 | - |
| `CrestApps.OrchardCore.Scheduling.Migrations.SchedulingMigrations` | Scheduling | New | 3 | - |
| `CrestApps.OrchardCore.Seo.Migrations.SchemaOrgPartMigrations` | Seo | New | 1 | - |
| `CrestApps.OrchardCore.Seo.Migrations.SearchOptimizationPartMigrations` | Seo | New | 1 | - |
| `CrestApps.OrchardCore.Seo.Migrations.SeoPageAuditMigrations` | Seo | New | 1 | - |
| `CrestApps.OrchardCore.ServiceLevels.Migrations.ServiceLevelsMigrations` | ServiceLevels | New | 1 | - |
| `CrestApps.OrchardCore.Shipping.Migrations.ShippingMigrations` | Shipping | New | 2 | - |
| `CrestApps.OrchardCore.Shipping.Migrations.ShippingReportWidgetMigrations` | Shipping | New | 1 | - |
| `CrestApps.OrchardCore.Signatures.Migrations.SignaturesMigrations` | Signatures | New | 2 | - |
| `CrestApps.OrchardCore.Skills.IssuedCertificates.Migrations.CertificateTemplateMigrations` | Skills | New | 1 | - |
| `CrestApps.OrchardCore.Skills.Migrations.SkillsMigrations` | Skills | New | 6 | - |
| `CrestApps.OrchardCore.Staff.Migrations.StaffMigrations` | Staff | New | 1 | - |
| `CrestApps.OrchardCore.Stripe.Migrations.StripePartyCustomerMigrations` | Stripe | New | 1 | - |
| `CrestApps.OrchardCore.Stripe.Migrations.StripeWebhookMigrations` | Stripe | New | 1 | - |
| `CrestApps.OrchardCore.Subscriptions.Migrations.InstallmentPlanMigrations` | Subscriptions | New | 3 | - |
| `CrestApps.OrchardCore.Subscriptions.Migrations.SubscriptionEntitlementPartMigrations` | Subscriptions | New | 1 | - |
| `CrestApps.OrchardCore.Subscriptions.Migrations.SubscriptionPartMigrations` | Subscriptions | New | 1 | - |
| `CrestApps.OrchardCore.Subscriptions.Migrations.SubscriptionRecordMigrations` | Subscriptions | New | 2 | - |
| `CrestApps.OrchardCore.Subscriptions.Migrations.SubscriptionReportWidgetMigrations` | Subscriptions | New | 1 | - |
| `CrestApps.OrchardCore.Subscriptions.Migrations.SubscriptionSummaryWidgetMigrations` | Subscriptions | New | 1 | - |
| `CrestApps.OrchardCore.Subscriptions.Migrations.TenantOnboardingMigrations` | Subscriptions | New | 3 | - |
| `CrestApps.OrchardCore.Subscriptions.Migrations.TenantProvisioningJobMigrations` | Subscriptions | New | 1 | - |
| `CrestApps.OrchardCore.Surveys.Migrations.SurveyAnonymityMigrations` | Surveys | New | 1 | - |
| `CrestApps.OrchardCore.Surveys.Migrations.SurveyAnswerIndexMigrations` | Surveys | New | 1 | - |
| `CrestApps.OrchardCore.Surveys.Migrations.SurveyContentSanitizingMigrations` | Surveys | New | 1 | - |
| `CrestApps.OrchardCore.Surveys.Migrations.SurveyCountersMigrations` | Surveys | New | 1 | - |
| `CrestApps.OrchardCore.Surveys.Migrations.SurveyEmbeddingMigrations` | Surveys | New | 1 | - |
| `CrestApps.OrchardCore.Surveys.Migrations.SurveyReportWidgetMigrations` | Surveys | New | 1 | - |
| `CrestApps.OrchardCore.Surveys.Migrations.SurveysMigrations` | Surveys | New | 13 | - |
| `CrestApps.OrchardCore.Surveys.Migrations.SurveysRuntimeMigrations` | Surveys | New | 1 | - |
| `CrestApps.OrchardCore.Taxation.Migrations.EFilingMigrations` | Taxation | New | 1 | - |
| `CrestApps.OrchardCore.Taxation.Migrations.IncomeTaxMigrations` | Taxation | New | 1 | - |
| `CrestApps.OrchardCore.Taxation.Migrations.TaxCalculationSettingsMigrations` | Taxation | New | 1 | - |
| `CrestApps.OrchardCore.Taxation.Migrations.TaxFormMigrations` | Taxation | New | 1 | - |
| `CrestApps.OrchardCore.Taxation.Migrations.TaxReturnsMigrations` | Taxation | New | 2 | - |
| `CrestApps.OrchardCore.Taxation.Migrations.TaxTypeMigrations` | Taxation | New | 2 | - |
| `CrestApps.OrchardCore.Taxation.Migrations.TaxationPartMigrations` | Taxation | New | 1 | - |
| `CrestApps.OrchardCore.Teams.Migrations.TeamsMigrations` | Teams | New | 1 | - |
| `CrestApps.OrchardCore.Telephony.Migrations.SoftPhoneWidgetMigrations` | Telephony | New | 1 | - |
| `CrestApps.OrchardCore.Telephony.Migrations.TelephonyCostSettingsMigrations` | Telephony | New | 1 | - |
| `CrestApps.OrchardCore.Telephony.Migrations.TelephonyExtensionIndexMigrations` | Telephony | New | 2 | - |
| `CrestApps.OrchardCore.Telephony.Migrations.TelephonyInteractionMigrations` | Telephony | Same | 4 | 1, 2, 3 |
| `CrestApps.OrchardCore.Telephony.Migrations.TelephonyUserConnectionIndexMigrations` | Telephony | New | 1 | - |
| `CrestApps.OrchardCore.Telnyx.Migrations.TelnyxAgentCredentialMigrations` | Telnyx | New | 1 | - |
| `CrestApps.OrchardCore.Telnyx.Migrations.TelnyxRecordingIngestJobMigrations` | Telnyx | New | 1 | - |
| `CrestApps.OrchardCore.TenantHierarchy.Migrations.ChildTenantMigrations` | TenantHierarchy | New | 1 | - |
| `CrestApps.OrchardCore.TenantHierarchy.Migrations.ParentTenantMigrations` | TenantHierarchy | New | 3 | - |
| `CrestApps.OrchardCore.Theming.Migrations.ThemeSchemeMigrations` | Theming | New | 1 | - |
| `CrestApps.OrchardCore.Tickets.Migrations.TicketAccountMigrations` | Tickets | New | 1 | - |
| `CrestApps.OrchardCore.Tickets.Migrations.TicketAgreementCoverageMigrations` | Tickets | New | 1 | - |
| `CrestApps.OrchardCore.Tickets.Migrations.TicketFormMigrations` | Tickets | New | 1 | - |
| `CrestApps.OrchardCore.Tickets.Migrations.TicketsMigrations` | Tickets | New | 20 | - |
| `CrestApps.OrchardCore.TimeTracker.Migrations.TimeTrackerMigrations` | TimeTracker | New | 2 | - |
| `CrestApps.OrchardCore.TimeZones.Migrations.TimeZoneMapMigrations` | TimeZones | Same | 1 | - |
| `CrestApps.OrchardCore.Timeline.Migrations.TimelineMigrations` | Timeline | New | 3 | - |
| `CrestApps.OrchardCore.Transactions.Migrations.PaymentTermMigrations` | Transactions | New | 1 | - |
| `CrestApps.OrchardCore.Transactions.Migrations.TransactionMigrations` | Transactions | New | 7 | - |
| `CrestApps.OrchardCore.Users.Migrations.CohortsMigrations` | Users | New | 1 | - |
| `CrestApps.OrchardCore.Users.Migrations.UserFullNameMigrations` | Users | Same | 1 | - |
| `CrestApps.OrchardCore.Waivers.Migrations.WaiversMigrations` | Waivers | New | 1 | - |
| `CrestApps.OrchardCore.Wizard.Core.Migrations.WizardMigrations` | Wizard | New | 2 | - |
| `CrestApps.OrchardCore.Wizard.Migrations.WizardPartMigrations` | Wizard | New | 1 | - |
| `CrestApps.OrchardCore.WorkOrders.Migrations.ServiceAgreementsMigrations` | WorkOrders | New | 3 | - |
| `CrestApps.OrchardCore.WorkOrders.Migrations.WorkOrdersMigrations` | WorkOrders | New | 6 | - |
| `CrestApps.OrchardCore.Workforce.ContactCenter.Migrations.AdherenceMigrations` | Workforce.ContactCenter | New | 1 | - |
| `CrestApps.OrchardCore.Workforce.ContactCenter.Migrations.ContactCenterTimeTrackerMigrations` | Workforce.ContactCenter | New | 1 | - |
| `CrestApps.OrchardCore.Workforce.ContactCenter.Migrations.ForecastingMigrations` | Workforce.ContactCenter | New | 2 | - |
| `CrestApps.OrchardCore.Workforce.ContactCenter.Migrations.IntradayMigrations` | Workforce.ContactCenter | New | 1 | - |
| `CrestApps.OrchardCore.Workforce.Migrations.LaborRulesMigrations` | Workforce | New | 1 | - |
| `CrestApps.OrchardCore.Workforce.Migrations.PortalMigrations` | Workforce | New | 5 | - |
| `CrestApps.OrchardCore.Workforce.Migrations.ShiftPlanningMigrations` | Workforce | New | 2 | - |
| `CrestApps.OrchardCore.Workforce.Migrations.TimeClockMigrations` | Workforce | New | 4 | - |
| `CrestApps.OrchardCore.Workforce.Migrations.TimeOffMigrations` | Workforce | New | 2 | - |
| `CrestApps.OrchardCore.Workforce.Migrations.TimeOffTimeTrackerMigrations` | Workforce | New | 1 | - |
| `CrestApps.OrchardCore.Workforce.Migrations.WorkforceMigrations` | Workforce | New | 4 | - |
