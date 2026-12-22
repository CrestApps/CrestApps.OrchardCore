using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Agreements.ContentTransfer;

/// <summary>
/// Imports agreements with their entitlements from a file, one row per entitlement: the agreement's name, account, type or
/// kind, dates, currency and state, and an entitlement's name, kind, amount, period, rollover and overage rate. Rows with
/// the same agreement name and account make one agreement. A new agreement is added, and activated unless the file says
/// Draft; an agreement already there is changed only while it is a draft. A row that can't be read, and every row of an
/// agreement that isn't valid, fails with its reason.
/// </summary>
internal sealed class AgreementsImportTarget : IContentTransferRecordImporter
{
    /// <summary>
    /// The name imports of agreements are filed under.
    /// </summary>
    public const string TargetName = "Agreements.Agreement";

    private const string AgreementColumn = "Agreement";
    private const string AccountColumn = "Account";
    private const string TypeColumn = "Type";
    private const string KindColumn = "Kind";
    private const string StartColumn = "StartDate";
    private const string EndColumn = "EndDate";
    private const string CurrencyColumn = "Currency";
    private const string TimeZoneColumn = "TimeZone";
    private const string StatusColumn = "Status";
    private const string EntitlementColumn = "Entitlement";
    private const string EntitlementKindColumn = "EntitlementKind";
    private const string AmountColumn = "Amount";
    private const string PeriodColumn = "Period";
    private const string RolloverColumn = "Rollover";
    private const string OverageRateColumn = "OverageRate";

    private static readonly string[] _kinds =
    [
        AgreementKinds.RecurringService,
        AgreementKinds.BlockHours,
        AgreementKinds.Retainer,
        AgreementKinds.PerIncident,
        AgreementKinds.TimeAndMaterials,
        AgreementKinds.FixedPrice,
        AgreementKinds.Umbrella,
    ];

    private readonly IAgreementManager _agreements;
    private readonly AgreementStore _store;
    private readonly IAgreementTypeManager _types;
    private readonly IAgreementTypeService _typeService;
    private readonly IServiceProvider _services;
    private readonly IPartyDirectory _parties;
    private readonly ILocalClock _localClock;
    private readonly AgreementBillingOptions _billing;

    internal readonly IStringLocalizer S;

    public AgreementsImportTarget(
        IAgreementManager agreements,
        AgreementStore store,
        IAgreementTypeManager types,
        IAgreementTypeService typeService,
        IServiceProvider services,
        IPartyDirectory parties,
        ILocalClock localClock,
        IOptions<AgreementBillingOptions> billing,
        IStringLocalizer<AgreementsImportTarget> stringLocalizer)
    {
        _agreements = agreements;
        _store = store;
        _types = types;
        _typeService = typeService;
        _services = services;
        _parties = parties;
        _localClock = localClock;
        _billing = billing.Value;
        S = stringLocalizer;
    }

    public string Name => TargetName;

    public string DisplayName => S["Agreements"];

    public bool IsContentType => false;

    public Task<bool> AuthorizeAsync(ClaimsPrincipal user, IAuthorizationService authorizationService)
    {
        ArgumentNullException.ThrowIfNull(authorizationService);

        return authorizationService.AuthorizeAsync(user, AgreementsPermissions.ManageAgreements);
    }

    public Task<IReadOnlyCollection<ImportColumn>> GetColumnsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyCollection<ImportColumn>>(
        [
            new ImportColumn
            {
                Name = AgreementColumn,
                IsRequired = true,
                Description = S["The agreement's name. Rows with the same name and account make one agreement, one row per entitlement."],
            },
            new ImportColumn
            {
                Name = AccountColumn,
                IsRequired = true,
                Description = S["The account the agreement is with, by name or id."],
            },
            new ImportColumn
            {
                Name = TypeColumn,
                Description = S["The name of an agreement type to start from: its kind, term, currency, entitlements and coverage. The file's entitlements are added to the type's, or replace the type's entitlement of the same name."],
            },
            new ImportColumn
            {
                Name = KindColumn,
                Description = S["The kind of agreement, when no type is given."],
                ValidValues = [.. _kinds.Where(kind => AgreementBillingRules.Offers(_billing, kind))],
            },
            new ImportColumn
            {
                Name = StartColumn,
                Description = S["The first day of the agreement, as yyyy-MM-dd. Needed for a new agreement."],
            },
            new ImportColumn
            {
                Name = EndColumn,
                Description = S["The last day of the agreement, as yyyy-MM-dd. Empty keeps it open, or ends it after the type's term."],
            },
            new ImportColumn
            {
                Name = CurrencyColumn,
                Description = S["The three-letter code of the agreement's currency, such as USD. It is required when the agreement has an amount of money or an overage rate, unless its type gives it."],
            },
            new ImportColumn
            {
                Name = TimeZoneColumn,
                Description = S["The time zone the agreement's periods follow, such as America/New_York. Empty uses the site's."],
            },
            new ImportColumn
            {
                Name = StatusColumn,
                Description = S["Active adds the agreement in force; Draft adds it to be checked first. Empty is Active."],
                ValidValues = [nameof(AgreementStatus.Active), nameof(AgreementStatus.Draft)],
            },
            new ImportColumn
            {
                Name = EntitlementColumn,
                Description = S["The entitlement's name, such as Remote support hours. Empty when the row only describes the agreement."],
            },
            new ImportColumn
            {
                Name = EntitlementKindColumn,
                Description = S["What the entitlement gives."],
                ValidValues = _billing.MoneyEntitlements
                    ? [nameof(EntitlementKind.Hours), nameof(EntitlementKind.Money), nameof(EntitlementKind.Incidents), nameof(EntitlementKind.Unlimited)]
                    : [nameof(EntitlementKind.Hours), nameof(EntitlementKind.Incidents), nameof(EntitlementKind.Unlimited)],
            },
            new ImportColumn
            {
                Name = AmountColumn,
                Description = S["What each period gives: hours for Hours, an amount of money for Money, a number of incidents for Incidents. Empty for Unlimited."],
            },
            new ImportColumn
            {
                Name = PeriodColumn,
                Description = S["The period the amount is given for. Term gives it once for the whole agreement. Empty is Month."],
                ValidValues = [nameof(EntitlementPeriod.Term), nameof(EntitlementPeriod.Month), nameof(EntitlementPeriod.Quarter), nameof(EntitlementPeriod.Year)],
            },
            new ImportColumn
            {
                Name = RolloverColumn,
                Description = S["What happens to an unused amount at the end of a period. Empty is None: it expires."],
                ValidValues = [nameof(RolloverMode.None), nameof(RolloverMode.Carry)],
            },
            new ImportColumn
            {
                Name = OverageRateColumn,
                Description = S["The price of an hour past what an Hours entitlement gives. It is used only when the person who imports the file may view agreement money."],
            },
        ]);

    public async Task ImportAsync(ContentTransferImportBatch batch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        var types = (await _types.GetAllAsync(cancellationToken)).ToList();
        var timeZoneId = (await _localClock.GetLocalTimeZoneAsync())?.TimeZoneId;
        var owner = await FindOwnerAsync(batch.Entry.Owner);
        var seesMoney = _services.GetService<IAuthorizationService>() is { } authorization && await authorization.AuthorizeAsync(owner, AgreementsPermissions.ViewAgreementFinancials);

        // What a change of an agreement needs of a user is asked of them too.
        _services.GetService<AgreementChanges>()?.ActFor(owner);

        var groups = batch.Rows
            .Where(row => !row.Failed)
            .GroupBy(row => (Agreement: Value(row, AgreementColumn) ?? string.Empty, Account: Value(row, AccountColumn) ?? string.Empty), new KeyComparer());

        foreach (var group in groups)
        {
            var rows = group.ToList();

            if (group.Key.Agreement.Length == 0 || group.Key.Account.Length == 0)
            {
                Fail(rows, S["Give the agreement's name and its account."]);

                continue;
            }

            var account = await _parties.FindOneAsync(PartyKinds.Account, group.Key.Account, cancellationToken);

            if (!account.Found)
            {
                Fail(rows, account.Matches == 0
                    ? S["No account is named {0}.", group.Key.Account]
                    : S["More than one account is named {0}: give its id.", group.Key.Account]);

                continue;
            }

            // Read here, in the loop: an activation saves the work done so far, and an agreement read before it would be
            // saved again as a second one.
            var agreement = await _store.FindByAccountAndNameAsync(account.Party.Id, group.Key.Agreement, cancellationToken);
            var isNew = agreement is null;

            if (agreement is { Status: not AgreementStatus.Draft })
            {
                Fail(rows, S["The agreement {0} is in force, so an import doesn't change it. Amend it on its page instead.", agreement.Name]);

                continue;
            }

            AgreementType type = null;

            if (isNew)
            {
                (agreement, type) = await NewAsync(rows, types, cancellationToken);

                if (agreement is null)
                {
                    Fail(rows, S["No agreement type is named {0}.", Value(rows[0], TypeColumn)]);

                    continue;
                }

                agreement.Name = group.Key.Agreement;
                agreement.AccountId = account.Party.Id;
                agreement.TimeZoneId ??= timeZoneId;
            }

            var activate = isNew;
            var applied = new List<ContentTransferImportRow>();
            var storedCurrency = agreement.Currency;
            var changesCurrency = AgreementEditorRules.CanChangeCurrency(agreement, seesMoney, _services.GetServices<IAgreementTermsValidator>());

            foreach (var row in rows)
            {
                var (error, draft) = Read(row, agreement, seesMoney, changesCurrency);

                if (error is not null)
                {
                    row.Fail(error, S["Could not be read"]);

                    continue;
                }

                activate &= !draft;
                applied.Add(row);
            }

            if (applied.Count == 0)
            {
                continue;
            }

            if (isNew && agreement.StartDate == default)
            {
                Fail(applied, S["Give the first day of the agreement."]);

                continue;
            }

            // A type's term runs from the first day the file gives, unless the file gives the last day too.
            if (type?.TermMonths is { } months && !applied.Exists(row => Value(row, EndColumn) is not null))
            {
                agreement.EndDate = agreement.StartDate.AddMonths(months).AddDays(-1);
            }
            else if (type is not null && !applied.Exists(row => Value(row, EndColumn) is not null))
            {
                agreement.EndDate = null;
            }

            var validation = await _agreements.ValidateAsync(agreement, cancellationToken);

            if (!validation.Succeeded)
            {
                Fail(applied, string.Join(" ", validation.Errors.Select(failure => failure.ErrorMessage)));

                continue;
            }

            if (isNew)
            {
                await _agreements.CreateAsync(agreement, cancellationToken);
            }
            else
            {
                await _agreements.UpdateAsync(agreement, cancellationToken: cancellationToken);
            }

            if (activate)
            {
                // The lifecycle runs every agreement observer; it is resolved only when an imported agreement is
                // activated, so the import target can be created anywhere the target list is read.
                var result = await _services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreement.ItemId, AgreementAction.Activate, cancellationToken);

                if (!result.Succeeded)
                {
                    // The agreement is kept as a draft; the rows say why it isn't in force.
                    Fail(applied, S["The agreement was added as a draft but couldn't be activated: {0}", string.Join(" ", result.Errors)]);
                }
            }

            // A row's result is only why it failed, so a value that wasn't used is told there, though the rest is saved.
            foreach (var row in applied.Where(row => !row.Failed))
            {
                var ignored = new List<string>();

                if (!seesMoney && row.Get(OverageRateColumn) is not null)
                {
                    ignored.Add(OverageRateColumn);
                }

                if (!changesCurrency && Value(row, CurrencyColumn) is { } currency && !string.Equals(currency, storedCurrency, StringComparison.OrdinalIgnoreCase))
                {
                    ignored.Add(CurrencyColumn);
                }

                if (ignored.Count > 0)
                {
                    row.Fail(S["The row was imported, but {0} was ignored, because the person who imported the file may not view agreement money.", string.Join(", ", ignored)], S["Agreement money ignored"]);
                }
            }
        }
    }

    // The file is imported in the background, for the person who uploaded it; for someone who may nothing when they are gone.
    private async Task<ClaimsPrincipal> FindOwnerAsync(string userId)
        => !string.IsNullOrEmpty(userId)
            && _services.GetService<UserManager<IUser>>() is { } users
            && _services.GetService<IUserClaimsPrincipalFactory<IUser>>() is { } principals
            && await users.FindByIdAsync(userId) is { } user
                ? await principals.CreateAsync(user)
                : new ClaimsPrincipal(new ClaimsIdentity());

    // A new agreement from the type the first row names, or a blank one. Null when the type isn't found.
    private async Task<(Agreement Agreement, AgreementType Type)> NewAsync(List<ContentTransferImportRow> rows, List<AgreementType> types, CancellationToken cancellationToken)
    {
        var typeName = rows.Select(row => Value(row, TypeColumn)).FirstOrDefault(name => name is not null);

        if (typeName is null)
        {
            return (await _agreements.NewAsync(cancellationToken: cancellationToken), null);
        }

        var type = types.FirstOrDefault(candidate => string.Equals(candidate.Name, typeName, StringComparison.OrdinalIgnoreCase));

        return type is null ? (null, null) : (await _typeService.NewFromTypeAsync(type.ItemId, cancellationToken), type);
    }

    // Reads one row into the agreement: its agreement-level values and its entitlement. Returns why the row can't be
    // read, and whether it asks for a draft.
    private (string Error, bool Draft) Read(ContentTransferImportRow row, Agreement agreement, bool seesMoney, bool changesCurrency)
    {
        var draft = false;

        if (Value(row, KindColumn) is { } kindText)
        {
            var kind = _kinds.FirstOrDefault(candidate => string.Equals(candidate, kindText.Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase));

            if (kind is null)
            {
                return (S["The kind {0} isn't a kind of agreement.", kindText], false);
            }

            agreement.Kind = kind;
        }

        if (Value(row, StartColumn) is { } startText)
        {
            if (!TryParseDate(startText, out var start))
            {
                return (S["The first day {0} isn't a date: write it as yyyy-MM-dd.", startText], false);
            }

            agreement.StartDate = start;
        }

        if (Value(row, EndColumn) is { } endText)
        {
            if (!TryParseDate(endText, out var end))
            {
                return (S["The last day {0} isn't a date: write it as yyyy-MM-dd.", endText], false);
            }

            agreement.EndDate = end;
        }

        if (changesCurrency && Value(row, CurrencyColumn) is { } currency)
        {
            agreement.Currency = currency.ToUpperInvariant();
        }

        if (Value(row, TimeZoneColumn) is { } timeZone)
        {
            agreement.TimeZoneId = timeZone;
        }

        if (Value(row, StatusColumn) is { } statusText)
        {
            if (string.Equals(statusText, nameof(AgreementStatus.Draft), StringComparison.OrdinalIgnoreCase))
            {
                draft = true;
            }
            else if (!string.Equals(statusText, nameof(AgreementStatus.Active), StringComparison.OrdinalIgnoreCase))
            {
                return (S["The state {0} is neither Active nor Draft.", statusText], false);
            }
        }

        return (ReadEntitlement(row, agreement, seesMoney), draft);
    }

    // Reads the row's entitlement into the agreement, replacing one of the same name. Its overage rate stays as it is when
    // the file has no such column, or the person may not see it. Returns why the row can't be read, or null.
    private string ReadEntitlement(ContentTransferImportRow row, Agreement agreement, bool seesMoney)
    {
        var name = Value(row, EntitlementColumn);
        var kindText = Value(row, EntitlementKindColumn);

        if (name is null && kindText is null)
        {
            return Value(row, AmountColumn) is null ? null : S["An amount needs an entitlement: give its name and kind."];
        }

        if (kindText is null || !Enum.TryParse<EntitlementKind>(kindText, ignoreCase: true, out var kind) || !Enum.IsDefined(kind))
        {
            return S["The entitlement's kind {0} isn't one of Hours, Money, Incidents or Unlimited.", kindText ?? string.Empty];
        }

        decimal amount = 0;

        if (kind != EntitlementKind.Unlimited)
        {
            var amountText = Value(row, AmountColumn);

            if (amountText is null || !TryParseNumber(amountText, out amount) || amount < 0)
            {
                return S["The amount {0} isn't a number of zero or more.", amountText ?? string.Empty];
            }

            // Hours are kept in minutes.
            if (kind == EntitlementKind.Hours)
            {
                amount *= 60;
            }
        }

        var period = EntitlementPeriod.Month;

        if (Value(row, PeriodColumn) is { } periodText && (!Enum.TryParse(periodText, ignoreCase: true, out period) || !Enum.IsDefined(period)))
        {
            return S["The period {0} isn't one of Term, Month, Quarter or Year.", periodText];
        }

        var rollover = RolloverMode.None;

        if (Value(row, RolloverColumn) is { } rolloverText
            && !string.Equals(rolloverText, "Expire", StringComparison.OrdinalIgnoreCase)
            && (!Enum.TryParse(rolloverText, ignoreCase: true, out rollover) || rollover == RolloverMode.CarryCapped || !Enum.IsDefined(rollover)))
        {
            return S["The rollover {0} is neither None nor Carry.", rolloverText];
        }

        decimal? overageRate = null;

        if (seesMoney && Value(row, OverageRateColumn) is { } overageText)
        {
            if (!TryParseNumber(overageText, out var rate) || rate < 0)
            {
                return S["The overage rate {0} isn't a number of zero or more.", overageText];
            }

            overageRate = rate;
        }

        var entitlement = agreement.Entitlements.FirstOrDefault(candidate => name is not null && string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));

        if (entitlement is null)
        {
            entitlement = new AgreementEntitlement { Name = name };
            agreement.Entitlements.Add(entitlement);
        }

        entitlement.Kind = kind;
        entitlement.Amount = amount;
        entitlement.Period = period;
        entitlement.Rollover = new EntitlementRollover { Mode = rollover };

        if (seesMoney && row.Has(OverageRateColumn))
        {
            entitlement.OverageRate = overageRate;
        }

        return null;
    }

    private static string Value(ContentTransferImportRow row, string column)
        => row.Get(column) is { } value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    private static bool TryParseDate(string value, out DateOnly date)
        => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private static bool TryParseNumber(string value, out decimal number)
        => decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out number);

    private void Fail(IEnumerable<ContentTransferImportRow> rows, string error)
    {
        foreach (var row in rows)
        {
            row.Fail(error, S["Not imported"]);
        }
    }

    private sealed class KeyComparer : IEqualityComparer<(string Agreement, string Account)>
    {
        public bool Equals((string Agreement, string Account) x, (string Agreement, string Account) y)
            => string.Equals(x.Agreement, y.Agreement, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Account, y.Account, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Agreement, string Account) obj)
            => HashCode.Combine(obj.Agreement.ToUpperInvariant(), obj.Account.ToUpperInvariant());
    }
}
