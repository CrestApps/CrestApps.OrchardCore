using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The time services resolve on a tenant where Time Approvals, Projects and Agreements are on together. The time
/// tracker's project task charge resolver reads agreement coverage, coverage reads every agreement usage provider, and
/// Time Approvals' usage providers read the time tracker. When a usage provider took the tracker in its constructor,
/// resolving the tracker never ended: the factory registrations hide the cycle from the container's own check, so the
/// tenant's setup and every page that logs time hung instead of failing.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class TimeServicesResolveTests
{
    private readonly ProfessionalServicesTestHost _host;

    public TimeServicesResolveTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task TheTimeServices_AgreementBalances_AndProjectCostSources_Resolve_WithProjectsAndAgreementsOn()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var tenant = await _host.CreateTenantFromRecipeAsync(
            OrchardTestHost.BlankRecipe,
            TimeTrackerConstants.Features.Approvals,
            ProjectsConstants.Features.Projects,
            AgreementsConstants.Features.Agreements)
            .WaitAsync(TimeSpan.FromMinutes(5), cancellationToken);

        // Act
        var resolved = await _host.InTenantAsync(tenant, services => Task.Run(() =>
            services.GetRequiredService<ITimeTrackerService>() is not null
            && services.GetRequiredService<ITimeApprovalService>() is not null
            && services.GetRequiredService<IAgreementBalanceService>() is not null
            && services.GetServices<IProjectCostSource>().Any()))
            .WaitAsync(TimeSpan.FromMinutes(1), cancellationToken);

        // Assert
        Assert.True(resolved);
    }
}
