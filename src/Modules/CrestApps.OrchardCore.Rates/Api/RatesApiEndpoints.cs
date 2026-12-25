using System.Globalization;
using CrestApps.OrchardCore.Api;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace CrestApps.OrchardCore.Rates.Api;

/// <summary>
/// The rates JSON API, <c>api/rates/v1</c>: the rate of a piece of work. The cost of the person's hour is in the answer
/// only for callers with <see cref="RatesPermissions.ViewCostRates"/>.
/// </summary>
internal static class RatesApiEndpoints
{
    public const string Prefix = "api/rates/v1";

    public const string Tag = "Rates";

    public static IEndpointRouteBuilder MapRatesApi(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapModuleApi(Prefix, Tag);

        group.MapGet("resolve", ResolveAsync)
            .WithName("ResolveRate")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesValidationProblem()
            .WithSummary("Finds the bill rate of an hour of work on its date, for a work role, stage, account, agreement and project, in a currency; with the cost of the person's hour for callers who may see costs.");

        return routes;
    }

    internal static async Task<IResult> ResolveAsync(
        [AsParameters] RateResolveQuery query,
        HttpContext httpContext,
        IAuthorizationService authorizationService,
        IRateResolver resolver)
    {
        var user = httpContext.User;

        if (!await authorizationService.AuthorizeAsync(user, RatesPermissions.ViewBillRates))
        {
            return ApiProblems.Forbidden();
        }

        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var request = new RateRequest
        {
            WorkRoleId = Empty(query.WorkRole),
            TimeStageId = Empty(query.Stage),
            TimeZoneId = Empty(query.TimeZone),
            Currency = Empty(query.Currency)?.ToUpperInvariant(),
            StaffMemberId = Empty(query.StaffMember),
            Party = Empty(query.Account) is { } account ? new RecordRef(PartyKinds.Account, account) : default,
            Agreement = Empty(query.Agreement) is { } agreement ? new RecordRef(RatesConstants.ScopeKinds.Agreement, agreement) : default,
            Project = Empty(query.Project) is { } project ? new RecordRef(RatesConstants.ScopeKinds.Project, project) : default,
        };

        if (Empty(query.Date) is { } date)
        {
            if (DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                request.Date = parsed;
            }
            else
            {
                errors["date"] = ["Give the work's date as yyyy-MM-dd."];
            }
        }

        if (Empty(query.WorkStart) is { } start)
        {
            if (DateTimeOffset.TryParse(start, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
            {
                request.WorkStartUtc = parsed.UtcDateTime;
            }
            else
            {
                errors["workStart"] = ["Give when the work started as an ISO 8601 time."];
            }
        }

        if (request.Currency is { } currency && (currency.Length != 3 || !currency.All(char.IsAsciiLetterUpper)))
        {
            errors["currency"] = ["Give the three-letter code of a currency, such as USD."];
        }

        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        var result = await resolver.ResolveAsync(request, httpContext.RequestAborted);

        // The cost of a person's hour is private: callers who may not see costs get the answer without it.
        if (!await authorizationService.AuthorizeAsync(user, RatesPermissions.ViewCostRates))
        {
            result = result.WithoutCost();
        }

        return TypedResults.Ok(ToJson(result));
    }

    internal static Dictionary<string, object> ToJson(RateResolution result)
    {
        var json = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["workDate"] = result.WorkDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["billable"] = result.Billable,
        };

        if (result.Error is not null)
        {
            json["error"] = result.Error;

            return json;
        }

        json["billRate"] = Money(result.BillRate);
        json["source"] = result.SourceKind;
        json["sourceCardId"] = result.SourceCardId;

        if (result.BaseCardId is not null)
        {
            json["baseCardId"] = result.BaseCardId;
            json["multiplier"] = result.Multiplier;
        }

        if (result.ExchangeRate is not null)
        {
            json["unconverted"] = Money(result.Unconverted);
            json["exchangeRate"] = result.ExchangeRate;
        }

        if (result.CostRate is not null)
        {
            json["costRate"] = Money(result.CostRate);
        }

        return json;
    }

    private static Dictionary<string, object> Money(RateAmount amount)
        => amount is null
            ? null
            : new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["amount"] = amount.Amount,
                ["currency"] = amount.Currency,
            };

    private static string Empty(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// The query of <c>GET api/rates/v1/resolve</c>.
/// </summary>
internal sealed class RateResolveQuery
{
    [FromQuery(Name = "date")]
    public string Date { get; set; }

    [FromQuery(Name = "workStart")]
    public string WorkStart { get; set; }

    [FromQuery(Name = "timeZone")]
    public string TimeZone { get; set; }

    [FromQuery(Name = "workRole")]
    public string WorkRole { get; set; }

    [FromQuery(Name = "stage")]
    public string Stage { get; set; }

    [FromQuery(Name = "account")]
    public string Account { get; set; }

    [FromQuery(Name = "agreement")]
    public string Agreement { get; set; }

    [FromQuery(Name = "project")]
    public string Project { get; set; }

    [FromQuery(Name = "currency")]
    public string Currency { get; set; }

    [FromQuery(Name = "staffMember")]
    public string StaffMember { get; set; }
}
