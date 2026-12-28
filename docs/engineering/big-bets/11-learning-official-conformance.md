# 11. Learning passes the official conformance tests

Status: plan, not started (2026-12-28). Nothing described under "Work" is built. Checked against `main` at 159a3d2b. Open pull requests that touch the same files: PR #1706 (background tasks become jobs, `SigningKeys`, Learning) and PR #1319 (Learning startup files and the External Tools list), both at their heads on that date.

This project takes the standards the learning modules already implement (SCORM 1.2 and 2004, xAPI, cmi5, LTI Advantage, Open Badges 3.0, QTI) and proves each one with the official test for it, fixes what fails, builds the missing part (SCORM 2004 sequencing and navigation), and publishes an honest accessibility report. It is for site owners who are asked "does it pass?" by a school, an agency or a content vendor, and for the people who then run other vendors' packages and tools on the site. The maintainer's decision: agreed, implement it.

## Contents

1. [Outcome and limits](#1-outcome-and-limits)
2. [What exists today](#2-what-exists-today)
3. [Gaps](#3-gaps)
4. [Definition of complete](#4-definition-of-complete)
5. [Design and where the code goes](#5-design-and-where-the-code-goes)
6. [Work](#6-work)
7. [Tests](#7-tests)
8. [Risks and the hardest part](#8-risks-and-the-hardest-part)
9. [What needs a person](#9-what-needs-a-person)
10. [Dependencies and shared work](#10-dependencies-and-shared-work)
11. [Open questions](#11-open-questions)
12. [Assumptions and what was not verified](#12-assumptions-and-what-was-not-verified)

## 1. Outcome and limits

**Outcome.** A results page in the documentation names, for each standard, the suite, its pinned version, the date, the score, and every exception with its reason. A CI lane reproduces every score that can be reproduced without an account. SCORM 2004 packages with several SCOs run with their sequencing rules. The products of LTI Advantage, Open Badges 3.0 and QTI are submitted for 1EdTech certification by a person.

**Three words, never mixed.** The documentation, the feature descriptions and the results page use them exactly:

| Word | Means | Who can say it |
| --- | --- | --- |
| "Passes X, version Y, on date Z" | Our own run of a public suite gave no failure. With failures left we say "passes n of m" and list them. | We can, with the log. |
| "Conformant" | The label the owner of the standard gives for its own test, under its own rules. | Only after the owner's rules are met (for SCORM and xAPI, ADL's; see section 9). |
| "Certified" | The owner checked the result and lists the product. | Only while the listing is live. 1EdTech certifications last one year and need membership. ADL no longer certifies SCORM. |

**Out of scope.**

- The site as an LTI tool, LTI 1.1, LTI Dynamic Registration and Proctoring. The [learning plan](../learning/lms-plan.md) already leaves them out.
- Open Badges host and displayer roles (keeping or showing credentials other issuers made), Open Badges 2.0, CLR 2.0.
- QTI delivery of adaptive items, item templates and portable custom interactions, unless the certification level chosen in 11-P7-1 needs them.
- AICC, Common Cartridge, Caliper, OneRoster, CASE.
- The accessibility of a package's own content. Its author owns that. The frame, the controls and the messages around it are ours.
- Running the hosted product, selling it and moving Moodle sites (project 05).

## 2. What exists today

How it was checked: every file below was opened at 159a3d2b, and the statements about the suites come from reading the suites' own source at the commits in section 5.2. Nothing was run. "Predicted" always means read from both sides, not measured.

| Area | What it does | Files |
| --- | --- | --- |
| SCORM manifest | Reads SCORM 1.2 and SCORM 2004; the edition comes from `schemaversion`, and "CAM 1.3" and the 2nd Edition are treated as the 3rd. Keeps a flat list of SCOs and the count of assets; a SCORM package whose items are all assets is refused (`NoSco`). From `imsss:sequencing` it keeps the objective ids, the primary objective's minimum normalized measure and the attempt duration limit. Control modes, sequencing rules, rollup rules, randomization, delivery controls, objective maps, `adlseq`, `adlnav` and `adlcp:data` are not read; `HasSequencing` records only that some are there. | [`ScormManifestParser.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Packages.Core/Scorm/ScormManifestParser.cs), [`ScormManifest.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Packages.Core/Scorm/ScormManifest.cs) |
| SCORM run time | The complete 1.2 and 2004 data models, API functions and error codes, in C# and again in the frame script. The server replays every value. Only the first SCO is ever launched, for 1.2 too. `adl.nav.request` is checked and stored, `adl.nav.request_valid.*` answers `unknown`, `adl.data._count` answers 0. | [`Scorm2004DataModel.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Packages.Core/Scorm/Scorm2004DataModel.cs), [`Scorm12DataModel.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Packages.Core/Scorm/Scorm12DataModel.cs), [`scorm2004-api.js`](../../../src/Modules/CrestApps.OrchardCore.Learning.Packages/Runtime/scorm2004-api.js), [`scorm12-api.js`](../../../src/Modules/CrestApps.OrchardCore.Learning.Packages/Runtime/scorm12-api.js) |
| SCORM state | One `PackageRuntimeState` per enrollment and package item, with one `Scorm2004Cmi`; at most 1 MB; one lock per enrollment and item; attempts and grading method set by the author. | [`PackageRuntimeState.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Learning.Packages.Abstractions/Models/PackageRuntimeState.cs), [`PackageRuntimeService.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Packages.Core/Services/PackageRuntimeService.cs), [`PackageAttempts.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Packages.Core/Services/PackageAttempts.cs) |
| Player | One frame, opaque origin or a package content host; talks by `postMessage`; reloads the page when the SCO finishes. No menu, no Continue or Previous. | [`learning-package-player.js`](../../../src/Modules/CrestApps.OrchardCore.Learning.Packages/Assets/js/learning-package-player.js), [`_PackagePanel.cshtml`](../../../src/Modules/CrestApps.OrchardCore.Learning.Packages/Views/Shared/_PackagePanel.cshtml) |
| xAPI LRS | Statements (PUT, POST, GET with every 1.0.3 filter, `more`, voiding, attachments in `multipart/mixed`, signed statements), state, activity and agent profiles with ETags, activities, agents, about, HEAD, consistent-through header. Versions 1.0 to 1.0.3; `2.0.0` is refused with 400. HTTP Basic or bearer, never the cookie. The alternate request syntax works for writes and is refused for GET and HEAD on purpose. | [`XapiEndpointHandler.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Xapi.Core/Services/XapiEndpointHandler.cs), [`XapiStatementsResource.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Xapi.Core/Services/XapiStatementsResource.cs), [`XapiDocumentsResource.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Xapi.Core/Services/XapiDocumentsResource.cs), [`XapiHttp.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Xapi.Core/Http/XapiHttp.cs), [`XapiStatementValidator.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Xapi.Core/Validation/XapiStatementValidator.cs) |
| cmi5 (LMS side) | Course structure import from a `.zip`; launch with `endpoint`, `fetch`, `registration`, `activityId`, `actor`; one-time fetch URL; `LMS.LaunchData`; learner preferences; `launched`, `abandoned` (at the next launch) and `satisfied`; the statement order rules; moveOn. Import takes `https` AU addresses only. Launch modes Normal and Review. `waived` exists only as a constant. | [`Cmi5CourseParser.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Packages.Core/Cmi5/Cmi5CourseParser.cs), [`Cmi5LaunchService.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Packages.Core/Cmi5/Cmi5LaunchService.cs), [`Cmi5Progress.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Packages.Core/Cmi5/Cmi5Progress.cs), [`Cmi5Rules.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Packages.Core/Cmi5/Cmi5Rules.cs) |
| LTI Advantage | The site is a **platform** only: LTI 1.3 Core launch in a new window, Deep Linking 2.0 (`ltiResourceLink` items), Names and Role Provisioning 2.0, Assignment and Grade Services 2.0, client assertions on the OpenID server's token endpoint, rotated RS256 platform keys at `/learning/lti/jwks`. | [`LtiAuthorizationService.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Lti.Core/Launch/LtiAuthorizationService.cs), [`LtiClaims.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Lti.Core/Launch/LtiClaims.cs), [`LtiServicesController.cs`](../../../src/Modules/CrestApps.OrchardCore.Learning.Lti/Controllers/LtiServicesController.cs), [`LtiAgsRules.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Lti.Core/Services/Ags/LtiAgsRules.cs), [`LtiClientAssertionHandler.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Lti.Core/Services/LtiClientAssertionHandler.cs) |
| Open Badges 3.0 | **Issuer** only: an `OpenBadgeCredential` on VC 2.0, proof as a compact JWS (RS256, `kid` is the key's address), Bitstring Status List for revocation, public issuer, achievement, key and status addresses, a verification page for the site's own credentials. No Data Integrity proof, no baked images, no host API. | [`OpenBadgeCredentialBuilder.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Credentials.Core/OpenBadges/OpenBadgeCredentialBuilder.cs), [`CredentialJws.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Credentials.Core/OpenBadges/CredentialJws.cs), [`CredentialEndpointsController.cs`](../../../src/Modules/CrestApps.OrchardCore.Learning.Credentials/Controllers/CredentialEndpointsController.cs), [`SigningKeyRing.cs`](../../../src/Core/CrestApps.OrchardCore.SigningKeys.Core/Services/SigningKeyRing.cs) |
| QTI | **Import only**, into question banks, as a feature of **Surveys** (`CrestApps.OrchardCore.Surveys.Qti`), not of Learning Assessments as the learning plan still says. Reads 2.x (any `imsqti_v2p*` namespace) and 3.0 items. Eight interactions: choice, text entry, extended text, match, associate, order, gap match, inline choice. Everything else is refused item by item with a named reason. | [`QtiItemParser.cs`](../../../src/Core/CrestApps.OrchardCore.Surveys.Core/Qti/QtiItemParser.cs), [`QtiReader.cs`](../../../src/Core/CrestApps.OrchardCore.Surveys.Core/Qti/QtiReader.cs), [`QtiRefusals.cs`](../../../src/Core/CrestApps.OrchardCore.Surveys.Core/Qti/QtiRefusals.cs), [`QtiStartup.cs`](../../../src/Modules/CrestApps.OrchardCore.Surveys/QtiStartup.cs) |
| Accessibility checks | A repeatable DOM check of the WCAG 2.2 AA rules a script can decide, written for this repository; its own summary says there is no axe engine. No journey in the site browser suite opens a learning page: `tests/CrestApps.OrchardCore.PlaywrightTests` has no Learning folder and `SiteFixture.Features` has no learning feature. | [`AccessibilityChecker.cs`](../../../tests/CrestApps.OrchardCore.Testing.Playwright/AccessibilityChecker.cs), [`SiteFixture.cs`](../../../tests/CrestApps.OrchardCore.PlaywrightTests/Infrastructure/SiteFixture.cs) |
| Existing tests | Unit tests for every area above, one-tenant integration tests over HTTP, vitest for the frame scripts. All were written by the people who wrote the code, from their reading of the specifications. | [`LearningPackagesTests.cs`](../../../tests/CrestApps.OrchardCore.Learning.IntegrationTests/LearningPackagesTests.cs), [`LearningRecordStoreTests.cs`](../../../tests/CrestApps.OrchardCore.Learning.IntegrationTests/LearningRecordStoreTests.cs), [`LearningCmi5Tests.cs`](../../../tests/CrestApps.OrchardCore.Learning.IntegrationTests/LearningCmi5Tests.cs), [`LtiServicesTests.cs`](../../../tests/CrestApps.OrchardCore.Learning.IntegrationTests/LtiServicesTests.cs) |

No conformance suite of any standard has been run. The learning plan (section 19, "Conformance" in slices 1 to 6) and the module pages say so.

## 3. Gaps

- **G1. No baseline.** No official suite has run, so nobody knows the real score. (Learning plan, section 19; [`learning-packages.md`](../../../src/CrestApps.Docs/docs/modules/learning-packages.md), "Conformance testing".)
- **G2. SCORM 2004 sequencing and navigation do not exist.** ADL's 4th Edition LMS test has 189 test packages; 186 have more than one item, and only the first SCO launches. Of the three with one item, SX-08a has only an asset, so import refuses it; CM-11 and SX-08b launch, but CM-11 reads a shared objective on its second launch and both ask questions about navigation controls the player does not have. Predicted: 0 of 189 pass.
- **G3. SCORM 1.2 packages with several SCOs play only their first.** Same cause, no navigation between SCOs.
- **G4. State has one slot per package.** `PackageRuntimeState` holds one SCO's data, so several activities, suspended activities, and objectives shared between them have nowhere to live.
- **G5. Suspend data of the 3rd Edition is capped at 4,000 characters** (`Scorm2004DataModel.SuspendDataLength` and the same line in the frame script). Secondary sources give 64,000 for the 3rd and 4th Editions and 4,000 for the 2nd. To confirm against the 3rd Edition Run-Time Environment book, then fix.
- **G6. xAPI 2.0 is refused.** The current LRS suite defaults to 2.0.0. Against that profile almost every test fails today on the version header alone.
- **G7. One xAPI 1.0.3 requirement is refused on purpose.** The suite's XAPI-00148 test posts `?method=GET`; the LRS answers 400 so a form on another page can never render an answer on the site's origin. The requirement and the protection need one design that meets both.
- **G8. cmi5 statements the LMS writes and accepts differ from the test's expectations.** Read against CATAPULT's LMS test: `launched` has no `masteryscore` extension (9.6.3.2-1), and `launchurl` holds the AU's relative URL where the test compares domain and path with the real launch URL (9.6.3.4-1); `satisfied` is also written for each AU, has no `definition.type` for the block and course and no session id (9.3.9); a `NotApplicable` AU is satisfied after the launch rather than when the registration is made (9.6.1.1-3). `Cmi5Rules` refuses `passed` without a score when the AU has a mastery score; the score is optional in the specification (9.5.1), and test 001 sends exactly that. In the other direction, tests 005-1 and 005-2 send more than 50 statements and requests an LMS must refuse, and `Cmi5Rules` holds only part of those format and order rules: for example `duration` is not required (9.5.4.1), a second `failed` or a `passed` after `failed` is not refused in the same session (9.3.0.0-2, 9.3.0.0-3), and the learner preferences document is not checked for its form (11.0.0.0-5). The learning plan lists some of these as open questions; the specification and the test answer them.
- **G9. cmi5 import is narrower than the test.** A bare `cmi5.xml` (no `.zip`) is refused, though test 101 needs it; the more than 1,000 AUs of test 101 also have `http` addresses, which import refuses on purpose; objectives in the structure are not read (201-4, 205-2); an AU URL that already carries a launch parameter is accepted (204). Today the negative `.xml` tests "pass" only because every `.xml` is refused.
- **G10. No Browse launch mode, no way to abandon a session or waive an AU.** The first is in the required part of the cmi5 test, the other two in its optional part.
- **G11. LTI, Open Badges and QTI were only checked by tools written here.** No other implementation has talked to them. The learning plan lists the rules its authors were unsure of; each needs an answer from the certification guides.
- **G12. The Open Badges status list has no proof unless the client asks for a JWT.** The credential names the list's address, a plain request gets JSON-LD without a proof, and 1EdTech's public validator requires one.
- **G13. QTI import has no agreed target.** The certification levels (Basic, Advanced) and what "import" must accept were not readable from here. In 1EdTech's public examples, 57 items sit in the version 3 `items` package and 29 of them use exactly one of our eight interactions without being adaptive or templated, so 29 is the most that can import as questions today. The examples also cannot be used freely: see section 5.2.
- **G14. Learning pages have no accessibility journey, no second engine, no test with assistive technology and no report.**
- **G15. Nothing stops a claim from drifting.** A page could say "certified" or "conformant" without a run behind it, and a passing standard could regress unnoticed.

## 4. Definition of complete

- **A1.** The baseline is public before any product change: one row per suite with the suite's commit, the site's commit (159a3d2b or its successor without product changes), the number passed and failed, and the log as a CI artifact. Checked by the reviewer of 11-P0-9.
- **A2.** The ADL LRS suite at its pinned commit reports 0 failures for `-x 1.0.3` and 0 failures for `-x 2.0.0`, in CI, with attachments, signed statements and concurrency included.
- **A3.** CATAPULT's LMS test reports 0 failures in `package.js` (2 valid and 19 invalid packages) and `runtime.js`, with waive and abandon turned on. If question 8 is answered no, 101 is the one published exception.
- **A4.** All 189 packages of ADL's SCORM 2004 4th Edition LMS test pass twice: as a trace against the sequencing engine, and in a browser through the import page and the player. The count is asserted, so a skipped package fails the run.
- **A5.** For the parts ADL's packages do not reach (selection and randomization, the 2nd and 3rd Edition differences), hand-written traces with a specification reference pass; and 10,000 generated activity trees with random requests give the same delivered activity as a second, independent engine, or the difference is explained in the test by a line of the sequencing book.
- **A6.** A SCORM 1.2 package with three SCOs can be played in any order, resumed and completed, on desktop and phone width. ADL's SCORM 1.2 LMS test packages pass in a runner adapted from 11-P0-12 if their licence and form allow it, else in a person's run.
- **A7.** Two independent LTI tool libraries complete launch, deep linking, roster and grade passback in CI. If question 1 is answered yes, a person's run of 1EdTech's platform suite passes every test of LTI 1.3 Core and the three services, and the product is listed.
- **A8.** 1EdTech's public validator reports VALID for the signed (JWT) form of a plain credential, one with an image, alignments and an expiry, and its status list; and reports a revoked credential as revoked. If question 1 is answered yes, a person's issuer certification is accepted.
- **A9.** Every item of our own QTI set (11-P0-6), and of the pinned 1EdTech example packages once their use is allowed, either imports and scores as its response processing says (three answers each: right, wrong, partly right), or is refused with its reason. Every item type of the certification level chosen in 11-P7-1 is in the first group.
- **A10.** On every learner page, the exam runner and the package player: 0 axe violations of WCAG 2.2 A and AA, 0 `PageAssert` findings, the main task done with the keyboard only at both widths, and the same task finished by a person who uses a screen reader every day. The accessibility report lists every criterion with "supports", "partially supports" or "does not support" and the known defects.
- **A11.** A site with learners in the middle of single-SCO packages is upgraded, and every learner resumes at the same place with the same score, status and course progress. Checked on S1's databases.
- **A12.** The largest ADL tree (T-01a, 42 items) needs under 100 ms of engine time per navigation request on a CI runner, and a runtime call reads and writes no more than the current activity, the tree state and the objectives it changed.
- **A13.** The conformance lane runs weekly and on request, a new failure fails it, and the results page is made from its output. No page, manifest or view says "certified" or "conformant" about these standards outside an allow-list that names the proof.

## 5. Design and where the code goes

### 5.1 Owners and reuse

| Concept | Owner (existing) | Reuse ladder step |
| --- | --- | --- |
| Activity tree, sequencing, navigation, shared data, objective store | Learning Packages (`.Core/Scorm/Sequencing`, new folder) | Extend. No new module: only SCORM has these rules, and cmi5 has none. |
| xAPI 2.0 | Learning Record Store | Extend `XapiStatementValidator`, `XapiHttp`, the resources. |
| cmi5 waive, abandon, Browse | Learning Packages, feature Learning cmi5 Packages | Extend. |
| Data Integrity proofs (if chosen) | Learning Digital Credentials; the key in `SigningKeys` | Add the missing algorithm to the owner of keys. |
| QTI | Surveys | Extend, and tell Surveys' maintainers: it has consumers outside Learning. |
| Axe engine | `CrestApps.OrchardCore.Testing.Playwright` | Add to the shared library, so every journey can use it. |
| Hosting a site for a suite | `OrchardTestHost` | Use. No other host. |
| Conformance runners | New test project `CrestApps.OrchardCore.Learning.ConformanceTests` | New, test only, never packed. |

### 5.2 Suites, how they run, and their licences

All commits were read on 2026-12-28.

| Suite | Pin | Licence | How it runs | In public CI? |
| --- | --- | --- | --- | --- |
| ADL LRS Conformance Test Suite, [adlnet/lrs-conformance-test-suite](https://github.com/adlnet/lrs-conformance-test-suite) (suite 2.0.0.1; 1.0.3.18 for the older profile) | `5bc232d3` | MIT | Node: `node bin/console_runner.js -e <endpoint> -a -u <id> -p <secret> -x 1.0.3` (or `2.0.0`), `-z` for failures only. It leaves its data in the LRS. | Yes |
| ADL CATAPULT, LMS test, [adlnet/CATAPULT](https://github.com/adlnet/CATAPULT) folder `lts` | `806c0baa` | Apache-2.0 | Node: build the packages with webpack, then `npx jest` with our `lms.custom.js`; needs Chromium. The `cts` folder tests content, not an LMS, so it is only useful for our own sample course. | Yes |
| ADL SCORM 2004 4th Edition Test Suite 1.1.1, [adlnet/SCORM-2004-4ed-Test-Suite](https://github.com/adlnet/SCORM-2004-4ed-Test-Suite) | `050f1b42` | Apache-2.0, stated in its README and in `CTS_Readme/licenseCopyright.html`; there is no `LICENSE` file | The original is a Java applet: Internet Explorer 8 or older and Java 6, tested on Windows XP and Vista. Its repository also holds the 189 manifests and 188 plain text test cases (`software_development/TestSuite/LMSRTE/Courses`). | The data, yes. The applet, no. |
| ADL SCORM 1.2 Conformance Test Suite 1.2.7 | not found on GitHub | unknown | Same applet generation. Moodle's developer page describes running it and its two LMS test courses. | Unknown until a person reads its licence |
| 1EdTech public validator, [1EdTech/digital-credentials-public-validator](https://github.com/1EdTech/digital-credentials-public-validator) | `a706ac66` | Apache-2.0 | Java 17 and Maven; web app with an API, and a Dockerfile. It fetches keys and status lists over HTTP. | Yes |
| 1EdTech QTI examples, [1EdTech/qti-examples](https://github.com/1EdTech/qti-examples) (2.2 and 3.0; not the certification set) | `7cde716e` | Restricted. Its NOTICE makes the 3.0 examples available "to IMS Members for the sole purpose of developing end-user products" and forbids relicensing them; its README names 1EdTech's specification document licence, which could not be opened | Import each package. | No, and not privately either, until 1EdTech answers in writing or the maintainer is a member (section 9). Our own items stand in (11-P0-6) |
| 1EdTech certification suites for LTI Advantage platforms, Open Badges 3.0 issuers and QTI 3 | hosted by 1EdTech | members only | A person runs them against a public test site. | No |
| W3C VC Data Model 2.0 tests, [w3c/vc-data-model-2.0-test-suite](https://github.com/w3c/vc-data-model-2.0-test-suite) | `62836458` | W3C test suite and 3-clause BSD | Needs issuer and verifier HTTP endpoints we do not offer. | Not used; reconsider only with 11-P6-3 |
| axe-core 4.14.1 | npm | MPL-2.0 | Injected by Playwright. | Yes |
| Second sequencing engine: scorm-again 3.9.4 | npm | MIT | Runs in Node beside our engine for comparison. Its code is never copied. | Yes |
| Independent LTI tools: PyLTI1p3 2.0.0, ltijs 7.0.7 | PyPI, npm | MIT, Apache-2.0 | A small tool on each, in a container. ltijs needs Node 24 and MongoDB. | Yes |

Suites whose licence allows it are cloned by commit in CI, checked against the pinned hash, and run with no secret in the environment. Nothing from them is committed. Their dependencies are old (the LRS suite uses Mocha 1 and the LMS test Puppeteer 10), so they run in a container without access to the repository's token.

### 5.3 The conformance test project

`tests/CrestApps.OrchardCore.Learning.ConformanceTests` (xunit v3) hosts one tenant with `OrchardTestHost`, starts a suite as a child process or a container, reads its machine output, and writes one `ConformanceReport` per suite: suite, commit, site commit, date, passed, failed, skipped, and each failing test's id. A folder `expected-failures/` holds one text file per suite with a test id and a reason per line.

- A failure that is not in the file fails the test. An entry that now passes also fails it, so the list can only shrink.
- Tests skip without `CRESTAPPS_CONFORMANCE_SUITES` (a folder with the pinned clones), as browser tests skip without a browser; CI sets it and requires it.
- Test-only shortcuts, such as creating a learner and a course item for an imported package, are services in the test project run through `InTenantAsync`. No conformance endpoint is added to a module.

New workflow `.github/workflows/learning_conformance.yml`: weekly, by hand, on a pull request with the label `learning-conformance`, and on a pull request that changes a learning, Surveys QTI or signing keys project. Linux only. It is not part of the Merge gate until its flakiness is known from four weekly runs; then the reviewer of 11-P9-2 decides.

### 5.4 SCORM sequencing: a server engine, pure, in C#

**Decision.** The sequencing engine runs on the server. The browser only shows what the server decided.

- The server already replays every value and trusts none from the browser; the choice of the next activity is part of the same record.
- State must survive a closed browser, another device and a second session. The server holds it anyway.
- Global objectives join activities, packages and courses of one learner. Only the server sees them all.
- One implementation, tested without a browser against 189 packages in seconds.

Rejected: an engine in the frame script (a third copy of the rules after the data model's two, and state the learner can edit); a third-party engine as the product's engine (another language and state format in the middle of the record path; kept as a second opinion in tests); buying a hosted player (sends learner data away).

The cost of a server engine: `GetValue('adl.nav.request_valid.…')` must answer at once. The server therefore sends a table of valid requests with each launch and each commit answer, and the frame script reads that table. Only four of ADL's packages read these elements (CM-03a, CM-04b, DMI, SX-02), so 11-P4-10 proves whether a table refreshed on commit is enough. If a package expects a value that depends on data not yet committed, the script commits first.

**Types** (`Learning.Packages.Core/Scorm/Sequencing`, all pure except the store):

```
ActivityTree        // immutable, from the manifest: activities, control modes, rules, objectives, maps, limits, delivery controls
SequencingState     // tracking model of one attempt on the tree, current and suspended activity
SequencingEngine.Process(ActivityTree, SequencingState, NavigationRequest, SequencingContext) -> SequencingOutcome
SequencingOutcome   // new state, activity to deliver or end of session, sequencing exception code, valid requests, table of contents
SequencingContext   // the ending SCO's data, global objectives, UTC time, random source
```

Each process of the sequencing book's pseudo-code is one method that carries the process id in its summary, so a reviewer can lay the book beside the code. The groups are: overall sequencing (OP.1); navigation (NB.2.1); termination (TB.2.1 to TB.2.3); rollup (RB.1.1 to RB.1.5); selection and randomization (SR.1, SR.2); sequencing requests (SB.2.1 to SB.2.13); delivery (DB.1.1, DB.2, DB.2.1); utility (UP.1 to UP.5). Ids other than OP.1, NB.2.1, RB.1.1.b and RB.1.5 are from memory: to confirm against Appendix C of the 4th Edition Sequencing and Navigation book, version 1.1, in 11-P3-1.

**The manifest is read from the stored package**, not copied into `LearningPackagePart`. The protected store keeps every accepted file, `imsmanifest.xml` included, and a stored file never changes. A `PackageStructureProvider` parses it once per file id and caches the tree. So packages imported before this work gain sequencing without a second import, and the content item does not grow.

**State.** Same collection, `LearningPackageRuntime`:

| Record | One per | Holds |
| --- | --- | --- |
| `PackageRuntimeState` (exists) | enrollment and package item | launch, sequence number, attempts, and the new `Sequencing` (tracking of every activity, current and suspended activity) |
| `PackageActivityRecord` (new) | enrollment, package item and activity | that SCO's `Scorm12Cmi` or `Scorm2004Cmi` |
| `LearnerObjectiveRecord` (new) | learner, scope and objective id | satisfied, measure, and the 4th Edition's scores, completion and progress |
| `PackageSharedDataRecord` (new) | learner, scope and data store id | the text of `adl.data.n.store` |

One record per SCO keeps each runtime call small: 42 activities with full suspend data would not fit in the present 1 MB state. The scope of an objective or a store is the learner on the whole tenant when the organization says it is global to the system, else the enrollment and package. Lock order: package runtime, then the learner's objectives, then the enrollment. Never another order.

**Existing learners.** A state without `Sequencing` is read as before. At the next launch its data moves to the activity named by `LaunchItemIdentifier`. A package with one SCO and no sequencing then behaves exactly as today, and a characterization test written before the engine proves it.

**Rollout.** Half an engine must never decide what a learner sees. `LearningPackageOptions` gets a `Sequencing` switch, off by default. While it is off, a SCORM 2004 package with several activities plays exactly as today. The conformance project and the new journeys turn it on. 11-P4-15 turns it on by default, for new attempts only, once all 189 packages are green. SCORM 1.2 has no sequencing rules, so its several SCOs ship in 11-P3-6 without the switch.

**Assets.** An activity can launch an asset, which has no run-time data of its own. It plays, and counts as the book says for content that never communicates (to confirm in 11-P3-1). SX-08a's page calls the API although its resource is an asset, so the runner shows whether the API must answer there.

**Editions.** The edition is a value on the tree, and each rule that differs asks it. Known differences, each to confirm: Jump, `adl.data`, objective map extensions, completion by measure as attributes with a progress weight, and three more `hideLMSUI` values are 4th Edition; 3rd Edition writes the completion threshold as text. The 2nd Edition runs on 3rd Edition rules with its shorter suspend data; the parser reports it as the 3rd today, so 11-P3-7 tells them apart.

### 5.5 How a navigation request travels

1. The learner presses **Continue**, or the SCO sets `adl.nav.request` and calls `Terminate`.
2. For a button, the player unloads the frame first and waits for the SCO's own `Terminate`, up to a short limit; some SCOs only terminate when they are unloaded (ADL tests this with three special SCOs). If both the SCO and the learner asked for something, the rule of the book decides which wins (to confirm in 11-P3-1).
3. The runtime call carries the values, `finish`, and the navigation request. It keeps today's sequence number, token and lock.
4. Under the lock the server replays the values, maps them to the tracking model, runs the engine, saves the state, records the result in Learning, and answers with the next launch (a new token bound to the activity), the end of the session, or a refusal with a plain message.
5. The player swaps the frame, updates the menu and moves focus to the new activity's heading. There is no full page load between activities.

The launch token gains the activity id as format `v3`; `v2` and `v1` tokens stay readable, as they did when the content host was added.

### 5.6 What a multi-activity package reports to the course

SCORM 2004: the root activity after rollup. Complete when its completion status is completed, passed or failed from its primary objective, score from its normalized measure times 100. SCORM 1.2 has no rollup, so the rule is ours and documented: complete when every SCO is completed or passed (or browsed), passed when none failed and at least one passed, score the average of the SCOs that have one. The author's completion mode, attempts and grading method keep working on that result, and it stays marked as reported by the browser.

One visible change: a SCO that never reports its status now counts as completed unless the manifest says content sets it, as the standard asks. It is in the changelog, and it applies to new attempts only.

### 5.7 xAPI: one endpoint, two versions

The version header chooses the rules of a request: 1.0.x or 2.0.x. Statements keep the version they were stored with. What a 1.0.3 client receives when a statement was stored as 2.0 (as stored, or without the 2.0 properties) is to confirm against the versioning clause of IEEE 9274.1.1-2023; the plan assumes as stored. cmi5 stays on 1.0.3.

**Alternate GET (G7).** Recommended: answer it for 1.0.x only, always as a download that cannot render: `Content-Disposition: attachment`, a `Content-Security-Policy` of `default-src 'none'; sandbox`, `nosniff`, `no-store`, JSON type. That meets the requirement and keeps the reason for the refusal. The security reviewer of 11-P1-2 decides; if they refuse, the test becomes a published exception and we do not claim a clean 1.0.3 run. 2.0 has no such syntax.

### 5.8 Open Badges proofs

What the certification guide accepts must be read first. A search summary of the [guide](https://www.imsglobal.org/spec/ob/v3p0/cert) (version 1.3, December 2025) names two embedded proofs, `eddsa-rdfc-2022` and `ecdsa-sd-2023`; that a plain RS256 JWT is accepted comes from secondary sources only. The public validator does accept RS256 JWTs (its `ExternalProofProbe`). So the plan starts with the JWT that exists and decides on more after the guide is read. A Data Integrity proof (`eddsa-rdfc-2022`) needs JSON-LD processing with pinned local contexts, RDF canonicalization and an Ed25519 key type in `SigningKeys`; it is 11-P6-3, done only if the guide or a real wallet needs it. If the guide does not accept the JWT, 11-P6-3 moves before 11-P6-2.

### 5.9 Results page and claims

`src/CrestApps.Docs/docs/modules/learning-conformance.md` is written from a results file the lane produces. It has one table per standard: suite, commit, date, passed, failed, exceptions with reasons, and the certification number once there is one. The QTI row says "our own items" until 1EdTech's examples may be used. For SCORM it says in words that our runner uses ADL's published packages and test cases, and is not ADL's program.

## 6. Work

Order: P0 first, and its results published. Then P1, P2, P3 to P4, P5, P6, P7 and P8 are independent of each other, except where an item says so. P9 closes.

### P0. Baseline before any change

Goal: a public score per standard for the unchanged build. Entry: none. No product code changes in this phase. Exit: the results page shows every row, and the expected-failures files equal the measured failures.

- [ ] **11-P0-1 Conformance test project and pinned suites** (size M)
  - Build: `tests/CrestApps.OrchardCore.Learning.ConformanceTests` with a `ConformanceSite` fixture on `OrchardTestHost` (all learning features, OpenID server with client credentials, an application for the LRS, a course, two learners, staff); `ConformanceReport`; the expected-failures reader; `tests/conformance/suites.json` with address, commit and licence per suite, and a script that clones and verifies them.
  - Checks: unit tests of the comparison: a new failure fails, a fixed entry fails, an unknown id fails, equal passes. A changed hash stops the script. Without the folder variable every test skips with its reason.
- [ ] **11-P0-2 xAPI baseline** (size S; needs 11-P0-1)
  - Build: run the LRS suite for 1.0.3 and 2.0.0 and turn its JSON log into a report. Rate limits stay off in the fixture, and a separate check records what happens with them on, because the suite sends more requests than a normal client.
  - Checks: the number of tests run is asserted for each profile. Predicted: XAPI-00148 fails for 1.0.3, and nearly all of 2.0.0 fails. A run with a wrong password must fail, or the harness is not checking.
- [ ] **11-P0-3 cmi5 baseline** (size M; needs 11-P0-1)
  - Build: `lms.custom.js` that calls a small HTTP adapter in the fixture (import a package into a new item, publish it, enroll the learner, launch an AU, read the LRS address and credential). The test hands over an actor and a launch mode of its own choice; the adapter maps the actor to a test learner, completes the enrollment to get Review, and reports Browse as not supported. `hasWaive` and `hasAbandon` answer false for now.
  - Checks: the run covers 2 valid and 19 invalid packages and the 13 required runtime packages. The report names each failing requirement id; compare with G8 and G9 and correct this plan where it was wrong.
- [ ] **11-P0-4 SCORM 2004 test case reader and packages** (size M; needs 11-P0-1)
  - Build: `AdlTestCase` reads ADL's `.properties` files (activity and visit order, `I`, `SET`, `GET`, expected value and error, user action, interface questions and answers) and ADL's own dictionary of their abbreviations (`Commands.properties`, read by `LMSParser.java`). A SCO page of ours that runs those commands with the API and reports the outcome replaces the applet pages when a package is zipped. ADL's applet archive (`LMSTest.jar`) and schemas stay out of the zip. The case becomes a list of steps that both a browser and, later, the engine can replay.
  - Checks: all 189 packages are zipped; 188 test cases parse with no unknown command; DDMa and DDMb share one case. A package zipped by the builder imports by hand.
- [ ] **11-P0-12 SCORM 2004 browser runner and baseline** (size M; needs 11-P0-4)
  - Build: a runner that imports each package, launches it as a learner and follows its steps: the SCO's commands, the control the learner presses, relaunches, and the interface questions. It stops at the first step the site cannot do and records it.
  - Checks: the report has 189 lines, each with the last step reached. SX-08a is reported as refused at import. A case with one changed expected value is reported as failed.
- [ ] **11-P0-5 Open Badges baseline** (size S; needs 11-P0-1)
  - Build: the public validator in a container on the host's network; submit the JWT, the JSON-LD and the status list of three credentials (plain; image, alignments and expiry; revoked).
  - Checks: each report's outcome and every failed probe by name. A credential with a changed payload must be reported invalid, or the harness is not checking.
- [ ] **11-P0-6 QTI baseline on our own items** (size M; needs 11-P0-1)
  - Build: our own item set under `tests/fixtures/qti`, written from the specification: in 3.0, one plain item for every interaction QTI defines; for the eight we import also one with a mapped score, one with an image and the same items in 2.2. Import each; write one line per item: imported with its question type, or the refusal. The runner also takes a folder of outside packages, which stays empty until the licence question of section 9 is answered.
  - Checks: the item count is asserted. No item disappears without a line. Once 1EdTech's examples may be used, the same runner reports the 57 items of their version 3 `items` package.
- [ ] **11-P0-7 LTI baseline with independent tools** (size M; needs 11-P0-1)
  - Build: two container tools, on PyLTI1p3 and on ltijs, each doing launch, deep linking, roster, line items, score and result. Registered through `IExternalToolManager`. The site gets a test certificate the containers trust if a library refuses plain HTTP.
  - Checks: a matrix of tool by step with pass or the library's own error. A launch with a changed `deployment_id` in the tool's settings must fail.
- [ ] **11-P0-8 Axe engine and a learning browser site** (size M)
  - Build: an `AxeChecker` in `CrestApps.OrchardCore.Testing.Playwright` that runs axe-core with the WCAG 2.0, 2.1 and 2.2 A and AA rule tags, and the summary of `AccessibilityChecker` corrected to name it; a `LearningSiteFixture` of the site browser suite with the learning features, one course that holds every item kind, a learner, an instructor and an author.
  - Checks: a page with a planted defect of each of ten rules is caught. One journey opens the course page at desktop and phone width.
- [ ] **11-P0-11 Accessibility baseline of the learning pages** (size M; needs 11-P0-8)
  - Build: journeys that visit: catalog, course page, player with each item kind, the exam runner with every question control, coursework hand-in, My learning, transcript, My credentials, the public verification page, the grading page, the course outline editor and the question editor.
  - Checks: findings of axe and of `AccessibilityChecker` are recorded per page, not fixed. The list of pages is asserted, so a page that no longer opens fails.
- [ ] **11-P0-9 Conformance lane and results page** (size M; needs 11-P0-2, 11-P0-3, 11-P0-4, 11-P0-5, 11-P0-6, 11-P0-7, 11-P0-11, 11-P0-12)
  - Build: the workflow of section 5.3, the results file, the generator, the page with the baseline (SCORM 1.2 shows "not run" and why), links from the four module pages that speak of conformance today (packages, xapi, lti, credentials) and from the Surveys page, and corrected text where they say a run needs a download.
  - Checks: the workflow run is linked in the pull request; the page's numbers equal the artifact's; `npm run build` of the docs passes.
- [ ] **11-P0-10 What the original SCORM programs need** (size S; a person; does not block)
  - Build: a person obtains ADL's SCORM 1.2 suite, its licence and its readme, and asks ADL's help desk whether logs from a rewritten runner count, and whether the adopter label is still given. Write the answers into this plan and the results page.
  - Checks: the answers are quoted with their date. Note for the person: our player uses browser features Internet Explorer never had, so the applet program cannot simply be pointed at the site.

### P1. xAPI: clean on 1.0.3 and 2.0

Entry: 11-P0-2 merged. Exit: A2.

- [ ] **11-P1-1 Fix the 1.0.3 failures** (size M; needs 11-P0-2)
  - Build: every baseline failure except XAPI-00148, one commit per requirement id, and the four rules the learning plan was unsure of (voiding a voiding statement, what the statement comparison ignores, canonical definitions, attachments in the comparison) answered from the suite and the specification text.
  - Checks: the file for 1.0.3 holds only XAPI-00148. A regression unit test per fix, named after the requirement.
- [ ] **11-P1-2 Reads through the alternate request syntax** (size S; needs 11-P1-1)
  - Build: section 5.7's design in `XapiHttp.Unwrap` and `WriteAsync`.
  - Checks: XAPI-00148 passes. A browser test posts the form from another origin and proves that the answer is downloaded, no script runs and the opener cannot read it. The same request for 2.0 is refused. A security reviewer signs the pull request.
- [ ] **11-P1-3 Version negotiation for 2.0** (size M; needs 11-P1-1)
  - Build: a request-scoped `XapiVersion`; `about` lists both; the response header follows the request; `version` on stored statements; the property tables of the validator by version.
  - Checks: the suite's header, about and versioning files pass for both profiles; a 1.0.3 request with a 2.0-only property is refused; the 1.0.3 run is unchanged.
- [ ] **11-P1-4 2.0 statements and documents** (size M; needs 11-P1-3)
  - Build: `contextAgents` and `contextGroups` with their validation, in SubStatements too; RFC 3339 timestamps converted to UTC; `Last-Modified` on documents and statements; the 2.0 concurrency rules.
  - Checks: `4.1.4`, `4.1.6.*`, `4.2.2.5`, `4.2.4.2` and `4.2.7` files of the suite pass.
- [ ] **11-P1-5 2.0 queries and stored records** (size M; needs 11-P1-4)
  - Build: `related_agents` finds context agents and group members through the agent index; statement rows, the data source, the recipe step, personal data export and erasure know the new places a person can appear.
  - Checks: the whole 2.0.0 run has 0 failures. Erasing a learner named only in `contextAgents` removes that name.
- [ ] **11-P1-6 LRS under load of the suite and docs** (size S; needs 11-P1-5)
  - Build: both profiles run twice in a row on one database, and once with Rate Limits on at its default; the module page describes both versions and the exact claim.
  - Checks: no failure on the second run (the suite leaves data behind). Any 429 is reported as a setting to change for a test run, not hidden.

### P2. cmi5: clean LMS test

Entry: 11-P0-3 merged. Exit: A3.

- [ ] **11-P2-1 Launched and satisfied statements** (size M; needs 11-P0-3)
  - Build: `masteryscore` and the absolute launch URL without launch parameters in `launched`; `passed` and `failed` accepted without a score, as section 9.5.1 of the specification allows; `satisfied` only for blocks and the course, with the cmi5 activity types, the publisher id in the grouping, and the session id of the launch that caused it; nested blocks.
  - Decide first: the test compares the path in `launchurl` with the address the AU was opened at. For a file of a package that path carries the session's run token, and a statement is kept for good. The item therefore gives packaged AUs an address whose path is safe to keep, and the security reviewer signs it.
  - Checks: LMS test 001 and 004-1 to 004-4 pass. Statements already stored are not touched. A registration that already has AU-level `satisfied` statements gets no second course statement.
- [ ] **11-P2-7 The statements and requests an LMS must refuse** (size M; needs 11-P2-1)
  - Build: `Cmi5Rules` and the cmi5 statement filter complete for a launched session, one rule per requirement: id and UTC timestamp sent by the AU (9.1.0.0-1, 9.7.0.0-1, 9.7.0.0-2), an Agent with an account as actor (9.2.0.0), each verb once and one of passed and failed per session (9.3.0.0-2, 9.3.0.0-3), voiding (6.3.0.0-1), `success`, `completion`, score and duration only and always where they belong (9.5.1 to 9.5.4), the moveOn category (9.6.2.2), the mastery score extension on a judged statement that has a score (9.6.3.2-2). Learner preferences: their form, their owner, and `initialized` only after they were read (11.0.0.0, 11.1.0.0). The session's credential ends with the session for every resource (8.1.2.0-2). A cmi5 rule never applies to other xAPI clients.
  - Checks: 005-1 and 005-2 pass, and 007-1 and 007-2 still do. A table test has one row per requirement id with a statement that holds and one that breaks the rule. The refusal is 403 where the test asks for it, also where the profile resource would answer 409. The cmi5 paragraph of the module page says that content which leaves out a required duration is now refused.
- [ ] **11-P2-2 Course structure checks and a bare cmi5.xml** (size M; needs 11-P0-3)
  - Build: accept `cmi5.xml` alone when every AU URL is absolute; an AU with an `http` address imports with a warning and cannot be launched (question 8); validate against the cmi5 schema shipped as an embedded resource with no network lookups, once its licence is confirmed; read objectives and refuse duplicate ones, as blocks and AUs already are; refuse launch parameter names in the AU's query and spaces in URLs; keep error text plain.
  - Checks: the course of 101 also opens in the editor. 101, 102 and all of 201 to 210 pass, each negative one for its own reason, asserted by error code.
- [ ] **11-P2-3 moveOn when the registration is made** (size S; needs 11-P2-1)
  - Build: create the registration and evaluate `NotApplicable` before `launched` is written; sessions made outside a launch get their own session id.
  - Checks: 004-5 passes: the first two statements are `satisfied` for the block and the course.
- [ ] **11-P2-4 Browse, and sessions that end by themselves** (size M; needs 11-P2-1)
  - Build: a **Preview** launch for course staff with Browse, which records no result (a preview does not exist today); a **Close session** action for staff; a job that abandons sessions past their end, built on whatever PR #1706 leaves as the job pattern.
  - Checks: 006 passes in both modes and 008-1 with `hasAbandon` true, the abandoned statement's actor equal to the launch's. A `completed` sent in Browse is refused.
- [ ] **11-P2-5 Waive an AU** (size M; needs 11-P2-3)
  - Build: **Waive** on the learner's package record with a reason, a permission of its own and an audit entry; the `waived` statement and its effect on moveOn.
  - Checks: 009-1 passes with `hasWaive` true. A learner cannot waive. The course completes when the last AU is waived, marked as a staff decision and not as reported by the browser.
- [ ] **11-P2-6 Interoperability with real AUs** (size S; needs 11-P2-7)
  - Build: ADL's six example courses from the same repository run in the lane, framed and in their own window.
  - Checks: each reaches its expected end with the rules of 11-P2-7 on. A course that breaks a rule is reported to its owner and listed, not excused in code.

### P3. SCORM: the ground for sequencing

Entry: 11-P0-12 merged. Exit: SCORM 1.2 packages with several SCOs play on every site; SCORM 2004 ones play in order where the `Sequencing` switch is on (section 5.4); single-SCO packages behave as before; every state survives an upgrade.

- [ ] **11-P3-1 Map of the sequencing book to code and tests** (size M; needs 11-P0-4)
  - Build: read the 4th Edition Sequencing and Navigation book and the Run-Time book (a person supplies the PDFs if the hosts stay blocked). Write `docs/engineering/learning/scorm-sequencing-map.md`: every process with its id, its method name, its exception codes, the edition differences, and which ADL packages first need it.
  - Checks: every process of the appendix is listed; every one of the 189 packages is in exactly one stage; each "to confirm" of section 5.4 to 5.6 has an answer with a page number. The stage lists of P4 below came from a script that read the manifests and test cases for features, so correct them here.
- [ ] **11-P3-2 Manifest to activity tree** (size L; needs 11-P3-1)
  - Build: `ActivityTree` and its parser: nested items, assets, `isvisible`, parameters, control modes, rules, limit conditions, rollup rules and considerations, objectives with maps, randomization, delivery controls, `IDRef` merging, `adlseq`, `adlnav`, `adlcp:data`, completion threshold; `PackageStructureProvider`. `ScormManifestParser` keeps its public result, and still refuses an asset-only package until 11-P3-8.
  - Checks: a snapshot of the tree for each of ADL's 189 manifests; values out of the schema's range are refused at import with a plain reason; a stored package from before the change gives a tree. Existing parser tests pass unchanged.
- [ ] **11-P3-3 A record per activity** (size L; needs 11-P3-2)
  - Build: `PackageActivityRecord` and the `Sequencing` property of section 5.4, index, migration, store, lazy move of old states, `LearningPackageRuntimeStates` recipe and deployment steps, personal data export and erasure, the 1 MB limit per record. The records for objectives and shared data come with 11-P4-17 and 11-P4-11.
  - Checks: characterization tests written first on today's code, then green on the new store: resume, new attempt, review, attempt limit, a package replaced by another standard. An old state file imported by the recipe resumes at its bookmark. Two tabs never mix records. Runs on SQLite here and on S1's databases when they exist.
- [ ] **11-P3-4 Engine core: start, continue, previous, exit** (size L; needs 11-P3-2)
  - Build: tracking model, overall sequencing, navigation request, flow traversal with the forward only mode, start, continue, previous, exit, exit all, delivery, attempts, end of session and a new start after it; the trace runner that replays the steps of 11-P0-4 against the engine.
  - Checks: package CM-09ab passes as a trace. Traces of ADL packages that fail at a later stage stop at the first missing process with a clear "not built" result, never a wrong delivery. Every exception code the implemented processes can return has a test.
- [ ] **11-P3-5 Runtime calls that carry navigation** (size M; needs 11-P3-3, 11-P3-4)
  - Build: the `Sequencing` switch; steps 3 and 4 of section 5.5 in `PackageRuntimeService` and `PackageRunController`; launch token `v3`; the answer with the next launch, the end of the session or the refusal.
  - Checks: integration tests over HTTP: three SCOs in order; the same call sent twice gives one navigation; a call for an activity the engine did not deliver is refused; two navigations at the same moment leave one current activity; with the switch off, every existing test passes unchanged.
- [ ] **11-P3-8 Player that moves between activities** (size L; needs 11-P3-5)
  - Build: steps 1, 2 and 5 of section 5.5 in the runtime queue, the frame messages and the panel; assets as activities, and asset-only packages accepted at import; **Previous**, **Continue** and **Exit** buttons; focus and a polite status message on each change; the window mode and both origins.
  - Checks: journey `Learning/PackageNavigationJourneyTests` at desktop and phone width: play three SCOs, reload in the middle, resume; a SCO that terminates only on unload; a lost answer sent again gives one navigation; when the SCO and the learner both ask, the one the book names wins (CM-09ab in the browser).
- [ ] **11-P3-6 SCORM 1.2 with several SCOs** (size M; needs 11-P3-8)
  - Build: a list of the package's items with their status in words and free choice (11-P4-9 grows it into the sequenced menu), the result rule of section 5.6, prerequisites recorded and shown to the author as not applied. On for every site, for new attempts only: a learner in the middle of the first SCO keeps today's result until the attempt ends.
  - Checks: A6's journey. If 11-P0-10 gave a licence, ADL's 1.2 packages run in the lane.
- [ ] **11-P3-7 Data model corrections** (size S; needs 11-P0-12)
  - Build: suspend data length by edition (G5) in both copies of the table, and every data model failure of the baseline packages API, DMB and DMI that does not need navigation.
  - Checks: 3rd Edition content stores and reads back 64,000 characters (the figure confirmed in ADL's book first), 2nd Edition content 4,000. A shared table of cases runs against the C# and the script version, so the two cannot differ.

### P4. SCORM: the sequencing behaviours

Entry: 11-P3-4 merged; browser checks also need 11-P3-8. Each item names the ADL packages whose trace becomes green with it; no package is named before every request it makes is built. With CM-09ab (11-P3-4) and the three data model packages (API, DMB, DMI) the counts add up to 189. The items run in the order below, and 11-P4-1 to 11-P4-11 change only sites with the switch on. Exit: A4 and A5.

- [ ] **11-P4-1 Precondition rules** (size M; needs 11-P3-4)
  - Build: rule conditions and combinations, skip, disabled, stop forward traversal, hidden from choice.
  - Checks (4): CM-03b, SX-07a, SX-12a, SX-12c. A truth table of every condition with known, unknown and negated values.
- [ ] **11-P4-2 Exit rules, postcondition rules, termination** (size M; needs 11-P4-1)
  - Build: exit action rules, exit parent, exit all, retry, retry all, continue, previous after termination; ending descendant attempts; mapping a SCO's data to its activity when it ends, `cmi.exit` of suspend included, which keeps that activity's attempt open.
  - Checks (8): RU-01aa, RU-01ba, RU-01bb, RU-19a, RU-19b, SX-06, SX-07c, SX-12b.
- [ ] **11-P4-3 Rollup of measures and objectives** (size M; needs 11-P4-2)
  - Build: measure rollup with weights, objective rollup by measure, by rule and by default, satisfied by measure while active, status set by content, untracked activities.
  - Checks (13): MS-01 to MS-04, MS-05b, MS-06, OB-12a, OB-12b, OB-12c, CM-02b, RU-14c, SX-07d, SX-07e.
- [ ] **11-P4-4 Rollup rules and completion** (size M; needs 11-P4-3)
  - Build: rollup rules (all, any, none, at least a count or a percentage), required-for conditions, completion rollup by measure and by default.
  - Checks (31): CT-01 to CT-07, RU-01ab, RU-02a, RU-02b, RU-03a, RU-03b, RU-04aa, RU-04ab, RU-04ba, RU-04bb, RU-04bc, RU-04bd, RU-05a, RU-05b, RU-08b, RU-10, RU-11, RU-12a, RU-12b, RU-14a, RU-14d, RU-15b, RU-15c, RU-15d, RU-18b.
- [ ] **11-P4-5 Limits and earlier attempts** (size S; needs 11-P4-4)
  - Build: attempt limits, duration limits as the book requires, use of current attempt information.
  - Checks (6): RU-06a, RU-06b, RU-07a, RU-07b, RU-07c, RU-09. With 11-P4-3 and 11-P4-4 this completes 50 packages. The author's own attempt limit still ends the item, and the page says which limit applied.
- [ ] **11-P4-6 Objectives shared between activities and packages** (size L; needs 11-P4-5)
  - Build: objective maps, shared objectives as part of the engine's input and outcome, 4th Edition map extensions, rollup of the activities that share an objective.
  - Checks (69): CO-01 to CO-03, CO-04a, CO-04b, CO-05a to CO-13b, OB-01a to OB-03a, OB-03c, OB-05a, OB-05b, OB-06 to OB-07b, OB-10a to OB-11b, OB-13a to OB-17b, RU-13a, RU-13b, RU-13d, RU-13e, RU-14b, RU-15a, RU-16, RU-17a, RU-17b, SX-10a to SX-11c, T-01a. The exact list is in the map of 11-P3-1. The item is long because of its cases, not its code: split it at the 4th Edition extensions if the diff passes the size.
- [ ] **11-P4-17 The learner's objective store** (size M; needs 11-P4-6, 11-P3-3)
  - Build: `LearnerObjectiveRecord` with its scope, index, migration, recipe and deployment steps, personal data export and erasure; the lock order of section 5.4; the scope shown to the author at import (question 2).
  - Checks: two packages of two courses share an objective for one learner and never for another; a package that keeps its objectives to itself shares none; two packages finished at the same moment both count; erasing the learner removes the records. Runs on S1's databases when they exist.
- [ ] **11-P4-7 Choice and its limits** (size L; needs 11-P4-6)
  - Build: choice traversal and choice flow, choice exit, constrain choice, prevent activation.
  - Checks (10): CM-04a, CM-04c, CM-08, CM-09aa, CM-09bb, CM-10, OB-03b, RU-13c, RU-18a, SX-07b. Choice exit and prevent activation are judged by hand-written traces here, because ADL's packages for them also need the menu (CM-07a, CM-07d, CM-17b).
- [ ] **11-P4-8 Suspend, resume, abandon** (size M; needs 11-P4-7)
  - Build: suspend all, resume all, abandon, abandon all, clearing a suspended activity; the panel's **Resume** follows the suspended activity.
  - Checks (7): CM-05, CM-09ba, CM-09ca, CM-09cb, CM-16, SX-04a, SX-04b, and the suspend steps of DMB, DDMa and DDMb, with the state saved and read again between the two halves. An abandoned SCO's data does not count, and a new launch does not see it.
- [ ] **11-P4-9 Menu of activities and hidden controls** (size L; needs 11-P4-8, 11-P3-6)
  - Build: a table of contents from the engine (visible, selectable, current, status in words), `hideLMSUI`, buttons shown, disabled or hidden as the book says, a collapsed menu on phones, real list and button elements.
  - Checks (25): CM-01, CM-02a, CM-04d, CM-06, CM-07a to CM-07f, CM-11, CM-13, CM-17b, MS-07, OB-04, OB-08a, OB-08b, OB-09a, OB-09b, RU-08a, SX-03, SX-05, SX-08a, SX-08b, SX-09. The runner answers ADL's interface questions by reading the page's accessibility tree, not our own state. Journey `Learning/PackageMenuJourneyTests`.
- [ ] **11-P4-10 Jump and valid requests** (size M; needs 11-P4-9)
  - Build: the 4th Edition jump request; the table for `adl.nav.request_valid` with continue, previous, choice and jump targets.
  - Checks (10): CM-03a, CM-04b, CM-14, CM-15, CM-17a, CO-04c, MS-05a, OB-05c, SX-02, T-01b, and the reads in DMI. A 3rd Edition package gets a type error for jump. A12 is measured on T-01a.
- [ ] **11-P4-11 Shared data stores** (size M; needs 11-P4-8, 11-P4-17)
  - Build: `PackageSharedDataRecord` with the same export, erasure and lock rules as the objectives; `adlcp:data` maps, `adl.data` in both tables, read and write access per map, scope, the size limit of each store.
  - Checks (2): DDMa, DDMb, and the shared data steps of DMI. With 11-P3-7, 11-P4-8 and 11-P4-10, API, DMB and DMI are now green, which completes 189.
- [ ] **11-P4-12 Selection and randomization** (size M; needs 11-P4-6)
  - Build: select children and randomize children, once or on each new attempt, with the order kept in the state.
  - Checks: no ADL package uses this, so 12 hand-written traces with page references. A fixed seed gives a fixed order; resume keeps the order; over 6,000 seeds each of 3 children comes first between 1,850 and 2,150 times.
- [ ] **11-P4-13 Results in the course** (size M; needs 11-P4-5, 11-P3-8)
  - Build: section 5.6: the mapper from the root activity, completion modes, attempts, grading method, certificate rule for browser-reported results, the changelog note about content that never reports.
  - Checks: a table of 20 root outcomes to course results. A completed enrollment never changes. A course completes once although each SCO commits.
- [ ] **11-P4-14 Second opinion and older editions** (size M; needs 11-P4-9, 11-P4-10, 11-P4-12)
  - Build: a generator of valid trees and request lists with a seed; the same input through our engine and scorm-again; a smaller failing case printed with its seed. Hand-written traces for each edition difference in the map.
  - Checks: A5. Each accepted difference names the page of the book. Reuse S2's seeded random and shrinking if project 09 or 07 has built them.
- [ ] **11-P4-15 All packages in a browser** (size M; needs 11-P4-9, 11-P4-10, 11-P4-11, 11-P4-12, 11-P4-13)
  - Build: the browser runner of 11-P0-12 for all 189 packages with the real import page and player, in shards; once with the opaque origin and once with a package content host.
  - Checks: A4 with an empty expected-failures file. The trace run and the browser run agree on every package. The last commit turns the `Sequencing` switch on by default, with the changelog and the author notice; a site that sets it off keeps today's player.
- [ ] **11-P4-16 Staff view and reset** (size M; needs 11-P4-13, 11-P4-11)
  - Build: on a learner's enrollment: activities, status, score, time, last visit in the viewer's time zone, and **Reset package** with a permission, a confirmation and an audit entry. A reset clears objectives and shared data only when no other package of the learner uses them, and says so. The author's page lists the activities and warns about rules that cannot be met.
  - Checks: journey `Learning/PackageRecordJourneyTests` with an instructor and with a person without the permission. After a reset the ADL package runs again from the start, as ADL's readme asks before a second run.

### P5. LTI Advantage platform

Entry: 11-P0-7 merged; 11-P5-1 also needs the certification guide. Exit: A7.

- [ ] **11-P5-1 Core launch and deep linking against the guide** (size M; needs 11-P0-7)
  - Build: a table of every platform test in 1EdTech's conformance guide with our answer; fix the differences in claims, roles, error answers, deep linking items; answer the open rules of the learning plan (time stamps that are equal, audience of the client assertion, 201 or 200 for a line item, roles of observers, unsupported content items).
  - Checks: one integration test per table row. The two library tools stay green. The four privacy levels each launch.
- [ ] **11-P5-2 Services against the guide** (size M; needs 11-P5-1)
  - Build: roster paging and per-link rosters, line item filters and paging links, score states, results, scopes and media types.
  - Checks: one test per row; a roster of 250 people read in pages by both libraries; a token without the scope is refused with the status the guide asks for.
- [ ] **11-P5-3 A public test site and a rehearsal** (size S; needs 11-P5-2)
  - Build: a guide for the person: a throwaway site with a real certificate, key rotation during a session, the tool registration for the 1EdTech suite, a course with staff and learners, evidence to keep.
  - Checks: a second person follows it with one library tool on a fresh host, without help.
- [ ] **11-P5-4 1EdTech platform certification** (size S; a person; needs 11-P5-3)
  - Build: run the suite, file each failure as an item here, submit, record the certification number and its expiry date on the results page.
  - Checks: the product directory shows the listing. Until then the page says "implements".

### P6. Open Badges 3.0 issuer

Entry: 11-P0-5 merged. Exit: A8.

- [ ] **11-P6-1 Clean result from the public validator** (size M; needs 11-P0-5)
  - Build: every failed probe; the status list at its address is answered with a proof by default (JWT as the media type the validator and the Bitstring Status List specification expect), and the unsigned form only on request; context, `typ`, `kid`, `sub` and identity type questions of the learning plan answered from the guide.
  - Checks: A8's validator half in CI. Credentials issued before the change still verify. A list with a changed bit fails.
- [ ] **11-P6-2 What the issuer certification shows** (size S; needs 11-P6-1)
  - Build: whatever the guide asks of the way a recipient fetches a credential from My credentials; a recorded walk through; award to an outside e-mail address by an award form, if the guide's test recipient needs one.
  - Checks: a person who has never seen the page downloads the credential and gets VALID from the public validator within five minutes.
- [ ] **11-P6-3 Data Integrity proof** (size L; needs 11-P6-1; only if question 4 is answered yes)
  - Build: an Ed25519 algorithm in `SigningKeys`; `eddsa-rdfc-2022` over pinned contexts with no network lookups; both forms offered.
  - Checks: the test vectors of the W3C EdDSA cryptosuite; the validator's canonical form equals ours for 20 credentials with non-Latin text.
- [ ] **11-P6-4 1EdTech issuer certification** (size S; a person; needs 11-P6-2)
  - Build: submit for the issuer-only service conformance, record the number and expiry. The fuller issuer level also writes badges to another product's host API, which is out of scope (from a search summary of the guide; to confirm).
  - Checks: as 11-P5-4.

### P7. QTI import

Entry: 11-P0-6 merged. Exit: A9.

- [ ] **11-P7-1 Choose the certificate and write its table** (size S; needs 11-P0-6)
  - Build: read 1EdTech's QTI 3.0 conformance document (a person supplies it if the host stays blocked), choose category and level, and write the table: every required feature, our state, the gap.
  - Checks: the maintainer confirms the choice. The items below are then cut or added to match; no interaction is built only because it exists.
- [ ] **11-P7-2 Package forms** (size M; needs 11-P7-1)
  - Build: shared stimulus, items inside tests and sections (the items import; the test's structure becomes a report line unless the level asks for more), item metadata kept, 2.1, 2.2 and 3.0.
  - Checks: our own packages of each form: every item accounted for. Once 1EdTech's examples may be used, also their `sharedStimulus`, `simple`, `metaData`, `basicFeedbackTest` and `interactionMixSaxonyV3` packages.
- [ ] **11-P7-3 Missing interactions and scoring of the level** (size M; needs 11-P7-1)
  - Build: only what the table lists, as question types of Surveys with player, review, scoring and grading; response processing rules the level requires.
  - Checks: A9's three answers per item, computed by hand from the item's own rules by someone who did not write the parser. Split per interaction if the table has more than two.
- [ ] **11-P7-4 Math, sound, video and vector images** (size M; needs 11-P7-1)
  - Build: only what the table lists: MathML kept and shown, media with captions stored in the site's media library under the existing checks, SVG only if it can be made safe.
  - Checks: a hostile SVG and a hostile MathML item are refused or cleaned; an image keeps its text alternative.
- [ ] **11-P7-5 Export items as QTI 3.0** (size M; needs 11-P7-2; only if the category is import and export)
  - Build: export of a question bank as an item-only package through the bank's export page.
  - Checks: export, import on a clean site, export again: the second file has the same items. The package validates against the published schemas.
- [ ] **11-P7-6 1EdTech QTI certification** (size S; a person; needs 11-P7-3, 11-P7-4)
  - Build: run the member test packages, submit, record.
  - Checks: as 11-P5-4.

### P8. Accessibility

Entry: 11-P0-11 merged. New screens of P3 and P4 are included when they exist. Exit: A10.

- [ ] **11-P8-1 Learner pages** (size M; needs 11-P0-11)
  - Build: fix the baseline findings on the catalog, course page, outline, lesson kinds, coursework, transcript, certificates and credentials, in light and dark mode.
  - Checks: both checkers clean at both widths, at 200% zoom and at 320 CSS pixels.
- [ ] **11-P8-2 Question controls** (size M; needs 11-P0-11)
  - Build: every Surveys control used in a quiz: a name, a group name, an error tied to its field, a way without dragging for ranking, matching and gaps, and no meaning by color alone.
  - Checks: each of the controls answered, changed and reviewed with the keyboard only. A public survey uses the same controls, so its journey runs too.
- [ ] **11-P8-3 Exam and package player** (size M; needs 11-P8-2)
  - Build: time warnings that are announced and never steal focus; extra time as a named person's setting; save messages; getting into and out of the package frame with the keyboard; a page title and a heading for each activity.
  - Checks: a timed exam with doubled time; a planted keyboard trap in a test package is detected and the page offers a way out outside the frame.
- [ ] **11-P8-4 Authoring and grading pages** (size M; needs 11-P0-11)
  - Build: outline editor, question editor, survey designer, gradebook and grading; prompts for text alternatives and captions where authors add media.
  - Checks: an author builds a course with a quiz by keyboard only. The report covers authoring against ATAG 2.0 as "evaluated" or "not evaluated", part by part.
- [ ] **11-P8-5 People who use assistive technology** (size M; a person; needs 11-P8-1, 11-P8-2, 11-P8-3)
  - Build: a script of six tasks (find a course, enroll, read a lesson, take a quiz, play a package with several activities, get a certificate) with NVDA and Firefox or Chrome, and VoiceOver on a phone. At least one daily screen reader user, not on the project. Fix what blocks a task here; file the rest as items.
  - Checks: each task: done alone, done with help, or not done, with the reason. A blocked task is run again after its fix, by the same person.
- [ ] **11-P8-6 Accessibility report** (size S; needs 11-P8-4, 11-P8-5)
  - Build: a report on the VPAT 2.5Rev template, WCAG 2.2 A and AA, with the EN 301 549 tables; date, version tested, methods, known defects with item numbers; the mark ITI requires; a page in the docs.
  - Checks: a reviewer picks ten criteria at random and repeats the evidence. "Partially supports" is used wherever one learner page fails.

### P9. Claims and upkeep

- [ ] **11-P9-1 Rules for claims** (size S; needs 11-P0-9)
  - Build: the three words of section 1 in the documentation guide; `tests/js/lint/learning-conformance-claims.test.js` that scans docs, manifests and views for "certified", "conformant", "compliant" and the owners' logos near these standards, with an allow-list that names a result or a certificate number and an expiry date.
  - Checks: a planted sentence fails; an expired entry fails; the product's own certificates and certifications for learners do not.
- [ ] **11-P9-2 Yearly and suite updates** (size S; needs 11-P1-6, 11-P2-6, 11-P4-15, 11-P6-1)
  - Build: a calendar in the results page: certificate expiry, report age, suite pins; an update pull request template: new pin, new score, new exceptions; the decision whether the lane joins the Merge gate.
  - Checks: moving one pin by hand follows the template and shows old and new scores side by side. The accessibility report is marked out of date after a release that changes learner pages.

## 7. Tests

**What builders write.**

- Test first for every fix, named after the requirement: `XAPI-00148`, `9.6.3.2-1`, `RU-07b`. Pure engine tests in `tests/CrestApps.OrchardCore.Tests/Learning/Scorm/Sequencing`, script tests in `tests/js/learning`, HTTP tests in `CrestApps.OrchardCore.Learning.IntegrationTests`, suites in the new conformance project.
- Every item with a screen ships its Playwright journey at desktop and phone width, the UX checklist, screenshots, the user manual page and the module page. The journeys are named in the items.
- Changes to the public API baselines are reviewed on purpose.

**What builders do not see (S4).** The official suites are public, so a builder can read them. They measure, but they cannot surprise. Held back, and written or gathered by someone who builds nothing here:

- 20 to 30 packages from common authoring tools, SCORM 1.2, 2004 3rd and 4th Edition, with the outcome a person observed in ADL's sample run-time or another reference player.
- ADL's sample courses that a person must download, among them the sequencing examples.
- 15 sequencing traces for the 3rd Edition and for randomization, written from the books.
- Ten planted defects in the engine (for example a rollup that ignores weights, an objective written to the wrong learner, a skipped lock). The combined tests must find at least nine.
- A third LTI tool and a real credential wallet, used once before each certification.

The runner reports only how many passed. A failure returns the behaviour in one sentence, not the file.

**Who reviews.** The reviewer of 11-P4-1 to 11-P4-12 reads the book's pseudo-code beside the diff. The security reviewer signs 11-P1-2, 11-P2-1, 11-P2-2, 11-P2-7, 11-P3-5, 11-P4-17, 11-P6-1 and 11-P7-4.

## 8. Risks and the hardest part

**Hardest: SCORM sequencing.** The rules interact: one navigation request ends an attempt, rolls up a branch, writes shared objectives, applies three kinds of rules, may repeat, and only then delivers. A small error shows up packages later. What the plan does about it: one method per process of the book, ADL's 189 cases as traces before any screen exists, stages ordered so each item turns named packages green, a second engine for the paths ADL never tests, and an honest "not built" result until a process exists.

- **Rollup is where most time will go.** 48 packages start with RU and most of the shared objective packages depend on it. If 11-P4-4 is not green after its review, stop and repair before 11-P4-6.
- **Many merges before learners see it.** SCORM 2004 sequencing is more than 20 pull requests behind one switch. If the work stops halfway, sites keep today's player and nothing has to be taken out.
- **Stricter cmi5 rules can stop content that works today.** The test demands them. Real courses are tried in 11-P2-6 before the change is announced.
- **The original ADL program may never run.** It needs a browser and a Java version that are long unsupported, and our player does not run in that browser. We then have a strong result but not ADL's own label. The page says exactly that.
- **A suite can be wrong or old.** Then the exception file quotes the specification and links the issue we filed with the suite.
- **ADL's services may close.** A notice on ADL's adopter registry says several older xAPI community tools, including the hosted LRS test and the registry, are affected by its lifecycle process; the search result cut it off. The pinned clone keeps our run possible, a registry listing may not be.
- **Behaviour changes for existing courses.** A package that plays one SCO today will show a menu of several, and content that never reports will complete. Changelog, an author notice on the item, and new attempts only.
- **A shared objective id clashes between unrelated packages.** The standard makes objectives global by default, and authors reuse names like `obj1`. See question 2.
- **State growth.** More records per learner. Measure rows and bytes per learner on T-01a and on the largest held-back package before release.
- **Certification waits on other people** and lapses each year. Nothing in the product depends on it.

## 9. What needs a person

| Who | What | Blocks | What goes on without it |
| --- | --- | --- | --- |
| Maintainer | 1EdTech membership at a level that includes certification, its yearly renewal, and the agreement on logo and name use. Certification and the logo end when membership ends. | 11-P5-4, 11-P6-4, 11-P7-6 | Everything else |
| Maintainer | A public test site with its own domain and certificate, reachable by 1EdTech's suites | 11-P5-3, 11-P5-4, 11-P6-4 | Container tools and the public validator |
| Any person with open internet | Files whose hosts are blocked here: the SCORM 2004 3rd and 4th Edition books, the SCORM 1.2 suite and books, ADL's sample courses and sample run-time (`adlnet.gov`); the LTI, Open Badges and QTI conformance guides (`imsglobal.org`, `1edtech.org`); the IEEE xAPI 2.0 text (`opensource.ieee.org`); W3C specifications (`w3.org`) | 11-P3-1, 11-P5-1, 11-P6-1 (partly), 11-P7-1 | P0, P1 from the suite alone, P2 (its specification is on GitHub), P8 |
| The same person | Read the licences: may the SCORM 1.2 packages be used and run in public CI; does 1EdTech allow a non-member to run its QTI examples and publish a score (its answer in writing); may the cmi5 schema file be shipped | the 1.2 run, the outside half of 11-P0-6 and A9, the schema in 11-P2-2 | Our own QTI items; the cmi5 structure rules written in code |
| Maintainer or a delegate | ADL: help desk answer about logs, an account on the hosted LRS test and the adopter registry if they still exist. ADL's page says SCORM certification is no longer offered and that it can check test logs. | the words "conformant" for SCORM and xAPI | "Passes" with our log |
| An accessibility tester, and a daily screen reader user, both paid for their time | 11-P8-5 | 11-P8-6, A10 | Automated and keyboard work |
| A security reviewer | the items named in section 7 | those items | the rest |
| The maintainer | Sign the accessibility report and the certification statements: they are statements by the product's owner | publishing them | drafts |

## 10. Dependencies and shared work

- **S1 (project 02).** 11-P3-3, 11-P4-17 and A11 run on its PostgreSQL and SQL Server sites. SQLite is enough to start.
- **S2 (project 09).** 11-P4-14 uses its seeded random source and shrinking if they exist. If not, build only what the generator needs, inside the conformance project, and move it later.
- **S4 (project 02).** The held-back packages, traces and defects of section 7.
- **Project 05, training business and Moodle mover.** 05 can start without this project, with three joins. A mover that carries a learner's history per SCO needs the record shape of 11-P3-3, so it writes through the `LearningPackageRuntimeStates` step and waits for that item. 05's "import a real package and play it" check counts only single-SCO packages until 11-P4-15. 05 links to the results page and the accessibility report and makes no claim of its own.
- **PR #1706.** Background tasks become jobs, and the key rotation task changes. Start 11-P2-4 and 11-P6-3 after it merges, or follow its pattern on a rebase.
- **PR #1319.** Changes the startup of several learning modules and the External Tools list. Rebase P5 on it.
- **Surveys.** 11-P7 and 11-P8-2 change a building block others use. Its integration suite runs in those pull requests.
- **Documents to correct as the work lands:** [`lms-plan.md`](../learning/lms-plan.md) (QTI's owner, the conformance paragraphs), [`building-blocks.md`](../building-blocks.md) (sequencing, objective store, conformance project), and the module pages [`learning-xapi.md`](../../../src/CrestApps.Docs/docs/modules/learning-xapi.md), [`learning-lti.md`](../../../src/CrestApps.Docs/docs/modules/learning-lti.md) and [`learning-credentials.md`](../../../src/CrestApps.Docs/docs/modules/learning-credentials.md).

Items per phase: P0 12, P1 6, P2 7, P3 8, P4 17, P5 4, P6 4, P7 6, P8 6, P9 2. Total 72. P0 can be split among several builders after 11-P0-1. In P4 the order is mostly fixed.

## 11. Open questions

| # | Decision | Recommendation | If nobody answers |
| --- | --- | --- | --- |
| 1 | Pay for 1EdTech membership, and for which certificates? | Decide after 11-P5-2 and 11-P6-1, when the public checks are green. Then LTI first, Open Badges second, QTI third. | No certification. The pages say "implements" and "passes". |
| 2 | May SCORM objectives be shared between unrelated courses of one learner, as the standard's default says? | Yes, as the standard says, with the scope shown to the author at import. ADL's own packages expect it. | The standard's behaviour. |
| 3 | Answer reads through the 1.0.3 alternate request syntax? | Yes, as a download that cannot render (section 5.7), after a security review. | It stays refused and is published as an exception. |
| 4 | Add Data Integrity proofs for Open Badges? | Not before the guide or a real wallet requires it. | JWT only. |
| 5 | Which QTI certificate: import, or import and export? | Import of item-only packages at the Basic level, if such a category exists. | 11-P7-1 stops at its table, and P7 fixes only wrong imports. |
| 6 | Should the conformance lane block merges? | Weekly plus label first; xAPI and SCORM traces in the Merge gate once four runs were stable. | Weekly and label only. |
| 7 | Is ADL's program worth an old Windows machine and a special player page? | No. Ask ADL first (11-P0-10). | Not attempted. |
| 8 | May a cmi5 course with `http` AU addresses be imported? Test 101 has them, and the site takes `https` only. | Yes: import with a warning, never launch. The test only imports it. | As recommended. If refused, 101 is a published exception. |

## 12. Assumptions and what was not verified

- Nothing was built or run. Every predicted failure comes from reading our code and the suite's code. P0 replaces the predictions with measurements, and this plan is corrected from them.
- The grouping of ADL's packages into stages came from a script that searched manifests and test cases for features. It is a planning aid, not a statement of what each package tests. A second pass checked the requests each case makes (suspend, abandon, choice, jump, `request_valid`) against the order of the items.
- `adlnet.gov`, `imsglobal.org`, `1edtech.org` and `w3.org` could not be opened from here. Statements about their pages come from search results on 2026-12-28 and are to be confirmed at the source: [ADL on SCORM conformance levels and the end of certification](https://adlnet.gov/past-projects/scorm), [ADL's LRS test](https://lrstest.adlnet.gov/about), [the adopter registry](https://adopters.adlnet.gov/about), [1EdTech's LTI certification](https://www.1edtech.org/certification/lti) and [its guide](https://www.imsglobal.org/spec/lti/v1p3/cert), [the Open Badges 3.0 certification guide](https://www.imsglobal.org/spec/ob/v3p0/cert), [QTI 3.0 conformance](https://www.imsglobal.org/spec/qti/v3p0/conf), [1EdTech's certification guidelines on logos and claims](https://www.1edtech.org/sites/default/files/media/docs/2024/1EdTech_Certification_Guidelines.pdf).
- That all three 1EdTech services are required of learning platforms, and that certificates last a year, are from the same search results.
- The length of SCORM 2004 3rd Edition suspend data comes from vendor pages, not from ADL's book.
- The cmi5 statements were checked against the [cmi5 specification](https://github.com/AICC/CMI-5_Spec_Current/blob/quartz/cmi5_spec.md) and CATAPULT's `procedure.md`.
- EN 301 549 version 4.1.1 (September 2026) is reported to move to WCAG 2.2 AA; the current VPAT 2.5Rev template is reported to map to version 3.2.1. 11-P8-6 checks both on the day it is written.
- The SCORM 1.2 suite was not found on GitHub under the names tried. It may exist elsewhere.
- The version numbers of npm and PyPI packages are the latest on 2026-12-28. Pin them when used.
