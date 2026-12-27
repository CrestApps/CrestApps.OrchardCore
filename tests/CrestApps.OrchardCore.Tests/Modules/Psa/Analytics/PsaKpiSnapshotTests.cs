using System.Security.Claims;
using CrestApps.OrchardCore.Psa.Analytics;
using CrestApps.OrchardCore.Psa.Analytics.Kpis;
using CrestApps.OrchardCore.Psa.Analytics.Models;
using CrestApps.OrchardCore.Psa.Analytics.Reports;
using CrestApps.OrchardCore.Psa.Analytics.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Moq;
using OrchardCore.DataSources;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Modules.Psa.Analytics;

/// <summary>
/// The nightly KPI snapshots: what a snapshot keeps, that they are only read with View PSA trends for the whole site, and
/// money only with View PSA financial KPIs too.
/// </summary>
public sealed class PsaKpiSnapshotTests
{
    [Fact]
    public void SnapshotValues_OfTheGoldenDataSet_AreItsKpis()
    {
        // Arrange
        var fixture = PsaKpiGoldenTests.LoadFixture();
        var calculator = new PsaKpiCalculator(PsaKpiGoldenTests.ToData(fixture["dataSets"]["dec-2026"].AsObject()), TimeZoneInfo.FindSystemTimeZoneById("America/New_York"));
        var period = new KpiPeriod(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));

        // Act
        var values = PsaKpiSnapshotService.Values(calculator, period, period.End);

        // Assert
        Assert.Equal(PsaKpiNames.Operations.Concat(PsaKpiNames.Financial).Order(StringComparer.Ordinal), values.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(56.25m, values[PsaKpiNames.UtilizationPercent]);
        Assert.Equal(75.00m, values[PsaKpiNames.SlaAttainmentPercent]);
        Assert.Equal(66.67m, values[PsaKpiNames.FirstResponseMedianMinutes]);
        Assert.Equal(5m, values[PsaKpiNames.OpenTickets]);
        Assert.Equal(75.00m, values[PsaKpiNames.TimeApprovalCompliancePercent]);
        Assert.Equal(2300.00m, values[PsaKpiNames.Mrr]);
        Assert.Equal(28.13m, values[PsaKpiNames.Dso]);
    }

    [Fact]
    public void FinancialKpis_AreOnlyInTheFinancialDataSet()
    {
        // Arrange
        var operations = new PsaKpiSnapshotsDataSet(Mock.Of<ISession>(), Mock.Of<IAuthorizationService>(), RecipeRoundTrip.Localizer<PsaKpiSnapshotsDataSet>());
        var financial = new PsaFinancialKpiSnapshotsDataSet(Mock.Of<ISession>(), Mock.Of<IAuthorizationService>(), RecipeRoundTrip.Localizer<PsaFinancialKpiSnapshotsDataSet>());

        // Act
        var operationFields = operations.Fields.Select(field => field.Name).ToHashSet(StringComparer.Ordinal);
        var financialFields = financial.Fields.Select(field => field.Name).ToHashSet(StringComparer.Ordinal);

        // Assert
        Assert.All(PsaKpiNames.Financial, name => Assert.DoesNotContain(name, operationFields));
        Assert.All(PsaKpiNames.Financial, name => Assert.Contains(name, financialFields));
        Assert.All(PsaKpiNames.Operations, name => Assert.Contains(name, operationFields));
    }

    [Theory]
    [InlineData(null, false, false)]
    [InlineData("ViewPsaAnalytics", false, false)]
    [InlineData("ViewPsaFinancials", false, false)]
    [InlineData("ViewSiteWidePsaTrends", false, false)]
    [InlineData("ViewPsaAnalytics ViewSiteWidePsaTrends", true, false)]
    [InlineData("ViewPsaFinancials ViewSiteWidePsaTrends", true, true)]
    public async Task SnapshotDataSets_NeedTheirPermissionAndTheWholeSites(string permissions, bool readsOperations, bool readsFinancial)
    {
        // Arrange
        var authorization = new Mock<IAuthorizationService>();

        // The financial permission implies the other one, as Orchard Core's permission handler applies it.
        authorization.Setup(value => value.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal principal, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                requirements.OfType<PermissionRequirement>().All(requirement =>
                    principal.HasClaim(Permission.ClaimType, requirement.Permission.Name) ||
                    requirement.Permission.ImpliedBy?.Any(implied => principal.HasClaim(Permission.ClaimType, implied.Name)) == true)
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());

        var claims = (permissions?.Split(' ') ?? []).Select(permission => new Claim(Permission.ClaimType, permission));
        var context = new DataSourceContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")) };
        var operations = new PsaKpiSnapshotsDataSet(Mock.Of<ISession>(), authorization.Object, RecipeRoundTrip.Localizer<PsaKpiSnapshotsDataSet>());
        var financial = new PsaFinancialKpiSnapshotsDataSet(Mock.Of<ISession>(), authorization.Object, RecipeRoundTrip.Localizer<PsaFinancialKpiSnapshotsDataSet>());

        // Act
        var canReadOperations = await operations.CanReadAsync(context, TestContext.Current.CancellationToken);
        var canReadFinancial = await financial.CanReadAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((readsOperations, readsFinancial), (canReadOperations, canReadFinancial));
        Assert.Contains(PsaAnalyticsPermissions.ViewPsaFinancials, PsaAnalyticsPermissions.ViewPsaAnalytics.ImpliedBy);
    }
}
