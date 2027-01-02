---
name: crestapps-eft-file-format
description: Add another country's EFT bank file standard to CrestApps.OrchardCore, or make EFT files from a module. Use when implementing IEftFileFormat, adding a format's originator settings, calling IEftFileService, or adapting to a bank's own rules for CPA 005 files.
license: Apache-2.0
metadata:
  author: CrestApps Team
  version: "1.0"
---

# EFT file formats

EFT Origination (Banking) makes every EFT file. A format only checks and writes. Read `src/CrestApps.Docs/docs/modules/eft.md` first. The model is `Cpa005FileFormat` in `src/Core/CrestApps.OrchardCore.Banking.Core/EftOrigination/Formats`.

## The contract: `IEftFileFormat`

| Member | Required | Rule |
| --- | --- | --- |
| `Name` | Yes | Stored on originators. Never change it. |
| `DisplayName` | Yes | A static `LocalizationSource`, marked `[JsonIgnore]`. |
| `Countries`, `Currencies` | Yes | Decide which accounts the files reach. |
| `ValidateOriginator` | Yes | Name the setting in each `ValidationResult`, so the message shows next to its field. |
| `GetNumbering` | Yes | The series, the first number and the largest. Originators the bank sees as one share a series. |
| `CheckArrivalDate` | Yes | Refuse a day too far ahead. The service refuses past days. |
| `Validate` | Yes | Refuse everything you can. Account numbers are empty here on purpose. |
| `Write` | Yes | Bytes, a file name and a content type. It must succeed again with the real number. |
| `GetNextArrivalDate` | No | Override it with the country's bank holidays. The default is the next weekday. |

## Checklist for a new format

1. Put a large file writer in a library with no reference to Banking, as `Eft.Core` is.
2. Keep the settings in a class of their own in the originator's `Properties`: `profile.Put(settings)` and `profile.TryGet<T>(out var settings)`.
3. Add a `DisplayDriver<EftOriginatorProfile>` that shows its cards only for your format, and register it after the generic one.
4. Add an `IEftFormatSettingsSchema` with `AddSingleton`, so the recipe schema describes the settings.
5. Register the format with `AddEftFileFormat<T>()`.
6. Add an `IBankRoutingValidator` with `AddBankRoutingValidator<T>()` when the country's numbers have a form to check.
7. Map `BankPaymentPurposes` to your codes, with a default for a purpose you don't know.
8. Test every refusal with no account number read, a file position by position against the standard, and the way from an originator to a released batch (`EftFileFormatSeamTests`).
9. Update `modules/eft.md`, `user-manual/finance/eft-files.md` and the changelog.

## Rules

- Never check a bank's name. What a bank adds to the standard is a setting of the format.
- Never add a disbursement provider, a method or a page for a country. `EftDisbursementProvider` serves every format.
- Make files only with `IEftFileService.CreateAsync`. Never take a file number or a reference yourself.
- Never log or show a full account number or the content of a file.
- Sending is not the format's work. Automatic delivery must become one transport shared with ACH.
- Say in the docs which banks accepted a file. Until one does, say that none has.
