---
name: crestapps-signatures
description: How to get a document signed, or keep proof that someone agreed to something, with the CrestApps Signatures building block (CrestApps.OrchardCore.Signatures) instead of writing another signing link, signature form or evidence record. Use when a module needs a signature or an acceptance on a record, a signing link for someone without an account, a consent text with a version, the hash of a signed document, a signed copy PDF, or reacting when a document is signed or declined. Covers ISignatureRequestService, SignatureRequestCreate, AssentEvidence, IAssentEvidenceFactory, AssentCapture, AddAssentEvidence, EvidenceAddresses, ISignatureObserver, ISignatureCertificateContributor and the workflow activities.
license: Apache-2.0
metadata:
  author: CrestApps Team
  version: "1.0"
---

# Building on Signatures

Signatures owns the proof that someone agreed to something. Never add another signed-link signing page, another "accepted by, at, from" record, another hash of a signed text or another setting for keeping the signer's address. Module projects reference `CrestApps.OrchardCore.Signatures.Abstractions`; a `.Core` library that needs the services references `Signatures.Core`.

## Pick one of two ways

| You have | Use |
| --- | --- |
| A document to send to a person, who may have no account | A signature request: `ISignatureRequestService.CreateAsync`. Your feature depends on `SignaturesConstants.Features.Signatures` |
| Your own page where the person already agrees (a checkout, an estimate, a waiver) | `IAssentEvidenceFactory.CreateAsync(AssentCapture)`, kept on your record as `AssentEvidence`. Call `services.AddAssentEvidence()`; the feature doesn't have to be on |

## Send a request

1. Check the user's permission first; the service trusts its caller.
2. `CreateAsync(new SignatureRequestCreate { Owner, DocumentTitle, DocumentVersion, DocumentText, DocumentIsHtml, Signer, Methods, SendEmail, Initialize })`. `Owner` is a `RecordRef` of your record. The request keeps its own copy of the text, sanitized and without what the page would hide (`display: none`, `visibility: hidden`, `d-none`…), and its SHA-256. Encode every value a visitor typed before you put it in HTML: their markup could close or add a clause. `Message` is a note shown apart from the document and not signed.
3. Keep your data on the request with `Initialize = request => request.Put(new YourMetadata { ... })`. Never change the text there: it throws.
4. Show `result.SignUrl` once when no e-mail was sent. It can't be read back; `RenewLinkAsync` makes a new one.
5. Implement `ISignatureObserver.SignedAsync`, return at once when `request.Owner.Kind` isn't yours, and register it with `AddSignatureObserver<T>()`. It runs after the signature is saved, in its own scope, so nothing you validate there can refuse it. **Throw** when you could not record it: the queue tells you again later. **Make it safe to run twice**: keep the request's id on what you write and look for it first. Return `true` from `RunsAfterResponse` when it takes long. Record what was signed even when your record changed since. The request keeps the type names of the observers registered when it was made, so one whose feature is off at the answer is told once it is back: never rename or move an observer without thinking of the requests already sent.
6. `CreateAsync` saves your session before it sends the e-mail: change your own records first. Check `result.EmailSent`.
7. The signed copy belongs to the signature request, not to your record. Link to the request; never copy, move or delete the file. When your kind has an `IAttachmentAccessProvider`, staff also need its `CanViewAsync` to open the request and read the copy.

`WaiverSigningLinkObserver` and `WaiverSigningLinkService` (Waivers) are the example. To send a waiver, call `IWaiverSigningLinkService`; a signature request made any other way records no waiver signature.

## Rules that keep the evidence worth something

- The signer is who the request says, not who happens to be signed in. Read `Evidence.SignerUserId`; `OtherSignedInUserId` is a bystander, and never the signer.
- Hide a download with `request.HasSignedCopy()`, check it again before you call `GetAsync` for a visitor, and expect `ISignatureCertificateService.GetAsync` to return `null`: no copy is made when no installed font can write every character, or when the text runs from right to left. The request's `CertificateProblem` says which. Never render a signed text with `IBusinessDocumentPdfRenderer.RenderAsync`, which writes `?` for what the font lacks; use `RenderExactAsync`.
- Hash exactly what the person saw, and make it checkable for years. For a page made of many values, write them as one text in a fixed, versioned format with `KeepDocumentText = true`, as `EstimateAcceptanceText` does. Never hash a serialized model: a property added later makes every old hash look wrong. When what the person reads changes, add the next format version. Write it from the document the page showed, and have the page post back its SHA-256, so a text that changed while it was read is refused.
- Store only what was shown: an empty `ConsentText` when the page showed no statement.
- Never put the token of a link in the address of a page: any script on the page reads it. The signing page swaps it for a cookie first (`SigningLinkCookies`).
- Print a certificate only through `ISignatureCertificateService`, which refuses a text that no longer matches; `VerifyAsync` says whether a request is intact.
- When staff need a permission of your own to revoke the request of your record or make a new link for it, register an `ISignatureOwnerProvider` with `AddSignatureOwnerProvider<T>()`. Its `LinkShownAsync` tells you when a link is shown to staff.
- Never edit `AssentEvidence` after it is made, and never set a request's `Status` or `Evidence` yourself: every change goes through `ISignatureRequestService`, which holds the request's lock.
- An agreement staff write down for someone is `AssentMethod.Recorded` with `RecordedByUserId`, without an address or a browser: those would be the staff member's.
- Read the visitor's address with `IClientIPAddressAccessor` and pass it as `RemoteAddress`; the factory keeps it the way the settings say. `RevealAddress(evidence)` returns it when it can be read back.
- Don't tell a link's holder about anyone else: no other signers, and nothing at all for `SignatureLinkState.WrongPerson` and `Replaced`.
- What you `Put` on a request about a person is cleared by your `ISignatureRequestEraser` when a request that was never signed is erased. Register it with `AddSignatureRequestEraser<T>()` in your `.Core` registration, so it works while the feature that sends links is off (`WaiverSignatureRequestEraser`).
- A personal data contributor doesn't clear signed evidence without a decision. Signed requests are kept whole, with a warning in `context.Result.Warnings`; say in your docs what your record does.

## Tests

`tests/CrestApps.OrchardCore.Signatures.IntegrationTests` runs the signing page on a real site through the shared `OrchardTestHost`, including two people signing one link at once. A test that builds the services by hand registers `AddAssentEvidence()`.

See `src/CrestApps.Docs/docs/modules/signatures.md` and `docs/engineering/building-blocks.md`.
