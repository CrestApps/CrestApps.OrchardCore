# Signatures

Gets a document signed by someone who has no account, and keeps the proof.

- A module asks for a signature on any record with `ISignatureRequestService`. The person opens a single-use link on a
  phone or a computer, reads the document, and draws, types or clicks to agree, or declines.
- The request keeps its own copy of the text with its SHA-256, so what is signed is what was sent. Signing runs once per
  request, even when two requests arrive together.
- One evidence record, `AssentEvidence`, says who agreed to what, when, how and from where. Estimates and Waivers keep
  it on their own records through `IAssentEvidenceFactory`.
- The signed copy is a certificate PDF kept as an encrypted attachment of the request.
- Timeline entries, workflow events and a **Request Signature** task come with it.

See the [documentation](https://orchardcore.crestapps.com/docs/modules/signatures).
