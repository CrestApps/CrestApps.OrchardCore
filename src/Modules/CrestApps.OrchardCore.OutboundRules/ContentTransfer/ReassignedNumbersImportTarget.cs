using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.OutboundRules.ContentTransfer;

/// <summary>
/// Imports the batch answers of the Reassigned Numbers Database, for a site that asks it by file.
/// </summary>
internal sealed class ReassignedNumbersImportTarget : IContentTransferRecordImporter
{
    public const string TargetName = "OutboundRules.ReassignedNumber";

    private const string NumberColumn = "Number";
    private const string DateColumn = "Date";
    private const string AnswerColumn = "Answer";
    private const string AskedColumn = "Asked";

    private static readonly string[] _numberNames = ["Phone", "PhoneNumber", "TelephoneNumber"];
    private static readonly string[] _dateNames = ["ConsentDate", "Since"];
    private static readonly string[] _answerNames = ["Response", "Result", "Disconnected"];

    private readonly IReassignedNumberStore _store;
    private readonly IPhoneNumberService _phoneNumbers;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public ReassignedNumbersImportTarget(
        IReassignedNumberStore store,
        IPhoneNumberService phoneNumbers,
        IClock clock,
        IStringLocalizer<ReassignedNumbersImportTarget> stringLocalizer)
    {
        _store = store;
        _phoneNumbers = phoneNumbers;
        _clock = clock;
        S = stringLocalizer;
    }

    public string Name => TargetName;

    public string DisplayName => S["Reassigned number answers"];

    public bool IsContentType => false;

    public Task<bool> AuthorizeAsync(ClaimsPrincipal user, IAuthorizationService authorizationService)
    {
        ArgumentNullException.ThrowIfNull(authorizationService);

        return authorizationService.AuthorizeAsync(user, OutboundRulesPermissions.ManageOutboundRules);
    }

    public Task<IReadOnlyCollection<ImportColumn>> GetColumnsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyCollection<ImportColumn>>(
        [
            new ImportColumn
            {
                Name = NumberColumn,
                IsRequired = true,
                AdditionalNames = _numberNames,
                Description = S["The phone number. Ten digits are read as a number of the United States."],
            },
            new ImportColumn
            {
                Name = DateColumn,
                IsRequired = true,
                AdditionalNames = _dateNames,
                Description = S["The day the question was about, such as 2026-03-31: the day the person agreed to be called."],
            },
            new ImportColumn
            {
                Name = AnswerColumn,
                IsRequired = true,
                AdditionalNames = _answerNames,
                Description = S["The database's answer: 'yes' when the number was given up after that day, 'no' or 'no data'."],
                ValidValues = ["yes", "no", "no data"],
            },
            new ImportColumn
            {
                Name = AskedColumn,
                Description = S["The day the database answered, such as 2026-12-31. Today when empty. An old answer isn't relied on."],
            },
        ]);

    public async Task ImportAsync(ContentTransferImportBatch batch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        foreach (var row in batch.Rows)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!_phoneNumbers.TryParse(row.Get(NumberColumn, _numberNames), "US", out var number) || !number.HasValue)
            {
                row.Fail(S["The phone number can't be read."], S["Did not pass validation"]);

                continue;
            }

            if (!DateOnly.TryParse(row.Get(DateColumn, _dateNames), CultureInfo.InvariantCulture, out var since))
            {
                row.Fail(S["The date can't be read. Write it as year, month and day, such as 2026-03-31."], S["Did not pass validation"]);

                continue;
            }

            if (ReadAnswer(row.Get(AnswerColumn, _answerNames)) is not { } answer)
            {
                row.Fail(S["The answer is 'yes', 'no' or 'no data'."], S["Did not pass validation"]);

                continue;
            }

            var askedUtc = _clock.UtcNow;

            if (row.Get(AskedColumn) is { } asked)
            {
                if (!DateOnly.TryParse(asked, CultureInfo.InvariantCulture, out var askedDay) || askedDay > DateOnly.FromDateTime(askedUtc).AddDays(1))
                {
                    row.Fail(S["The day the database answered can't be read, or is still to come."], S["Did not pass validation"]);

                    continue;
                }

                var midnight = askedDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
                askedUtc = midnight < askedUtc ? midnight : askedUtc;
            }

            await _store.SaveAsync(new ReassignedNumberRecord
            {
                Number = number.Value,
                Since = since,
                Answer = answer,
                AskedUtc = askedUtc,
            }, cancellationToken);
        }
    }

    private static ReassignedNumberAnswer? ReadAnswer(string text)
        => text?.Trim().ToUpperInvariant() switch
        {
            "YES" or "Y" => ReassignedNumberAnswer.Yes,
            "NO" or "N" => ReassignedNumberAnswer.No,
            "NO DATA" or "NO_DATA" or "NODATA" => ReassignedNumberAnswer.NoData,
            _ => null,
        };
}
