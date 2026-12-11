using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements.AI;

/// <summary>
/// Creates an agreement with an account or changes one, as the Agreements editor's General and Hours cards do: the
/// agreement fills the fields, the given fields replace theirs, <see cref="AgreementEditorRules"/> applies them and the
/// manager validates the agreement (its own rules and every feature's terms) before it is saved. A new agreement gets
/// its number from the agreements' number sequence when it is saved. The terms other features keep on an agreement,
/// such as Work Orders' visits and pricing, are left as they are; <c>saveServiceAgreement</c> changes those.
/// </summary>
internal sealed class SaveAgreementTool : AgreementsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveAgreement";

    private static readonly string[] _fields =
    [
        "name", "status", "accountId", "startDate", "endDate", "timeZoneId", "hoursKind", "hours", "roundingMinutes", "expiringNoticeDays", "notes",
    ];

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "agreement": {
          "type": "string",
          "description": "The number (such as SA-00042) or id of the agreement to change, from listRecords with the kind agreement. Leave it out to create one."
        },
        "name": {
          "type": "string",
          "description": "The agreement's name, such as Gold support. Needed for a new agreement."
        },
        "status": {
          "type": "string",
          "enum": ["Draft", "Active", "Paused", "Expired", "Canceled"],
          "description": "Draft while being written; Active in force; Paused in force but not used for now; Expired past its end; Canceled ended early. A new agreement starts as Draft."
        },
        "accountId": {
          "type": "string",
          "description": "The id of the account the agreement is with, from listAccounts. An empty text clears it."
        },
        "startDate": {
          "type": "string",
          "description": "Its first day, written yyyy-MM-dd. A new agreement starts today when it is left out."
        },
        "endDate": {
          "type": "string",
          "description": "Its last day, written yyyy-MM-dd. An empty text means it runs until it is canceled."
        },
        "timeZoneId": {
          "type": "string",
          "description": "The time zone its days and months are counted in, as an IANA name such as America/New_York. A new agreement takes the user's."
        },
        "hoursKind": {
          "type": "string",
          "enum": ["None", "Block", "MonthlyAllowance"],
          "description": "How it covers hours of work: None, a Block of hours used over its whole period, or a MonthlyAllowance each calendar month that does not roll over."
        },
        "hours": {
          "type": "number",
          "description": "The hours of the block or of each month's allowance, more than 0 and at most 100000. Needed unless hoursKind is None."
        },
        "roundingMinutes": {
          "type": "integer",
          "enum": [0, 6, 15, 30],
          "description": "What each entry of time is rounded up to, in minutes; 0 counts it as it is."
        },
        "expiringNoticeDays": {
          "type": "integer",
          "description": "How many days before its end people are told it is about to end, 0 to 365."
        },
        "notes": {
          "type": "string",
          "description": "Notes for the people who work under it. An empty text clears them."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates an agreement with an account or changes one: name, status, account, period, time zone, the hours it covers and their rounding, the notice days before its end, and notes. Only the fields given change; a new agreement gets its number when saved. Field-service terms (visits, schedules, pricing) are changed with saveServiceAgreement.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var manager = services.GetRequiredService<IAgreementManager>();
        var isNew = !Has(arguments, "agreement");
        Agreement agreement;

        if (isNew)
        {
            if (ReadString(arguments, "name") is null)
            {
                return "Nothing was saved: a new agreement needs a name.";
            }

            agreement = await manager.NewAsync(cancellationToken: cancellationToken);

            // As the Agreements page starts one: in the time zone the user sees times in (theirs, else the site's).
            if (services.GetService<ILocalClock>() is { } localClock)
            {
                agreement.TimeZoneId ??= (await localClock.GetLocalTimeZoneAsync())?.TimeZoneId;
            }
        }
        else
        {
            agreement = await FindAgreementAsync(services, ReadString(arguments, "agreement"), cancellationToken);

            if (agreement is null)
            {
                return NotFoundMessage;
            }

            if (!_fields.Any(field => Has(arguments, field)))
            {
                return "Nothing was saved: give at least one field to change.";
            }
        }

        // Every given value is checked before the agreement is touched.
        var general = AgreementGeneralFields.From(agreement);
        var hours = agreement.Hours ?? new AgreementHours();
        var hoursKind = hours.Kind;
        var hoursValue = hours.Hours;
        var rounding = hours.RoundingMinutes;

        if (Has(arguments, "name"))
        {
            general.Name = ReadString(arguments, "name");
        }

        if (Has(arguments, "status"))
        {
            if (!TryReadEnum(arguments, "status", out AgreementStatus status))
            {
                return $"Nothing was saved: status must be one of {string.Join(", ", Enum.GetNames<AgreementStatus>())}.";
            }

            general.Status = status;
        }

        if (Has(arguments, "accountId"))
        {
            var accountId = ReadString(arguments, "accountId");

            if (accountId is not null && await FindAccountAsync(services, caller, accountId) is null)
            {
                return $"Nothing was saved: no account you may see has the id '{accountId}'. Use listAccounts to find it.";
            }

            general.AccountId = accountId;
        }

        if (Has(arguments, "startDate"))
        {
            if (!TryParseDay(ReadString(arguments, "startDate"), out var start))
            {
                return "Nothing was saved: startDate must be a day written yyyy-MM-dd.";
            }

            general.StartDate = start;
        }

        if (Has(arguments, "endDate"))
        {
            var text = ReadString(arguments, "endDate");

            if (text is null)
            {
                general.EndDate = null;
            }
            else if (TryParseDay(text, out var end))
            {
                general.EndDate = end;
            }
            else
            {
                return "Nothing was saved: endDate must be a day written yyyy-MM-dd, or an empty text for no end.";
            }
        }

        if (Has(arguments, "timeZoneId"))
        {
            var zone = ReadString(arguments, "timeZoneId");

            if (!AgreementEditorRules.IsKnownTimeZone(zone))
            {
                return $"Nothing was saved: '{zone}' is not a known time zone. Use an IANA name such as America/New_York.";
            }

            general.TimeZoneId = zone;
        }

        if (Has(arguments, "expiringNoticeDays"))
        {
            if (ReadInt(arguments, "expiringNoticeDays") is not { } days)
            {
                return "Nothing was saved: expiringNoticeDays must be a whole number of days.";
            }

            general.ExpiringNoticeDays = days;
        }

        if (Has(arguments, "notes"))
        {
            general.Notes = ReadString(arguments, "notes");
        }

        if (Has(arguments, "hoursKind"))
        {
            if (!TryReadEnum(arguments, "hoursKind", out hoursKind))
            {
                return $"Nothing was saved: hoursKind must be one of {string.Join(", ", Enum.GetNames<AgreementHoursKind>())}.";
            }
        }

        if (Has(arguments, "hours"))
        {
            if (ReadDecimal(arguments, "hours") is not { } value)
            {
                return "Nothing was saved: hours must be a number.";
            }

            hoursValue = value;
        }

        if (Has(arguments, "roundingMinutes"))
        {
            if (ReadInt(arguments, "roundingMinutes") is not { } minutes)
            {
                return "Nothing was saved: roundingMinutes must be 0, 6, 15 or 30.";
            }

            rounding = minutes;
        }

        AgreementEditorRules.ApplyGeneralFields(agreement, general);
        AgreementEditorRules.ApplyHours(agreement, hoursKind, hoursValue, rounding);

        var validation = await manager.ValidateAsync(agreement, cancellationToken);

        if (!validation.Succeeded)
        {
            if (!isNew)
            {
                Forget(services, agreement);
            }

            var reasons = string.Join(" ", validation.Errors.Select(error => error.ErrorMessage).Distinct(StringComparer.Ordinal));

            return agreement.Properties?.Count > 0
                ? $"Nothing was saved: {reasons} The agreement's other terms ({string.Join(", ", agreement.Properties.Keys.Order(StringComparer.Ordinal))}) are changed with their own tools, such as saveServiceAgreement for field-service visits."
                : $"Nothing was saved: {reasons}";
        }

        if (isNew)
        {
            await manager.CreateAsync(agreement, cancellationToken);
        }
        else
        {
            await manager.UpdateAsync(agreement, null, cancellationToken);
        }

        if (await CommitAsync(services, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        return Json(new
        {
            saved = true,
            created = isNew,
            agreement = Describe(agreement),
            message = isNew
                ? $"Agreement {agreement.Number} {agreement.Name} was created as {agreement.Status}."
                : $"Agreement {agreement.Number} {agreement.Name} was saved.",
        });
    }

    // The account the agreement is with, which the editor's account picker offers only when the user may see it.
    private static async Task<ContentItem> FindAccountAsync(IServiceProvider services, ClaimsPrincipal caller, string accountId)
    {
        var account = await services.GetRequiredService<IContentManager>().GetAsync(accountId, VersionOptions.Latest);

        if (account is null ||
            services.GetService<IAccountContentTypeProvider>() is not { } accountTypes ||
            !await accountTypes.IsAccountTypeAsync(account.ContentType) ||
            !await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(caller, CommonPermissions.ViewContent, account))
        {
            return null;
        }

        return account;
    }

    private static bool TryReadEnum<TEnum>(AIFunctionArguments arguments, string name, out TEnum value)
        where TEnum : struct, Enum
        => Enum.TryParse(ReadString(arguments, name), ignoreCase: true, out value) && Enum.IsDefined(value) && !char.IsAsciiDigit(ReadString(arguments, name)[0]);
}
