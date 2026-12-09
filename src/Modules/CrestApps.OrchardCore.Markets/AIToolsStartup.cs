using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Markets.Models;
using CrestApps.OrchardCore.Markets.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Markets;

/// <summary>
/// Exposes the markets to the generic record tools (<c>listRecords</c>, <c>getRecord</c>, <c>saveRecord</c>,
/// <c>deleteRecord</c>) as the <c>market</c> kind when the Orchard Core AI Agent feature is on, under <c>ManageMarkets</c> as
/// Commerce › Markets. A save replays the market editor (<c>DisplayDriver&lt;Market&gt;</c>), which checks the market's
/// rules (<see cref="MarketRules"/>) as the page does; a delete removes the market as the page's Delete button does, after
/// which its shoppers see the store's own prices.
/// </summary>
[Feature(MarketsConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIRecordKind<Market>("market", kind => kind
            .WithTitle(S["Market"])
            .WithDescription(S["a market the store sells to: its two-letter countries (each in one market only), the currency and exchange rate its shoppers see and pay prices in, the price rounding, the language, whether prices include tax, and whether it is enabled. Deleting a market makes its shoppers see the store's own prices"])
            .WithPermission(MarketsPermissions.ManageMarkets)
            .FindUsing((services, id, cancellationToken) => services.GetRequiredService<IMarketStore>().FindByIdAsync(id, cancellationToken))
            .NewUsing((services, cancellationToken) => ValueTask.FromResult(new Market
            {
                ItemId = IdGenerator.GenerateId(),
                CreatedUtc = services.GetRequiredService<IClock>().UtcNow,
            }))
            .WithEditorPrefix("Market")
            // The display driver validates the submitted fields. This kind uses a store without a catalog manager.
            .ValidateUsing((_, _, _) => ValueTask.FromResult(new ValidationResultDetails()))
            .SaveUsing(SaveAsync)
            .DeleteUsing(DeleteAsync)
            .ListUsing(ListAsync)
            .WithProjection(market => new
            {
                id = market.ItemId,
                name = market.Name,
                countries = market.Countries,
                currency = market.Currency,
                exchangeRate = market.ExchangeRate,
                rounding = market.Rounding.ToString(),
                culture = market.Culture,
                pricesIncludeTax = market.PricesIncludeTax,
                isEnabled = market.IsEnabled,
            })
            .UseEditorReplay());
    }

    // As the page's Save: a new market is added, a changed one is stamped and updated.
    private static async ValueTask SaveAsync(IServiceProvider services, Market market, bool isNew, CancellationToken cancellationToken)
    {
        var markets = services.GetRequiredService<IMarketStore>();

        if (isNew)
        {
            await markets.CreateAsync(market, cancellationToken);

            return;
        }

        market.ModifiedUtc = services.GetRequiredService<IClock>().UtcNow;
        await markets.UpdateAsync(market, cancellationToken);
    }

    private static ValueTask<bool> DeleteAsync(IServiceProvider services, Market market, CancellationToken cancellationToken)
        => services.GetRequiredService<IMarketStore>().DeleteAsync(market, cancellationToken);

    // Markets are a short list: filtered by name and paged in memory, in name order.
    private static async ValueTask<PageResult<Market>> ListAsync(IServiceProvider services, AIRecordQuery query, CancellationToken cancellationToken)
    {
        var matches = (await services.GetRequiredService<IMarketStore>().GetAllAsync(cancellationToken))
            .Where(market => string.IsNullOrWhiteSpace(query.Text) || (market.Name?.Contains(query.Text.Trim(), StringComparison.OrdinalIgnoreCase) ?? false))
            .OrderBy(market => market.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new PageResult<Market>
        {
            Count = matches.Count,
            Entries = matches.Skip((Math.Max(1, query.Page) - 1) * query.PageSize).Take(query.PageSize).ToList(),
        };
    }
}
