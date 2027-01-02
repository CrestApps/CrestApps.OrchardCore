using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.OutboundRules.Reference;

namespace CrestApps.OrchardCore.ContactCenter.Simulation.Tests;

/// <summary>
/// A campaign that sells calls who agreed, while it may.
/// </summary>
public sealed class LawfulCallTests(SimulatedSiteFixture fixture) : IClassFixture<SimulatedSiteFixture>
{
    // The second of the made people is from Florida, where selling ends at eight in the evening.
    private const int _floridian = 2;

    [Theory]
    [InlineData(DialerMode.Progressive, AgreementStrength.Signed, 19, 1)]
    [InlineData(DialerMode.Progressive, AgreementStrength.Said, 19, 0)]
    [InlineData(DialerMode.Progressive, null, 19, 0)]
    [InlineData(DialerMode.Progressive, AgreementStrength.Signed, 20, 0)]
    [InlineData(DialerMode.Preview, null, 19, 1)]
    public async Task Selling_ToSomebodyInFlorida_IsCalledOnlyWhenLawful(DialerMode mode, AgreementStrength? agreed, int hour, int expected)
    {
        // Arrange
        var settings = new CallSettings
        {
            Mode = mode,
            Sells = true,
            Start = new DateTimeOffset(2027, 2, 2, hour, 0, 0, TimeSpan.FromHours(-5)),
        };

        var scenario = TestScenarios.Create(settings, agents: 1, [TestScenarios.Record(_floridian) with { Agreed = agreed }]);

        // Act
        var world = await CallWorld.RunAsync(fixture.Site, scenario, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        SimulationAssert.Holds(world);
        Assert.Equal(expected, world.Carrier.Legs.Count(leg => leg.Kind == LegKind.Customer));
    }
}
