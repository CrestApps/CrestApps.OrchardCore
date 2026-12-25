using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Rates.Core.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Rates.ContentTransfer;

/// <summary>
/// Imports rate cards from a file, one row per rate: the card's name, currency, account, dates and default rate, and a
/// work role, a stage, a kind and a rate. Rows of one card add to it; a card already there is changed only while it is
/// a draft. A row that can't be read, and every row of a card that isn't valid, fails with its reason.
/// </summary>
internal sealed class RateCardsImportTarget : IContentTransferRecordImporter
{
    public const string TargetName = "Rates.RateCard";

    private const string CardColumn = "Card";
    private const string CurrencyColumn = "Currency";
    private const string AccountColumn = "Account";
    private const string FromColumn = "EffectiveFrom";
    private const string ToColumn = "EffectiveTo";
    private const string DefaultRateColumn = "DefaultRate";
    private const string RoleColumn = "WorkRole";
    private const string StageColumn = "Stage";
    private const string KindColumn = "Kind";
    private const string RateColumn = "Rate";

    private readonly IRateCardManager _cards;
    private readonly WorkRoleStore _workRoles;
    private readonly ITimeStageManager _stages;
    private readonly IEnumerable<IRateScopeProvider> _scopeProviders;

    internal readonly IStringLocalizer S;

    public RateCardsImportTarget(
        IRateCardManager cards,
        WorkRoleStore workRoles,
        ITimeStageManager stages,
        IEnumerable<IRateScopeProvider> scopeProviders,
        IStringLocalizer<RateCardsImportTarget> stringLocalizer)
    {
        _cards = cards;
        _workRoles = workRoles;
        _stages = stages;
        _scopeProviders = scopeProviders;
        S = stringLocalizer;
    }

    public string Name => TargetName;

    public string DisplayName => S["Rate cards"];

    public bool IsContentType => false;

    public Task<bool> AuthorizeAsync(ClaimsPrincipal user, IAuthorizationService authorizationService)
    {
        ArgumentNullException.ThrowIfNull(authorizationService);

        return authorizationService.AuthorizeAsync(user, RatesPermissions.ManageRates);
    }

    public Task<IReadOnlyCollection<ImportColumn>> GetColumnsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyCollection<ImportColumn>>(
        [
            new ImportColumn
            {
                Name = CardColumn,
                IsRequired = true,
                Description = S["The card's name. Rows with the same name make one card; a draft card with this name is changed, and a new name adds a draft card."],
            },
            new ImportColumn
            {
                Name = CurrencyColumn,
                Description = S["The three-letter code of the card's currency, such as USD. Needed for a new card."],
            },
            new ImportColumn
            {
                Name = AccountColumn,
                Description = S["The account the card is for, by name or id. Empty makes a card for everyone."],
            },
            new ImportColumn
            {
                Name = FromColumn,
                Description = S["The first day of the card, as yyyy-MM-dd. Empty starts a new card today."],
            },
            new ImportColumn
            {
                Name = ToColumn,
                Description = S["The last day of the card, as yyyy-MM-dd. Empty keeps it open."],
            },
            new ImportColumn
            {
                Name = DefaultRateColumn,
                Description = S["The hourly rate of work no line prices."],
            },
            new ImportColumn
            {
                Name = RoleColumn,
                Description = S["The work role of the rate, by code or name. Empty for any role."],
            },
            new ImportColumn
            {
                Name = StageColumn,
                Description = S["The time tracker stage of the rate, by code or name. Empty for any stage."],
            },
            new ImportColumn
            {
                Name = KindColumn,
                Description = S["Rate for an hourly rate, or Multiplier to multiply the role's rate for the stage. Empty is a rate."],
                ValidValues = ["Rate", "Multiplier"],
            },
            new ImportColumn
            {
                Name = RateColumn,
                Description = S["The hourly rate, or the multiplier. Needed when the row has a work role or a stage."],
            },
        ]);

    public async Task ImportAsync(ContentTransferImportBatch batch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        var roles = await _workRoles.ListAsync(activeOnly: false, cancellationToken);
        var stages = (await _stages.GetAllAsync(cancellationToken)).ToList();
        var existing = (await _cards.GetAllAsync(cancellationToken)).ToList();
        var parties = _scopeProviders.FirstOrDefault(provider => string.Equals(provider.ScopeKind, RatesConstants.ScopeKinds.Party, StringComparison.OrdinalIgnoreCase));

        foreach (var group in batch.Rows.Where(row => !row.Failed).GroupBy(row => row.Get(CardColumn)?.Trim() ?? string.Empty, StringComparer.OrdinalIgnoreCase))
        {
            var rows = group.ToList();

            if (group.Key.Length == 0)
            {
                Fail(rows, S["Give the card's name."]);

                continue;
            }

            var card = existing.FirstOrDefault(entry => string.Equals(entry.Name, group.Key, StringComparison.OrdinalIgnoreCase));
            var isNew = card is null;

            if (card is { Status: not RateCardStatus.Draft })
            {
                Fail(rows, S["The card {0} is in use, so an import doesn't change it. Copy it as a draft and import into the copy.", card.Name]);

                continue;
            }

            if (isNew)
            {
                card = await _cards.NewAsync(cancellationToken: cancellationToken);
                card.Name = group.Key;
            }

            var lines = card.Lines.Select(line => new RateLine { WorkRoleId = line.WorkRoleId, TimeStageId = line.TimeStageId, Kind = line.Kind, Value = line.Value }).ToList();
            var applied = new List<ContentTransferImportRow>();

            foreach (var row in rows)
            {
                if (await ReadAsync(row, card, lines, roles, stages, parties, cancellationToken) is { } error)
                {
                    row.Fail(error, S["Could not be read"]);
                }
                else
                {
                    applied.Add(row);
                }
            }

            if (applied.Count == 0)
            {
                continue;
            }

            card.Lines = lines;

            var validation = await _cards.ValidateAsync(card, cancellationToken);

            if (!validation.Succeeded)
            {
                Fail(applied, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));

                // A card already there is read again on the next batch, so what this batch changed is dropped.
                if (!isNew)
                {
                    existing.Remove(card);
                }

                continue;
            }

            if (isNew)
            {
                await _cards.CreateAsync(card, cancellationToken);
                existing.Add(card);
            }
            else
            {
                await _cards.UpdateAsync(card, cancellationToken: cancellationToken);
            }
        }
    }

    // Reads one row into the card: its card-level values and its line. Returns why the row can't be read, or null.
    private async Task<string> ReadAsync(
        ContentTransferImportRow row,
        RateCard card,
        List<RateLine> lines,
        IReadOnlyList<WorkRole> roles,
        List<TimeStage> stages,
        IRateScopeProvider parties,
        CancellationToken cancellationToken)
    {
        if (Value(row, CurrencyColumn) is { } currency)
        {
            card.Currency = currency.ToUpperInvariant();
        }

        if (Value(row, AccountColumn) is { } account)
        {
            if (parties is null)
            {
                return S["Accounts aren't available, so a card can't be for an account."];
            }

            var matches = (await parties.SearchAsync(account, 10, cancellationToken))
                .Where(choice => string.Equals(choice.Scope.Id, account, StringComparison.Ordinal)
                    || string.Equals(choice.DisplayText, account, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (matches.Count != 1)
            {
                return matches.Count == 0
                    ? S["No account is named {0}.", account]
                    : S["More than one account is named {0}: give its id.", account];
            }

            card.ScopeKind = RatesConstants.ScopeKinds.Party;
            card.Scope = matches[0].Scope;
        }

        if (Value(row, FromColumn) is { } from)
        {
            if (!TryParseDate(from, out var date))
            {
                return S["The first day {0} isn't a date: write it as yyyy-MM-dd.", from];
            }

            card.EffectiveFrom = date;
        }

        if (Value(row, ToColumn) is { } to)
        {
            if (!TryParseDate(to, out var date))
            {
                return S["The last day {0} isn't a date: write it as yyyy-MM-dd.", to];
            }

            card.EffectiveTo = date;
        }

        if (Value(row, DefaultRateColumn) is { } defaultRate)
        {
            if (!TryParseNumber(defaultRate, out var amount))
            {
                return S["The default rate {0} isn't a number.", defaultRate];
            }

            card.DefaultRate = amount;
        }

        var roleText = Value(row, RoleColumn);
        var stageText = Value(row, StageColumn);
        var rateText = Value(row, RateColumn);

        if (roleText is null && stageText is null)
        {
            return rateText is null ? null : S["A rate needs a work role, a stage or both. Put the card's own rate in DefaultRate."];
        }

        string roleId = null;
        string stageId = null;

        if (roleText is not null)
        {
            var role = roles.FirstOrDefault(role => string.Equals(role.Code, roleText, StringComparison.OrdinalIgnoreCase))
                ?? roles.FirstOrDefault(role => string.Equals(role.Name, roleText, StringComparison.OrdinalIgnoreCase));

            if (role is null)
            {
                return S["No work role has the code or name {0}.", roleText];
            }

            roleId = role.ItemId;
        }

        if (stageText is not null)
        {
            var stage = stages.FirstOrDefault(stage => string.Equals(stage.Code, stageText, StringComparison.OrdinalIgnoreCase))
                ?? stages.FirstOrDefault(stage => string.Equals(stage.Name, stageText, StringComparison.OrdinalIgnoreCase));

            if (stage is null)
            {
                return S["No time tracker stage has the code or name {0}.", stageText];
            }

            stageId = stage.ItemId;
        }

        if (rateText is null || !TryParseNumber(rateText, out var value))
        {
            return S["The rate {0} isn't a number.", rateText ?? string.Empty];
        }

        var kindText = Value(row, KindColumn);
        RateLineKind kind;

        if (kindText is null || string.Equals(kindText, "Rate", StringComparison.OrdinalIgnoreCase) || string.Equals(kindText, nameof(RateLineKind.Fixed), StringComparison.OrdinalIgnoreCase))
        {
            kind = RateLineKind.Fixed;
        }
        else if (string.Equals(kindText, nameof(RateLineKind.Multiplier), StringComparison.OrdinalIgnoreCase))
        {
            kind = RateLineKind.Multiplier;
        }
        else
        {
            return S["The kind {0} is neither Rate nor Multiplier.", kindText];
        }

        // The row replaces the card's line for the same role and stage.
        lines.RemoveAll(line => line.WorkRoleId == roleId && line.TimeStageId == stageId);
        lines.Add(new RateLine { WorkRoleId = roleId, TimeStageId = stageId, Kind = kind, Value = value });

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
}
