---
sidebar_label: Signatures
title: Signatures
description: "Follow the documents you sent for signature: who signed and when, the signed copy, new links, and the consent text."
technical_manual:
  - modules/signatures
---

A signature request asks one person to sign one document. They get a link, open it on a phone or a computer, and sign without an account. You see here what was sent, what is signed, and the proof of each signature.

| You need | |
| --- | --- |
| **Feature** | Signatures. To send a waiver as a link, also **Waiver Signing Links** |
| **Permission** | **View signature requests and their evidence** to see requests; **Manage signature requests** to send a new link, revoke a request and change the settings |
| **Menu** | **Content** → **Signature requests**; **Settings** → **Signatures** |

<AskYourAdmin />

## Send a document

Requests are made from the record to sign. For a waiver, see [Send a waiver as a link](waivers.md#send-a-waiver-as-a-link). A site can also send documents from a workflow with the **Request Signature** task.

When the person has an e-mail address, the link is sent to them. Otherwise the page shows the link once: copy it and send it only to that person, because anyone who has the link can sign as them.

## What the person sees

1. The document, with who it is for and until when the link works.
2. **How do you want to sign?**: **Draw my signature**, **Type my name** or **Agree with a click**, as far as the document allows them.
3. The agreement box with the consent text, and **Sign**.

A name can have letters of any language, but no emoji or other symbols.

Your note, if you wrote one, is above the document and marked as not part of it. After signing they can download their signed copy. **I don't want to sign** lets them decline and say why. A declined request can't be signed later: send a new one. A link signs once; opened again, it says the document is signed.

Someone who is signed in to the site as another person is told that the link is for someone else.

The page stays open for 8 hours. After that, or in another browser, it asks the person to open the link in their e-mail again.

## Follow your requests

**Content** → **Signature requests** lists every request, newest first, with the document, the signer and the status. Search by name, e-mail or document, and filter by status:

| Status | Meaning |
| --- | --- |
| **Waiting to be signed** | Not answered yet |
| **Signed** | Signed |
| **Declined** | The person said no; the request shows their reason |
| **Expired** | The time to sign has passed |
| **Revoked** | Someone took the request back |

Open a request to see the proof: who it was sent to and the name that was signed, marked **Another name** when they differ, when and how it was signed, the signature, the exact text and its fingerprint (SHA-256), the consent text, the browser and the network address. **Download signed copy** gives the certificate as a PDF.

The page warns you when something is wrong:

- **The text of this request was changed.** The text no longer matches its fingerprint, so it proves nothing. The signed copy made at the time still shows what was signed.
- **There is no signed copy of this document.** The server has no font for some characters of the document, a name or the proof, such as **£** or **é**, and a copy with those missing is never made. (Your note to the signer doesn't count: when it can't be shown, the copy says so.) The page lists them. Ask your administrator to install a font that has them, then choose **Try again now**. For text that runs from right to left, and for emoji, no font helps. The signature is valid either way.
- **Not everything after this request is done yet.** The signature is safe, but the signed copy could not be made, or another part of the site was not told. It is tried again by itself; **Try again now** does it at once.

- **Send a new link** when a link was lost or has expired. The earlier link stops working and the time to sign starts again. Without an e-mail address, the page shows the new link to copy.
- **Revoke** when a request was sent by mistake. Its link stops working and the record stays.

## Settings

**Settings** → **Signatures**:

- **Days a signing link works**: 30 unless you change it.
- **Consent text**: shown at the agreement box. Leave it empty for the built-in text. A changed text makes a new version, and each signature keeps the text it was shown.
- **Keep the address of a signer**: **Hashed**, **Encrypted**, **Plain text** or **Disabled**. Encrypted and Plain text are the stronger proof, because the address can be shown later.

## When someone asks you to erase their data

Signed documents are kept with their proof and signed copies, and the result of the erasure says how many. Requests the person never signed lose their name, e-mail address and document, and links that still waited stop working. The timeline of a record keeps the name of a person who signed a document of it. Ask a lawyer how long your business has to keep signed documents.
