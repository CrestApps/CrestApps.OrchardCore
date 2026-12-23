# Waivers

Waivers and consent forms people sign, such as a liability waiver, a media consent or a code of conduct.

- A document keeps its text in versions; a new version can ask everyone to sign again, and a re-sign interval asks for
  a new signature every few days or months, or each season.
- A signed-in person signs for themself, or a parent or guardian signs for someone in their care (a `Dependent`, or a
  party of a kind whose module says they may act for it), by typing their name or drawing their signature.
- Each signature records who signed, for whom, which version, when and how, and can be withdrawn with a reason.
- Other modules gate a registration or a check-in on `IWaiverComplianceService` and send people through what is still
  needed with `WaiverLinks.Sign`.
- The **Waiver Signing Links** feature sends a waiver as a single-use link signed without an account, through Signatures.
- The `WaiverDocuments` and `WaiverSignatures` recipe and deployment steps import and export the records.

See the [documentation](https://orchardcore.crestapps.com/docs/modules/waivers).
