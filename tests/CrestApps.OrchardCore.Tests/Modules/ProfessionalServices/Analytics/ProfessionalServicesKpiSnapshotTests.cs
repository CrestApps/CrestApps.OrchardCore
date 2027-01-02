using System.Security.Claims;
using CrestApps.OrchardCore.ProfessionalServices.Analytics;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Models;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Reports;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Moq;
using OrchardCore.DataSources;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Modules.ProfessionalServices.Analytics;

/// <summary>
/// The nightly KPI snapshots: what a snapshot keeps, that they are only read with View professional services trends for the whole site, and
/// money only with View professional services financial KPIs too.
/// </summary>
public sealed class ProfessionalServicesKpiSnapshotTests
{
    [Fact]
    public void SnapshotValues_OfTheGoldenDataSet_AreItsKpis()
    {
        // Arrange
        var fixture = ProfessionalServicesKpiGoldenTests.LoadFixture();
        var calculator = new ProfessionalServicesKpiCalculator(ProfessionalServicesKpiGoldenTests.ToData(fixture["dataSets"]["dec-2026"].AsObject()), TimeZoneInfo.FindSystemTimeZoneById("America/New_York"));
        var period = new KpiPeriod(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));

        // Act
        var values = ProfessionalServicesKpiSnapshotService.Values(calculator, period, period.End);

        // Assert
        Assert.Equal(ProfessionalServicesKpiNames.Operations.Concat(ProfessionalServicesKpiNames.Financial).Order(StringComparer.Ordinal), values.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(56.25m, values[ProfessionalServicesKpiNames.UtilizationPercent]);
        Assert.Equal(75.00m, values[ProfessionalServicesKpiNames.SlaAttainmentPercent]);
        Assert.Equal(66.67m, values[ProfessionalServicesKpiNames.FirstResponseMedianMinutes]);
        Assert.Equal(5m, values[ProfessionalServicesKpiNames.OpenTickets]);
        Assert.Equal(75.00m, values[ProfessionalServicesKpiNames.TimeApprovalCompliancePercent]);
        Assert.Equal(2300.00m, values[ProfessionalServicesKpiNames.Mrr]);
        Assert.Equal(28.13m, values[ProfessionalServicesKpiNames.Dso]);
    }

    [Fact]
    public void FinancialKpis_AreOnlyInTheFinancialDataSet()
    {
        // Arrange
        var operations = new ProfessionalServicesKpiSnapshotsDataSet(Mock.Of<ISession>(), Mock.Of<IAuthorizationService>(), RecipeRoundTrip.Localizer<ProfessionalServicesKpiSnapshotsDataSet>());
        var financial = new ProfessionalServicesFinancialKpiSnapshotsDataSet(Mock.Of<ISession>(), Mock.Of<IAuthorizationService>(), RecipeRoundTrip.Localizer<ProfessionalServicesFinancialKpiSnapshotsDataSet>());

        // Act
        var operationFields = operations.Fields.Select(field => field.Name).ToHashSet(StringComparer.Ordinal);
        var financialFields = financial.Fields.Select(field => field.Name).ToHashSet(StringComparer.Ordinal);

        // Assert
        Assert.All(ProfessionalServicesKpiNames.Financial, name => Assert.DoesNotContain(name, operationFields));
        Assert.All(ProfessionalServicesKpiNames.Financial, name => Assert.Contains(name, financialFields));
        Assert.All(ProfessionalServicesKpiNames.Operations, name => Assert.Contains(name, operationFields));
    }

    [Theory]
    [InlineData(null, false, false)]
    [InlineData("ViewProfessionalServicesAnalytics", false, false)]
    [InlineData("ViewProfessionalServicesFinancials", false, false)]
    [InlineData("ViewSiteWideProfessionalServicesTrends", false, false)]
    [InlineData("ViewProfessionalServicesAnalytics ViewSiteWideProfessionalServicesTrends", true, false)]
    [InlineData("ViewProfessionalServicesFinancials ViewSiteWideProfessionalServicesTrends", true, true)]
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
        var operations = new ProfessionalServicesKpiSnapshotsDataSet(Mock.Of<ISession>(), authorization.Object, RecipeRoundTrip.Localizer<ProfessionalServicesKpiSnapshotsDataSet>());
        var financial = new ProfessionalServicesFinancialKpiSnapshotsDataSet(Mock.Of<ISession>(), authorization.Object, RecipeRoundTrip.Localizer<ProfessionalServicesFinancialKpiSnapshotsDataSet>());

        // Act
        var canReadOperations = await operations.CanReadAsync(context, TestContext.Current.CancellationToken);
        var canReadFinancial = await financial.CanReadAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((readsOperations, readsFinancial), (canReadOperations, canReadFinancial));
        Assert.Contains(ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesFinancials, ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesAnalytics.ImpliedBy);
    }
}
