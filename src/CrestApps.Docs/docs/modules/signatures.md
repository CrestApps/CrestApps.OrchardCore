---
sidebar_label: Signatures
title: Signatures
user_manual: user-manual/administration/signatures
description: "Signing links that need no account, one evidence record for every agreement, the signed certificate, and what an erasure of personal data keeps."
---

**Signatures** gets a document signed by someone who has no account. A module asks for a signature on any record; the person opens a link on a phone or a computer, reads the document, and draws their signature, types their name or agrees with a click. The site keeps one evidence record of who agreed to what, when and how, and a certificate PDF.

It also owns that evidence record, `AssentEvidence`, for every module that records an agreement in its own way: Waivers and Invoicing's estimates keep it, and Mailing Lists keeps the addresses of its proof of consent through the same service.

It is three projects:

| Project | Holds |
| --- | --- |
| `CrestApps.OrchardCore.Signatures.Abstractions` | `AssentEvidence`, `AssentCapture`, `AssentMethod`, `IAssentEvidenceFactory`, `SignatureRequest`, `SignatureRequestCreate`, `ISignatureRequestService`, `ISignatureObserver`, `ISignatureCertificateService`, `ISignatureCertificateContributor`, `ISignatureRequestEraser`, `SignatureIntegrity`, `SignatureSettings`, `SignaturesPermissions`, `SignaturesConstants` |
| `CrestApps.OrchardCore.Signatures.Core` | The YesSql store and index, the request, evidence and certificate services, the queue of what follows an answer (`SignatureFollowUps`), `AssentHashing`, `EvidenceAddresses`, the personal data contributor, `AddSignaturesCore()`, `AddAssentEvidence()` |
| `CrestApps.OrchardCore.Signatures` | The **Signatures** feature: the signing page, the admin pages, the settings, the e-mail with the link, the background job, the timeline entries and the workflow activities |

The feature depends on Attachments, Business Documents PDF and Resources.

## Ask for a signature

```csharp
var result = await signatureRequests.CreateAsync(new SignatureRequestCreate
{
    Owner = new RecordRef("ServiceContract", contract.ItemId),
    DocumentTitle = contract.Title,
    DocumentVersion = "3",
    DocumentText = contract.Body,
    DocumentIsHtml = true,
    Signer = new SignatureSigner { Name = "Ada Lovelace", Email = "ada@example.com" },
    SendEmail = true,
});

if (!result.Succeeded)
{
    // result.Errors says why, for people to read.
}
```

`result.SignUrl` is the only time the link is given. The site keeps a nonce, not the link, so a lost link is replaced with `RenewLinkAsync`, which makes the earlier one stop working.

- **`DocumentText` is what is signed.** The request keeps its own copy with its SHA-256. HTML is sanitized, and content the page would hide is removed: `display: none`, `visibility: hidden` or `collapse`, the `hidden` attribute, and `opacity: 0`, and Bootstrap's `d-none` (`d-md-none` and the like included), `invisible`, `opacity-0`, `visually-hidden`, and form feedback (`invalid-feedback`, `valid-tooltip`…) classes. Content that Bootstrap shows only after a click is not hidden but waiting, so it is opened and signed with the rest: the classes that close it (`collapse`, `tab-pane`, `fade`, `modal`, `dropdown-menu`, `carousel-item`, `toast` and the like) are removed, and `<details>` gets `open`. So what is shown, hashed and printed is one text. Text hidden in other ways, such as white on white, isn't detected: whoever writes the document answers for it. A later change of your record doesn't change a request already sent. `Initialize` keeps your own data on the request (`request.Put(...)`); changing the text there throws.
- **`Message`** is a note to the signer, shown above the document. The page and the certificate say that it isn't part of the document, and its SHA-256 doesn't cover it: put nothing there the person has to agree to.
- **Values in HTML are yours to encode.** Encode what a visitor typed before you put it in `DocumentText`, or their markup could close a clause or add one. The **Request Signature** workflow task encodes the values its Liquid writes.
- **`Methods`** limits the ways to sign (`Typed`, `Drawn`, `Click`); all three when left out.
- **`ConsentText`** replaces the site's consent text for this request, and `Lifetime` how long its link works. A new link made later lasts as long.
- **`CreateAsync` saves your session**, and only then sends the e-mail and tells the observers, so no one gets a link to a request that was never kept. Make the changes that belong with the request before you call it. `result.EmailSent` says whether the e-mail went out; when it didn't, the request and its link still work.
- **Check the user's permission before you call**: the service trusts its caller.

React when it is answered:

```csharp
internal sealed class ContractSignedObserver : ISignatureObserver
{
    public async Task SignedAsync(SignatureRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Owner.Kind != "ServiceContract")
        {
            return;
        }

        // request.Evidence is the evidence. Throw when this can't be recorded: it is tried again later.
    }
}

services.AddSignatureObserver<ContractSignedObserver>();
```

An observer runs after the answer is saved, in a scope of its own whose session is saved for it, so a failure never undoes the answer and never touches the other observers. Four rules follow:

- **Throw when it fails.** The work of each observer is saved with the answer in a leased queue. One that throws, or whose changes can't be saved, is told again by a background job, first within about five minutes and then less and less often for about a week. **Try again now** on the request's page does it at once.
- **Turning your feature off loses nothing.** The request keeps the observers registered when it was made. When one is missing at the answer because its feature is off, its work waits in the queue and is tried again as above; turn the feature back on within about a week, or use **Try again now** afterwards.
- **Make it safe to run twice.** It can be told again after it did its work, such as when the server stopped in between. Store the request's id with what you write, and look for it first.
- **Return at once** when `request.Owner.Kind` isn't yours. An observer that takes long, such as one that starts workflows, returns `true` from `RunsAfterResponse`, and the signer doesn't wait for it.

`RequestedAsync` gets the link's address, or `null` when it is told so late that the link was replaced or closed.

## Who may manage the requests of your records

Staff with **Manage signature requests** revoke any request they may read, and make new links for it. When that should need a permission of your module too, say so:

```csharp
internal sealed class ContractSignatureOwner : ISignatureOwnerProvider
{
    public string OwnerKind => "ServiceContract";

    public Task<bool> CanManageAsync(ClaimsPrincipal user, RecordRef owner, CancellationToken cancellationToken = default)
        => authorizationService.AuthorizeAsync(user, ContractPermissions.ManageContracts);
}

services.AddSignatureOwnerProvider<ContractSignatureOwner>();
```

It is asked on top of the permission of Signatures, never instead of it. `LinkShownAsync` tells you that a new link is about to be shown to a member of staff because it wasn't e-mailed; when it throws, the link isn't shown and staff are asked to make a new one in a moment. [Payment Authorizations](payment-authorizations.md) uses both.

## What makes the evidence hold up

- **A link signs once.** Signing, declining, revoking and making a new link run one at a time per request, under Orchard Core's distributed lock and on a fresh copy of the request, and are saved before the lock is released. The store also checks the request's version when it saves, so two servers that share no distributed lock can't both change it: enable **Redis Lock** when the site runs on several servers, or the slower one gets an error instead of waiting.
- **What is hashed is what the signer saw.** The signing page, the certificate and the hash all use the text kept on the request. A text that no longer matches its hash can't be signed.
- **A later change shows.** `ISignatureCertificateService.VerifyAsync` compares the text with the SHA-256 of the evidence, and the signed copy with its own SHA-256 kept on the request (`CertificateSha256`). The request's admin page warns when either doesn't match, and no certificate is ever made of a text that isn't the one signed.
- **The signature comes first.** It is saved before the signed copy is made and before anyone is told. When the copy can't be made, the signature stands, and the copy is made later.
- **No account or card number in a reason.** What looks like one in a reason to decline or revoke is masked down to its last four digits before it is kept or copied to the timeline. Up to 2,000 characters of a reason are kept.
- **A closed link stays closed.** An expired, revoked, declined, replaced or signed link says what happened and never signs, even when its form was opened before. Expiry is worked out from `ExpiresUtc`; opening a link never writes anything.
- **A bystander is never the signer.** Someone may be signed in on the browser the link is opened in, such as staff at a counter. They count as the signer (`SignerUserId`) only when the request was made for their account (`Signer.UserId`, or a `Signer.Party` that is a user), or was sent to their account's e-mail address. Otherwise the evidence keeps them apart as `OtherSignedInUserId`: they aren't found as the signer, become nobody's guardian, and an erasure of their data doesn't touch the signature.
- **A name is a name.** The signer's name takes letters of every script, accents, digits, spaces and punctuation, but no emoji or other symbols, both when the request is made and when it is signed. Invisible characters that were pasted with it are removed.
- **A link says little to the wrong person.** Someone signed in as another person (another user than the request's `Signer.UserId` or user `Signer.Party`, or another e-mail address when it names no user), or holding a replaced link, sees neither the signer's name nor the document, and can't open the signed copy. A visitor who isn't signed in is taken for the person the link was sent to: whoever holds the link can sign, as with any signing link sent by e-mail.
- **The page is private.** It is sent with `no-store`, `noindex` and `no-referrer`, and the link's token is protected with the site's data protection keys. The link in the e-mail puts its token in a cookie that scripts can't read and redirects to an address without it, so analytics scripts and the browser's history never see what opens the document. Each link has its own cookie, so several documents can be open in one browser. The cookie lasts 8 hours from the last time the page was opened; after that, or in another browser, the page asks to open the link from the e-mail again.

The evidence (`AssentEvidence`):

| Value | Meaning |
| --- | --- |
| `Method` | `Drawn`, `Typed`, `Click`, or `Recorded` when staff write down an agreement given elsewhere (`RecordedByUserId`) |
| `SignerName`, `SignerEmail`, `SignerUserId`, `SignerParty` | Who signed. The name is the one the person entered; the certificate also says who the link was sent to when they differ |
| `OtherSignedInUserId` | The account signed in on that browser when nothing links it to the signer. It isn't the signer |
| `SignedUtc` | When |
| `DocumentTitle`, `DocumentVersion`, `DocumentSha256` | What was signed |
| `DocumentText`, `DocumentFormat` | The text itself, for evidence that keeps it (`AssentCapture.KeepDocumentText`), and the name of its format. A signature request keeps its text on the request instead |
| `ConsentText`, `ConsentTextVersion` | The consent text shown, or nothing when the person was shown none |
| `TypedName`, `DrawnImage` | The signature itself |
| `Address`, `UserAgent` | Where it was signed from. The address is kept as the settings say: hashed, encrypted, in plain text or not at all |

## Record an assent of your own

A module with its own signing page doesn't need a signature request. It asks `IAssentEvidenceFactory` for the evidence and keeps it on its record:

```csharp
record.Evidence = await evidence.CreateAsync(new AssentCapture
{
    Method = AssentMethod.Click,
    SignerName = model.Name,
    DocumentTitle = "Terms of sale",
    DocumentVersion = "2",
    DocumentText = terms,
    RemoteAddress = (await clientIPAddressAccessor.GetIPAddressAsync())?.ToString(),
    UserAgent = Request.Headers.UserAgent.ToString(),
});
```

Call `services.AddAssentEvidence()` (Signatures.Core) in your startup; the Signatures feature doesn't have to be on. Three things decide what it is worth later:

- **Store only what was shown.** Leave `ConsentText` out for the site's consent text when your page shows that text. Pass your page's own statement when it shows another, or an empty string when it shows none.
- **Hash something that stays.** When the record keeps the exact text, its hash can be checked at any time. When what the person saw is made of many values, write them as one text with a fixed, versioned format and set `KeepDocumentText`: the text stays with its hash, and a field added to your model later can't make an old agreement look changed. Estimates do this with `EstimateAcceptanceText` (`estimate/2`), written from the document the page showed; when the page posts back the SHA-256 it showed, one that reads differently by then isn't accepted.
- **`DocumentSha256`** can be passed instead of `DocumentText` when the text itself is kept elsewhere for good.

## The certificate

Signing renders a PDF of the business document kind `SignatureCertificate`: the document's text, the signature, the evidence and the hash. Tables keep their cells apart, clauses the numbers or letters they were shown with (`list-style-type` included), links their addresses, and an image leaves its description. Struck-out text, by element, by inline `text-decoration` or by Bootstrap's `text-decoration-line-through`, prints as `[struck out: …]`, so an old price never reads as a valid one. A drawn signature is printed under the document. A drawing the PDF can't show safely is left out there; its image is always kept in the evidence and shown on the request's admin page. The sender's note has a section of its own that says it isn't part of the document. `AddSignatureCertificateContributor<T>()` adds sections of your own.

It is kept as an encrypted [attachment](attachments.md) of the **signature request** (`new RecordRef("SignatureRequest", request.ItemId)`), not of the record signed, so neither the people who edit that record nor the timeline's clean-up of files it doesn't list can remove it. Staff read it with **View signature requests and their evidence** and, when the kind of the record signed has an [`IAttachmentAccessProvider`](attachments.md), the right to read that record's files too. No one can replace or delete it. The signer downloads it from the signing page.

`GetAsync` returns that file as long as it matches `CertificateSha256`. When it is missing or was changed, the certificate is made again from the evidence. It returns `null` when no certificate can be made, and doesn't throw. To hide a download button without making the PDF, ask `request.HasSignedCopy()`. Do that before you call `GetAsync` for a visitor, or each visit tries again to make a copy that can't be made. The signing page answers 404 then.

The certificate is written in the site's default culture, whoever signs and whatever makes it, so it reads the same when it is made again.

### Fonts the certificate needs

A certificate with a character missing would misstate what was signed: `£5,000` could print as `?5,000`. So before it is written, all of its text is checked. When a character of the document, a name or the evidence can't be written, no copy is made or kept, `request.CertificateProblem` says why, and the request's page says so. The signature and its evidence stay valid.

| `CertificateProblem` | Why | What helps |
| --- | --- | --- |
| `MissingCharacters` | No installed TrueType font has all the characters. `CertificateMissingCharacters` lists them | Install a font that has them, then choose **Try again now** on the request's page. The background job also tries again for about a week |
| `UnsupportedText` | The text runs from right to left (Hebrew, Arabic), joins or stacks its letters (Hindi, Thai and other scripts), or has characters such as emoji. The PDF writer doesn't lay these out | No font helps. Keep the evidence, which has the whole text |

The usual font is Arial or the one that stands in for it. When it lacks a character, another installed font that has all of them is used. A server without a TrueType font has only the PDF's built-in Helvetica, which writes ASCII: no `£`, no `€`, no `é`.

What isn't signed never stands in the way. When the sender's note, the site's name, a template's text or what an `ISignatureCertificateContributor` adds can't be written, the copy is made without it and says so. Labels in the site's language that can't be written are in English instead.

Minimal Linux containers usually have no fonts. Install one in the image that runs the site:

```dockerfile
# Debian and Ubuntu images
RUN apt-get update && apt-get install -y --no-install-recommends fonts-liberation fonts-dejavu-core && rm -rf /var/lib/apt/lists/*
```

On Alpine use `apk add --no-cache font-liberation font-dejavu`. For Chinese, Japanese or Korean, add a TrueType font that has the characters.

## Pages

| Page | Address | Permission |
| --- | --- | --- |
| The link in the e-mail, which opens the signing page | `/sign/{token}` | The link |
| The signing page | `/sign/document/{link}` | The link, opened in the same browser |
| The signed copy | `/sign/document/{link}/signed-copy` | The same, once signed |
| **Content** → **Signature requests** | `/Admin/signatures/requests` | **View signature requests and their evidence** |
| A request: the evidence, the text, the signed copy, **Send a new link**, **Revoke**, **Try again now** | `/Admin/signatures/requests/{id}` | The same to view, **Manage signature requests** for the actions, and for both the right to read the files of the record signed when its kind has an [`IAttachmentAccessProvider`](attachments.md) |
| **Settings** → **Signatures** | `/Admin/Settings/signatures` | **Manage signature requests** |

With **Timeline** on, the record signed gets one entry when a signature is requested, given, declined or revoked, dated when it happened even when it is written later. With **Workflows** on, there are the events **Signature Requested**, **Document Signed** and **Signature Declined** and the task **Request Signature**. The task ends as **Done**, as **Not sent** when the request was made but its e-mail could not be sent (no e-mail provider, or no address), or as **Failed**. Don't use it for a waiver: it doesn't know who the waiver signature is for, so none would be recorded; use [`IWaiverSigningLinkService`](waivers.md#signing-links). The e-mail is the `SignatureRequest` kind of the `Signatures` group, with `{{ Values.SignUrl }}`, `{{ Values.DocumentTitle }}` and `{{ Values.SignerName }}`.

## Personal data and what an erasure keeps

`SignaturePersonalDataContributor` finds a person's requests by the e-mail address they were sent to, by the user they were made for or signed by, and by the records that are the person (`PersonalDataSubject.Parties`, such as their contact) when `Signer.Party` is one of them.

- **Export** lists every request with its evidence, and the address when it can be read back. When someone else signed for the person, it says who and when, without that person's e-mail address, network address, browser or drawn signature.
- **Erasure keeps signed requests whole**: the text, its SHA-256, the evidence of who signed it and the signed copy. They prove an agreement, and a proof that no longer says who signed proves little. The erasure's result has a warning with how many were kept.
- **Erasure clears requests that were never signed**: the name, e-mail address, user and note are removed, and so are the document's title, text and SHA-256, because a text made for one person can name them in every line. One that still waits is revoked, so its link can't be signed.
- **What your module keeps on the request** (`request.Put(...)`) is yours to clear. Implement `ISignatureRequestEraser` and register it with `AddSignatureRequestEraser<T>()`, in a feature that is on whenever your data is; Waivers clears who the waiver was for this way. It is called only for requests that were never signed.

:::warning[Have a lawyer review this]

Whether a signed document may be kept after a person asks for erasure, and for how long, depends on the agreement and on the law that applies, such as a limitation period or the exception for legal claims. The module doesn't decide that and has no retention period: signed requests stay until someone removes them. Decide with a lawyer how long the business keeps them.

:::

Records that keep the evidence themselves follow their own module: an erased person's [waiver](waivers.md#personal-data) signatures lose the signer's name and signature, while a waiver signed through a link also has its signature request, which is kept. With **Timeline** on, the entries of a person's requests are erased too, on records they never signed a document of. Where they signed one, the timeline keeps naming them like the document does, and the result has a warning. The evidence of an accepted [estimate](invoicing.md) is not changed by an erasure.

## Recipes and deployment

Signature requests are evidence tied to this site's keys, so no recipe or deployment step moves them. The settings are exported with the **Signature settings** deployment step and imported with Orchard Core's `Settings` step:

```json
{
  "name": "Settings",
  "SignatureSettings": {
    "ConsentText": "By signing I agree to use an electronic signature.",
    "ConsentTextVersion": 2,
    "LinkLifetimeDays": 30
  }
}
```
