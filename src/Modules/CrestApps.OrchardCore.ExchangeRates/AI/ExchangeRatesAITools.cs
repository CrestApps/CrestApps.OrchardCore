using System.Globalization;
using System.Text.Json;
using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.ExchangeRates.Core;
using CrestApps.OrchardCore.ExchangeRates.Core.Services;
using CrestApps.OrchardCore.ExchangeRates.Models;
using CrestApps.OrchardCore.ExchangeRates.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ExchangeRates.AI;

/// <summary>
/// Gives the rate of a currency to the reporting currency on a day, as invoices and the ledger take it
/// (<see cref="IExchangeRateService.GetRateAsync"/>: the latest rate on or before the day, or the inverse of the reverse
/// rate when that is newer), with <c>ManageExchangeRates</c>, the permission of the Exchange Rates page. It only reads.
/// </summary>
internal sealed class GetExchangeRateTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getExchangeRate";

    /// <summary>
    /// The answer to a caller who is not signed in or lacks the permission.
    /// </summary>
    public const string NotAllowedMessage = "You are not allowed to use this function.";

    private static readonly string[] _arguments = ["currency", "baseCurrency", "date"];

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "currency": { "type": "string", "description": "The currency's three-letter code, such as EUR." },
        "baseCurrency": { "type": "string", "description": "The currency to convert to. Left out, the currency the store reports in." },
        "date": { "type": "string", "description": "The day, as yyyy-MM-dd. Left out, today." }
      },
      "required": ["currency"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Gives the exchange rate of a currency to the store's reporting currency (or another) on a day, as invoices use it: the latest rate on or before that day, with the day it is from and where it came from.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var services = arguments.Services;

        if (services is null || AIModuleTools.GetCaller(services) is not { } caller ||
            services.GetService<IAuthorizationService>() is not { } authorization ||
            !await authorization.AuthorizeAsync(caller, ExchangeRatesPermissions.ManageExchangeRates))
        {
            return NotAllowedMessage;
        }

        if (arguments.Keys.FirstOrDefault(name => !_arguments.Contains(name, StringComparer.Ordinal)) is { } unknown)
        {
            return $"Nothing was read: '{unknown}' is not an argument of {Name}. Use only the arguments the tool declares.";
        }

        var rates = services.GetRequiredService<IExchangeRateService>();
        var currency = ExchangeRateCodes.Normalize(AIModuleTools.ReadString(arguments, "currency"));
        var baseCurrency = ExchangeRateCodes.Normalize(AIModuleTools.ReadString(arguments, "baseCurrency")) ?? await rates.GetBaseCurrencyAsync(cancellationToken);

        if (!ExchangeRateCodes.IsValid(currency) || !ExchangeRateCodes.IsValid(baseCurrency))
        {
            return baseCurrency is null
                ? "Nothing was read: the store has no reporting currency. Set it in the exchange rate settings, or give baseCurrency."
                : "Nothing was read: give the currencies as three-letter codes, such as EUR.";
        }

        DateOnly day;

        if (AIModuleTools.ReadString(arguments, "date") is { Length: > 0 } text)
        {
            if (!DateOnly.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
            {
                return "Nothing was read: give the date as yyyy-MM-dd.";
            }
        }
        else
        {
            day = DateOnly.FromDateTime((await services.GetRequiredService<ILocalClock>().GetLocalNowAsync()).DateTime);
        }

        var quote = await rates.GetRateAsync(currency, baseCurrency, day, cancellationToken);

        return AIModuleTools.Json(quote is null
            ? new
            {
                found = false,
                currency,
                baseCurrency,
                date = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                message = $"No rate of {currency} to {baseCurrency} is kept on or before that day. Add one with saveRecord and the kind exchangeRate, or let the rate provider fetch it.",
            }
            : new
            {
                found = true,
                currency,
                baseCurrency,
                date = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                rate = quote.Rate,
                rateDate = quote.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                source = quote.Source,
                message = $"1 {currency} = {quote.Rate.ToString(CultureInfo.InvariantCulture)} {baseCurrency}, the rate of {quote.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.",
            });
    }
}

/// <summary>
/// Registers the exchange rate tool and the writable <c>exchangeRate</c> record kind when Exchange Rates and the Orchard
/// Core AI Agent feature are on. Rates entered through the record tools replay the Exchange Rates page's editor, which
/// marks them entered by hand, with <c>ManageExchangeRates</c>. Documents issued already keep the rate they were issued
/// with, so neither asks for approval beyond <c>deleteRecord</c>'s own.
/// </summary>
[Feature(ExchangeRatesConstants.Features.Area)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class ExchangeRatesAIToolsStartup : StartupBase
{
    /// <summary>
    /// The name of the record kind.
    /// </summary>
    public const string KindName = "exchangeRate";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExchangeRatesAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ExchangeRatesAIToolsStartup(IStringLocalizer<ExchangeRatesAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetExchangeRateTool>(GetExchangeRateTool.TheName)
            .WithTitle(S["Get Exchange Rate"])
            .WithDescription(S["Gives the rate of a currency to the reporting currency on a day, as invoices use it."])
            .WithCategory(S["Exchange Rates"])
            .Selectable();

        services.AddAIRecordKind<ExchangeRate>(KindName, kind => kind
            .WithTitle(S["Exchange rate"])
            .WithDescription(S["a dated exchange rate: one unit of a currency (Currency) in the base currency the store reports in (BaseCurrency), from a day (Date) until a newer rate; rates entered here are marked as entered by hand, and the provider fetches the others each day. Documents issued already keep the rate they were issued with. The text filter matches the currency"])
            .WithPermission(ExchangeRatesPermissions.ManageExchangeRates)
            .UseCatalogManager<IExchangeRateManager>()
            .WithProjection(rate => new
            {
                id = rate.ItemId,
                currency = rate.Currency,
                baseCurrency = rate.BaseCurrency,
                rate = rate.Rate,

                // A rate's day is a pure date.
                date = rate.Date == default ? null : rate.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                source = rate.Source,
            })
            .UseEditorReplay());
    }
}
