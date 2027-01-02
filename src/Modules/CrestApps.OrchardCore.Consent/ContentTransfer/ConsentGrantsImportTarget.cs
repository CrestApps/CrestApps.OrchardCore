using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.Consent.Services;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Consent.ContentTransfer;

/// <summary>
/// Imports consents a business already holds: one row per consent. A row that lacks what makes it a proof is
/// incomplete and gives no consent, and a row of a person who said stop is refused.
/// </summary>
internal sealed class ConsentGrantsImportTarget : IContentTransferRecordImporter
{
    public const string TargetName = "Consent.ConsentGrant";

    private const string AddressColumn = "Address";
    private const string ChannelColumn = "Channel";
    private const string KindColumn = "Kind";
    private const string PurposesColumn = "Purposes";
    private const string WordingColumn = "Wording";
    private const string TechnologiesColumn = "Technologies";
    private const string GivenColumn = "Given";
    private const string EndsColumn = "Ends";
    private const string MethodColumn = "Method";
    private const string BasisColumn = "Basis";
    private const string SellerColumn = "Seller";
    private const string FormColumn = "Form";
    private const string EvidenceColumn = "Evidence";
    private const string ContactColumn = "ContactId";

    private static readonly string[] _addressNames = ["Phone", "PhoneNumber", "Email", "EmailAddress"];
    private static readonly string[] _wordingNames = ["ConsentText", "Text"];
    private static readonly string[] _givenNames = ["GivenUtc", "Date", "ConsentDate"];
    private static readonly string[] _evidenceNames = ["EvidenceLocation", "Proof"];

    private readonly IConsentGrantService _grants;
    private readonly IConsentService _consent;
    private readonly ConsentGrantDescriptions _descriptions;
    private readonly IPhoneNumberService _phoneNumbers;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    public ConsentGrantsImportTarget(
        IConsentGrantService grants,
        IConsentService consent,
        ConsentGrantDescriptions descriptions,
        IPhoneNumberService phoneNumbers,
        ILocalClock localClock,
        IStringLocalizer<ConsentGrantsImportTarget> stringLocalizer)
    {
        _grants = grants;
        _consent = consent;
        _descriptions = descriptions;
        _phoneNumbers = phoneNumbers;
        _localClock = localClock;
        S = stringLocalizer;
    }

    public string Name => TargetName;

    public string DisplayName => S["Consents"];

    public bool IsContentType => false;

    public Task<bool> AuthorizeAsync(ClaimsPrincipal user, IAuthorizationService authorizationService)
    {
        ArgumentNullException.ThrowIfNull(authorizationService);

        return authorizationService.AuthorizeAsync(user, ConsentPermissions.ManageConsentGrants);
    }

    public Task<IReadOnlyCollection<ImportColumn>> GetColumnsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyCollection<ImportColumn>>(
        [
            new ImportColumn
            {
                Name = AddressColumn,
                IsRequired = true,
                AdditionalNames = _addressNames,
                Description = S["The phone number with its country code, or the e-mail address. One row for each number."],
            },
            new ImportColumn
            {
                Name = ChannelColumn,
                IsRequired = true,
                Description = S["What the person agreed to: 'Phone' for calls, 'SMS' for texts or 'Email'. A consent to both calls and texts takes two rows."],
                ValidValues = [.. ConsentChannels.All],
            },
            new ImportColumn
            {
                Name = KindColumn,
                IsRequired = true,
                Description = S["'ExpressWritten' when the person agreed in writing, also on a screen, 'Express' when they said it, or 'Implied' when it follows from a purchase, a question or a contract."],
                ValidValues = [.. Enum.GetNames<ConsentGrantKind>()],
            },
            new ImportColumn
            {
                Name = PurposesColumn,
                IsRequired = true,
                Description = S["The purposes the wording names, separated by commas or semicolons: 'Marketing', 'Informational' or 'Transactional'."],
            },
            new ImportColumn
            {
                Name = GivenColumn,
                IsRequired = true,
                AdditionalNames = _givenNames,
                Description = S["When the person agreed, such as 2026-03-31 or 2026-03-31 14:05, in the site's time zone."],
            },
            new ImportColumn
            {
                Name = WordingColumn,
                AdditionalNames = _wordingNames,
                Description = S["The exact wording the person agreed to. A row without it is incomplete, unless the consent is implied."],
            },
            new ImportColumn
            {
                Name = MethodColumn,
                Description = S["How it was given: 'WebForm', 'Paper', 'Signature', 'PhoneCall', 'Message' or 'InPerson'. A row without it is incomplete, unless the consent is implied."],
                ValidValues = [.. ConsentGrantMethods.All],
            },
            new ImportColumn
            {
                Name = TechnologiesColumn,
                Description = S["What the wording names in words, separated by commas or semicolons: 'AutomatedDialing', 'ArtificialVoice' or 'PrerecordedVoice'. Leave it empty when it names none."],
            },
            new ImportColumn
            {
                Name = BasisColumn,
                Description = S["What an implied consent follows from: 'purchase', 'inquiry' or 'relationship'."],
                ValidValues = [.. ConsentBases.All],
            },
            new ImportColumn
            {
                Name = EndsColumn,
                Description = S["When it ends, optional. An implied consent without it takes the end the law of the person's place gives it."],
            },
            new ImportColumn
            {
                Name = SellerColumn,
                Description = S["The company the person agreed to hear from, when it isn't this site."],
            },
            new ImportColumn
            {
                Name = FormColumn,
                Description = S["The page, the form or the event where the person agreed, optional."],
            },
            new ImportColumn
            {
                Name = EvidenceColumn,
                AdditionalNames = _evidenceNames,
                Description = S["Where the signed form, the recording or the message can be found, optional."],
            },
            new ImportColumn
            {
                Name = ContactColumn,
                Description = S["The ID of the CRM contact the person is, optional."],
            },
        ]);

    public async Task ImportAsync(ContentTransferImportBatch batch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        foreach (var row in batch.Rows)
        {
            cancellationToken.ThrowIfCancellationRequested();

            await ImportAsync(batch, row, cancellationToken);
        }
    }

    private async Task ImportAsync(ContentTransferImportBatch batch, ContentTransferImportRow row, CancellationToken cancellationToken)
    {
        var request = await ReadAsync(batch, row);

        if (request is null)
        {
            return;
        }

        var problems = await _grants.ValidateAsync(request, cancellationToken);

        if (problems.Count > 0)
        {
            row.Fail(string.Join(' ', problems.Select(_descriptions.DescribeProblem)), S["Incomplete"]);

            return;
        }

        foreach (var purpose in request.Purposes)
        {
            var status = await _consent.GetAsync(new ConsentQuery
            {
                Channel = request.Channel,
                Address = request.Address,
                ContactKind = request.ContactKind,
                ContactId = request.ContactId,
                Purpose = purpose,
                // A do-not-call registry isn't the person's stop to this business; the consent may be what sets it aside.
                ExcludedSources = [ConsentSourceNames.DoNotCallLists],
            }, cancellationToken);

            if (status.HasOptedOut)
            {
                row.Fail(S["The person asked not to be contacted. An import never undoes that; only the person can agree again."], S["Refused"]);

                return;
            }
        }

        await _grants.RecordAsync(request, cancellationToken);
    }

    private async Task<ConsentGrantRequest> ReadAsync(ContentTransferImportBatch batch, ContentTransferImportRow row)
    {
        if (!Enum.TryParse<ConsentGrantKind>(row.Get(KindColumn), ignoreCase: true, out var kind) || !Enum.IsDefined(kind))
        {
            row.Fail(S["The kind is 'ExpressWritten', 'Express' or 'Implied'."], S["Incomplete"]);

            return null;
        }

        var (isGivenRead, givenUtc) = await ReadDateAsync(row.Get(GivenColumn, _givenNames));
        var (isEndRead, endsUtc) = await ReadDateAsync(row.Get(EndsColumn));

        if (!isGivenRead || !isEndRead)
        {
            row.Fail(S["A date can't be read. Write it as year, month and day, such as 2026-03-31."], S["Incomplete"]);

            return null;
        }

        var address = row.Get(AddressColumn, _addressNames);
        var channel = row.Get(ChannelColumn);

        return new ConsentGrantRequest
        {
            Channel = ConsentChannels.All.FirstOrDefault(known => string.Equals(known, channel, StringComparison.OrdinalIgnoreCase)),
            Address = address?.Contains('@', StringComparison.Ordinal) == true ? address : PhoneNumberNormalization.ToE164OrTrimmed(address, _phoneNumbers),
            ContactKind = row.Get(ContactColumn) is null ? null : ConsentContactKinds.Contact,
            ContactId = row.Get(ContactColumn),
            Kind = kind,
            Basis = row.Get(BasisColumn)?.ToLowerInvariant(),
            Purposes = Canonical(Split(row.Get(PurposesColumn)), [ConsentPurposes.Marketing, ConsentPurposes.Informational, ConsentPurposes.Transactional]),
            Technologies = Canonical(Split(row.Get(TechnologiesColumn)), ConsentTechnologies.All),
            Seller = row.Get(SellerColumn),
            Method = Canonical([row.Get(MethodColumn) ?? string.Empty], ConsentGrantMethods.All).FirstOrDefault(),
            Wording = row.Get(WordingColumn, _wordingNames),
            Form = row.Get(FormColumn),
            EvidenceLocation = row.Get(EvidenceColumn, _evidenceNames),
            GivenUtc = givenUtc,
            EndsUtc = endsUtc,
            UserId = batch.Entry.Owner,
            Source = ConsentGrantSources.Import,
        };
    }

    private async Task<(bool IsRead, DateTime? Utc)> ReadDateAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return (true, null);
        }

        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var value))
        {
            return (false, null);
        }

        // A time with an offset is exact; one without is at the site's clock.
        return (true, value.Kind == DateTimeKind.Utc ? value : await _localClock.ToUtcLenientAsync(value));
    }

    private static string[] Split(string text)
        => (text ?? string.Empty).Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string[] Canonical(string[] values, IReadOnlyList<string> known)
        => [.. values.Where(value => value.Length > 0).Select(value => known.FirstOrDefault(name => string.Equals(name, value, StringComparison.OrdinalIgnoreCase)) ?? value)];
}
