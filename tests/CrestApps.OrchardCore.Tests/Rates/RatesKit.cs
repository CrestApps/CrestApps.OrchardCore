using CrestApps.Core.Services;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Rates.Core.Indexes;
using CrestApps.OrchardCore.Rates.Core.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Rates;

/// <summary>
/// Rates on a real SQLite store: its indexes, managers and handlers, with the clock at Monday 16 November 2026, noon in
/// New York.
/// </summary>
internal sealed class RatesKit : IAsyncDisposable
{
    // Monday 16 November 2026, noon in New York.
    public static readonly DateTime Noon = new(2026, 11, 16, 17, 0, 0, DateTimeKind.Utc);

    public CalendarTestHarness Harness { get; private set; }

    /// <summary>
    /// Gets the Time Tracker stages the kit's stage manager knows, by id.
    /// </summary>
    public Dictionary<string, TimeStage> Stages { get; } = new(StringComparer.Ordinal);

    public static async Task<RatesKit> CreateAsync(Action<IServiceCollection> configure = null)
    {
        var kit = new RatesKit();
        var clock = new Mock<IClock>();

        clock.SetupGet(value => value.UtcNow).Returns(Noon);

        var stages = new Mock<ITimeStageManager>();

        stages.Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(id is not null && kit.Stages.TryGetValue(id, out var stage) ? stage : null));
        stages.Setup(manager => manager.GetAllAsync(It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult<IEnumerable<TimeStage>>(kit.Stages.Values.ToList()));

        kit.Harness = await CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddRatesCore();
                services.AddScoped<ICatalogEntryHandler<WorkRole>, WorkRoleHandler>();
                services.AddScoped<ICatalogEntryHandler<RateCard>, RateCardHandler>();
                services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor());
                services.AddSingleton(clock.Object);
                services.AddSingleton(stages.Object);
                configure?.Invoke(services);
            },
            RatesIndexSchema.CreateAsync,
            [new WorkRoleIndexProvider(), new RateCardIndexProvider()],
            [RatesConstants.CollectionName]);

        return kit;
    }

    public Task<WorkRole> AddRoleAsync(string code, string name)
        => Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IWorkRoleManager>();
            var role = await manager.NewAsync();

            role.Code = code;
            role.Name = name;

            var validation = await manager.ValidateAsync(role);

            Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
            await manager.CreateAsync(role);

            return role;
        });

    /// <summary>
    /// Adds a Time Tracker stage the cards can price.
    /// </summary>
    public TimeStage AddStage(string id, string name)
    {
        var stage = new TimeStage { ItemId = id, Name = name, Code = name.ToUpperInvariant() };

        Stages[id] = stage;

        return stage;
    }

    /// <summary>
    /// Saves a card, checking it first; the card's errors fail the test.
    /// </summary>
    public Task<RateCard> AddCardAsync(Action<RateCard> configure)
        => Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IRateCardManager>();
            var card = await manager.NewAsync();

            card.Name = "Card";
            card.Currency = "USD";
            card.EffectiveFrom = new DateOnly(2026, 1, 1);
            configure(card);

            var validation = await manager.ValidateAsync(card);

            Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
            await manager.CreateAsync(card);

            return card;
        });

    public ValueTask DisposeAsync()
        => Harness.DisposeAsync();
}
