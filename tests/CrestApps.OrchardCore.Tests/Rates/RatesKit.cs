using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Rates.Core.Indexes;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Tests.Calendars;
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

    public static async Task<RatesKit> CreateAsync(Action<IServiceCollection> configure = null)
    {
        var kit = new RatesKit();
        var clock = new Mock<IClock>();

        clock.SetupGet(value => value.UtcNow).Returns(Noon);

        kit.Harness = await CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddRatesCore();
                services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor());
                services.AddSingleton(clock.Object);
                configure?.Invoke(services);
            },
            RatesIndexSchema.CreateAsync,
            [new WorkRoleIndexProvider()],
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

    public ValueTask DisposeAsync()
        => Harness.DisposeAsync();
}
