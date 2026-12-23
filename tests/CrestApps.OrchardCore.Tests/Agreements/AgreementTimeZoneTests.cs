using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// The time zone an agreement's days are counted in: a new one takes the site's however it is made, and one that has
/// none, such as an imported one, keeps none, because its closed periods were counted that way.
/// </summary>
public sealed class AgreementTimeZoneTests
{
    private const string NewYork = "America/New_York";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ANewAgreement_TakesTheSitesTimeZone_AndStartsOnItsDay(bool fromType)
    {
        // Arrange: the evening of 30 November in New York, when it is December in UTC.
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        (kit.SiteZone, kit.Now) = (NewYork, new DateTime(2026, 12, 1, 2, 30, 0, DateTimeKind.Utc));

        // Act
        var agreement = await kit.Harness.RunAsync(async services =>
        {
            if (!fromType)
            {
                return await services.GetRequiredService<IAgreementManager>().NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            }

            var types = services.GetRequiredService<IAgreementTypeManager>();
            var type = await types.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            (type.Name, type.TermMonths) = ("Managed services", 12);
            await types.CreateAsync(type, TestContext.Current.CancellationToken);

            return await services.GetRequiredService<IAgreementTypeService>().NewFromTypeAsync(type.ItemId, TestContext.Current.CancellationToken);
        });

        // Assert
        Assert.Equal((NewYork, new DateOnly(2026, 11, 30)), (agreement.TimeZoneId, agreement.StartDate));
        Assert.Equal(fromType ? new DateOnly(2027, 11, 29) : null, agreement.EndDate);
    }

    [Theory]
    [InlineData("""{ "Name": "Support" }""", NewYork)]
    [InlineData("""{ "Name": "Support", "TimeZoneId": null }""", null)]
    [InlineData("""{ "Name": "Support", "TimeZoneId": "Europe/Paris" }""", "Europe/Paris")]
    public async Task AnImportedAgreement_KeepsWhatItsFileSays(string data, string expected)
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        kit.SiteZone = NewYork;

        // Act
        var agreement = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementManager>().NewAsync(JsonNode.Parse(data), TestContext.Current.CancellationToken).AsTask(), commit: false);

        // Assert
        Assert.Equal(expected, agreement.TimeZoneId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Europe/Paris")]
    public async Task ARenewal_AndAChange_KeepTheTimeZoneOfTheAgreement(string timeZoneId)
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        kit.SiteZone = NewYork;
        var agreement = await kit.CreateAsync(item =>
        {
            (item.Name, item.Status, item.TimeZoneId) = ("Support", AgreementStatus.Active, timeZoneId);
            (item.StartDate, item.EndDate) = (new DateOnly(2025, 12, 1), new DateOnly(2026, 11, 30));
        });

        // Act
        var renewed = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId, cancellationToken: TestContext.Current.CancellationToken));
        var stored = await AgreementPeriodsTests.FindAsync(kit, agreement.ItemId);

        // Assert
        Assert.True(renewed.Succeeded, string.Join(" ", renewed.Errors));
        Assert.Equal((timeZoneId, timeZoneId), (stored.TimeZoneId, renewed.Created.TimeZoneId));
    }
}
