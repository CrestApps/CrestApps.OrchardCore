using CrestApps.OrchardCore.AccountingSync;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Integrations.Rmm;
using CrestApps.OrchardCore.Tickets;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The service desk, asset and accounting pages whose editors and lists were reworked render on a professional services tenant: the asset
/// editor with the Addresses editor and the media picker, the accounting mapping editor with its record pickers, the
/// sync log without a package, the RMM alert list with its search, the ticket list and New From Template without
/// templates, the change list, and the list editors on the shared repeater (template child tickets, escalation steps,
/// the change risk questions and points, asset type attributes and meters).
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class ServiceDeskPagesTests
{
    private readonly ProfessionalServicesTestHost _host;

    public ServiceDeskPagesTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task ReworkedPages_Open()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(
            AccountingSyncConstants.Features.AccountingSync,
            AssetsConstants.Features.Assets,
            RmmConstants.Features.Rmm,
            TicketsConstants.Features.Templates,
            TicketsCmdbConstants.Features.Changes);

        // Act
        var failures = await ProfessionalServicesAdminPages.FindFailuresAsync(
            _host,
            tenant,
            "Admin/tickets",
            "Admin/tickets/new-from-template",
            "Admin/tickets/templates/create",
            "Admin/tickets/escalations/create",
            "Admin/Settings/service-desk",
            "Admin/tickets/changes",
            "Admin/assets",
            "Admin/assets/types",
            "Admin/assets/types/edit",
            "Admin/accounting-sync/mappings",
            "Admin/accounting-sync/mappings/create",
            "Admin/accounting-sync/log",
            "Admin/integrations/rmm/alerts?Options.Search=disk",
            "Admin/Settings/" + AccountingSyncConstants.SettingsGroupId);

        // Assert
        Assert.Empty(failures);
    }
}
