---
sidebar_label: Waivers
title: Waivers
user_manual: user-manual/administration/waivers
description: "Versioned waivers and consent forms, re-signing, guardian signatures, and checks that gate registration or check-in."
---

**Waivers** keeps the waivers and consent forms people sign, such as a liability waiver, a media consent or a code of conduct. A document's text is kept in versions; a new version can ask everyone to sign again, and a re-sign interval asks for a new signature every few days or months, or each season. A signed-in person signs for themself, or a parent or guardian signs for someone in their care, by typing their name or drawing their signature. Other modules ask the compliance service whether a person has signed what they need, to gate a registration or a check-in.

The video shows the document, its versions and the signing pages from the admin and from the person's side.

<YouTube video="waivers" title="Video overview of waivers and consent forms: adding one, signing it, a new version, who signed, and withdrawing" />

Agreements (contracts with accounts and their hours) and Consent (who may be contacted on which channel) are other concepts: a signed waiver is a record of its own, kept here.

It is three projects:

| Project | Holds |
| --- | --- |
| `CrestApps.OrchardCore.Waivers.Abstractions` | `WaiverDocument`, `WaiverDocumentVersion`, `WaiverResignInterval`, `WaiverSignature`, `WaiverStanding`, `WaiverCompliance`, `WaiverSignRequest`, `IWaiverSignatureService`, `IWaiverComplianceService`, `IWaiverSignatureObserver`, `WaiverLinks`, `WaiversPermissions`, `WaiversConstants` |
| `CrestApps.OrchardCore.Waivers.Core` | The YesSql stores and indexes, the document rules (`WaiverDocumentHandler`), `WaiverDocumentVersions`, `WaiverStandings`, the signature and compliance services, the dependent party source and member source, `AddWaiversCore()` |
| `CrestApps.OrchardCore.Waivers` | The **Waivers and Consent Forms** feature: the admin pages, the **My waivers** and signing pages, the recipe and deployment steps |

## The document

| Value | Meaning |
| --- | --- |
| `Name`, `Description` | What people call it, unique among the documents, and a sentence shown to the people asked to sign it |
| `IsActive` | A retired document is not offered for signing and no one is asked to sign it; its signatures are kept |
| `SignatureMethods` | `Typed` (the signer types their full name, which must match the name they gave), `Drawn` (a PNG drawing) and `Click` (the signer ticks a box), at least one |
| `AskOnlyWhereNeeded` | Only the features that name the document ask for it, such as a checkout. **My waivers** and a `CheckAsync` without document ids leave it out |
| `AllowSigningOnBehalf` | Whether a parent or guardian may sign it for someone in their care |
| `ResignInterval` | `Never` (until a new version asks), `Days` or `Months` with a `Value`, or `Season` with a `SeasonStartMonth` and `SeasonStartDay` (never February 29): a signature counts until the next season starts, at midnight in the site's time zone |
| `Versions` | The published versions, oldest first: `Number`, the sanitized HTML `Body`, `RequiresResign`, `ChangeNote`, `PublishedUtc`, `PublishedByUserId`. The last one is the version people sign |
| `Properties` | Settings other modules keep on it |

`WaiverDocumentVersions.Publish` adds the next version unless the text is the current one; the first version always asks for signatures. The editor publishes a changed text when it is saved. A version never changes, so a signature always names the text that was signed. The handler checks the name, the ways to sign, the interval and the versions, and sanitizes every version's text, for the editor and recipes alike. A document someone signed can't be deleted; retire it instead.

## Signatures

A `WaiverSignature` records the document and `VersionNumber`, `SignedFor` (a `PartyRef`) and `SignedForName`, the signer (`SignerUserId`, `SignerName`, `Relationship`: `Self`, `Parent`, `LegalGuardian`, `Other`), how (`Method`, `TypedSignature` or `DrawnSignature`), when (`SignedUtc`) and its `Evidence`: the shared [`AssentEvidence`](signatures.md#what-makes-the-evidence-hold-up) with the version, the SHA-256 of its text, the browser and the address. A signature made before the evidence was kept has none, and its page still opens. A signature is never changed; `IWaiverSignatureService.WithdrawAsync` withdraws one (`WithdrawnUtc`, `WithdrawnByUserId`, `WithdrawnReason`) and the record stays.

`IWaiverSignatureService.SignAsync` is the only way to sign: the document must be active, the version the signer read must be the current one, a typed signature must match the signer's name and a drawing must be a PNG. Signing for someone else needs a document that allows it, a relationship and the person's name. Every `IWaiverSignatureObserver` is told after a signature is recorded or withdrawn.

### Signing for someone in your care

The person signed for is any party:

- The signer's own user party (`User:{userId}`), when they sign for themself.
- A **dependent** (`WaiversConstants.DependentPartyKind`, `Dependent`): someone in the signer's care who has no record of their own on the site, such as a child. Pass `Dependent` with an empty id to add one; the service gives them an id. The guardians who signed for a dependent are its members (an `IPartyMemberSource`), and the dependents can be found and named through the party directory (an `IPartySource`, searched with **View signed waivers and consents**).
- A party of another kind that a module keeps, such as a contact or a club's player record. `CanSignForAsync` lets a user sign for it when the party membership of its kind says they may act for it, so the module that keeps the people registers an `IPartyMemberSource` for its kind.

## Gating on waivers

`IWaiverComplianceService` answers "has this person signed what they need?":

```csharp
var compliance = await waiverCompliance.CheckAsync(new PartyRef("Player", playerId), [liabilityId, mediaId]);

if (!compliance.IsMet)
{
    // Send the guardian through every document still needed, then back.
    return Redirect(Url.Content(WaiverLinks.Sign(compliance.Party, [liabilityId, mediaId], returnUrl: Url.Action("Register"))));
}
```

`CheckAsync` without documents asks about every active document. Each `WaiverStanding` says `Signed`, `SignAgain` (with `SignAgainReason`: `NewVersion` or `IntervalPassed`) or `NotSigned`, the signature that counts and `ValidUntilUtc`. Ids of missing or retired documents are left out. `HasSignedAsync` returns `IsMet` alone. `WaiverStandings.Evaluate` is the rule itself, for a page or report that already holds the signatures.

## Pages

| Page | Address | Permission |
| --- | --- | --- |
| **Content** → **Waivers**: the documents, with their status, version, interval and whether guardians may sign | `/Admin/waivers` | **Manage waiver and consent documents** |
| The editor: **General**, **Signing**, **Text** (saving a changed text publishes the next version; clear **Everyone signs the new version again** for a small change) and **Versions** | `/Admin/waivers/edit/{id}` | **Manage waiver and consent documents** |
| **Content** → **Signed waivers**: every signature, newest first, filtered by waiver and searched by name, with whether it still counts | `/Admin/waivers/signatures` | **View signed waivers and consents** |
| A signature: the text signed, the drawing or typed name, the standing, and **Withdraw** with a reason | `/Admin/waivers/signatures/{id}` | **View signed waivers and consents**; **Withdraw signed waivers and consents** to withdraw |
| **My waivers** (user menu): where the user and each person in their care stand, with **Sign** and **Sign again** | `/waivers` | **Sign waivers and consents for yourself or someone in your care** (Authenticated by default) |
| Signing: the text, who it is for, the signer's name, how they sign and their agreement. Without a `documentId`, it shows the next document still needed of `documents` for `for`, then goes to `returnUrl` | `/waivers/sign?documentId=&for=Kind:Id&documents=a,b&returnUrl=` | **Sign waivers and consents for yourself or someone in your care** |

The drawn signature uses the shared `SignaturePad` shape and `signature-pad` script of the Resources module, which Surveys' signature question uses too.

## Signing links

The **Waiver Signing Links** feature (`CrestApps.OrchardCore.Waivers.SigningLinks`, which depends on [Signatures](signatures.md)) sends a waiver to someone as a single-use link they sign without an account. **Request a signature** on a document's row (`/Admin/waivers/{id}/request-signature`) asks who it is for, who signs and what they are to them, and e-mails the link or shows it once. A link for a member who signs for themself works for that member, whatever address it went to, and for whoever isn't signed in: another account, such as staff at a counter, has to sign out first. It needs **Withdraw signed waivers and consents**, the permission to manage signatures.

Code sends a waiver with `IWaiverSigningLinkService.CreateAsync`, such as a page where the waiver is signed next to something else (leave `SendEmail` off and use the link in the result):

```csharp
var result = await waiverLinks.CreateAsync(new WaiverSigningLinkCreate
{
    DocumentId = waiver.ItemId,
    SignedFor = new PartyRef(PartyKinds.Customer, customer.ItemId),
    SignerName = customer.Name,
    SignerEmail = customer.Email,
    SendEmail = true,
});
```

Always use it rather than a signature request of your own: only its requests say who the waiver signature is for. A signed waiver request without that is logged, and no waiver signature is recorded.

`WaiverSigningLinkObserver` records the waiver signature when the link is signed, with the request's evidence and under the request's id, so it is recorded once. When recording fails, or the feature is off when the link is signed, it is tried again later: turn the feature back on within about a week, or use **Try again now** on the signature request. The signature is of the version that was sent, even when a newer one was published or the waiver was retired since: the person signed that text. A newer version that asks for new signatures then asks them again, as it asks anyone.

A waiver that someone still has a link to, or that was signed through one, can't be deleted from its page: revoke the request first, or retire the waiver. When other code deletes it, its open links are revoked. Both need the feature to be on, so don't delete a waiver while the feature is off and its links are still open.

## Personal data

`WaiverPersonalDataContributor` finds the signatures of the person's user account: those they made and those made for them. A waiver a user signed for themself counts as signed by them, also when they used a link without being signed in. A waiver signed through a link by someone without an account has no user, so it isn't found or changed here; its signature request is listed by the signer's e-mail address. An export has each signature with the names, the way it was signed and, for the person who signed, the drawing, the browser and the address. An erasure keeps each signature with its document, version, time, relationship and the SHA-256 of the text, and removes the names, the typed name, the drawing, and the evidence's name, e-mail address, user, browser and address. So the record still says that a waiver was signed, but no longer by whom. A waiver signed through a link also has its signature request, which [Signatures keeps whole](signatures.md#personal-data-and-what-an-erasure-keeps). Of a link nobody signed, an erasure removes who the waiver was for, together with the request's text and title (`WaiverSignatureRequestEraser`), also while **Waiver Signing Links** is off.

:::warning[Have a lawyer review this]

A liability waiver may have to be kept with the signer's name until claims can no longer be made. If your business needs that, don't run the erasure for that person before a lawyer has said so.

:::

## Recipes and deployment

The `WaiverDocuments` step carries the documents with their versions, and the `WaiverSignatures` step the signatures, each in an array matched by `ItemId` (an Orchard unique id; leave it out to create a record), with a schema for each. The **Waiver documents** and **Waiver signatures** deployment steps export every record.

```json
{
  "name": "WaiverDocuments",
  "Documents": [
    {
      "Name": "Liability waiver",
      "IsActive": true,
      "SignatureMethods": "Typed, Drawn",
      "AllowSigningOnBehalf": true,
      "ResignInterval": { "Kind": "Season", "SeasonStartMonth": 9, "SeasonStartDay": 1 },
      "Versions": [
        { "Number": 1, "Body": "<p>I understand the risks of the activities...</p>", "RequiresResign": true }
      ]
    }
  ]
}
```
