using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.PageSections;
using CrestApps.OrchardCore.ProfessionalServices.Portal.Models;
using CrestApps.OrchardCore.ProfessionalServices.Portal.Services;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Data.Migration;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.RateLimits;
using OrchardCore.Users.Events;

namespace CrestApps.OrchardCore.ProfessionalServices.Portal;

/// <summary>
/// Adds the Professional Services Portal part (whether the account shares its requests with all its members) to the Account type.
/// </summary>
internal sealed class ProfessionalServicesPortalMigrations : DataMigration
{
    private readonly IContentDefinitionManager _contentDefinitionManager;

    public ProfessionalServicesPortalMigrations(IContentDefinitionManager contentDefinitionManager)
    {
        _contentDefinitionManager = contentDefinitionManager;
    }

    public async Task<int> CreateAsync()
    {
        await _contentDefinitionManager.AlterPartDefinitionAsync(nameof(ProfessionalServicesPortalAccountPart), part => part
            .Attachable()
            .WithDisplayName("Client Portal")
            .WithDescription("Whether the account's members all see its requests in the portal."));

        if (await _contentDefinitionManager.GetTypeDefinitionAsync(AccountsConstants.ContentTypes.Account) is { } account
            && !account.Parts.Any(part => part.PartDefinition?.Name == nameof(ProfessionalServicesPortalAccountPart)))
        {
            await _contentDefinitionManager.AlterTypeDefinitionAsync(AccountsConstants.ContentTypes.Account, type => type
                .WithPart(nameof(ProfessionalServicesPortalAccountPart), part => part.WithPosition("25")));
        }

        return 1;
    }
}
