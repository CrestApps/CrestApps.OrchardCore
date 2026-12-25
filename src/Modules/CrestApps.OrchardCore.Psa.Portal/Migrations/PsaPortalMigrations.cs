using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.PageSections;
using CrestApps.OrchardCore.Psa.Portal.Models;
using CrestApps.OrchardCore.Psa.Portal.Services;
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

namespace CrestApps.OrchardCore.Psa.Portal;

/// <summary>
/// Adds the PSA Portal part (whether the account shares its requests with all its members) to the Account type.
/// </summary>
internal sealed class PsaPortalMigrations : DataMigration
{
    private readonly IContentDefinitionManager _contentDefinitionManager;

    public PsaPortalMigrations(IContentDefinitionManager contentDefinitionManager)
    {
        _contentDefinitionManager = contentDefinitionManager;
    }

    public async Task<int> CreateAsync()
    {
        await _contentDefinitionManager.AlterPartDefinitionAsync(nameof(PsaPortalAccountPart), part => part
            .Attachable()
            .WithDisplayName("Client Portal")
            .WithDescription("Whether the account's members all see its requests in the portal."));

        if (await _contentDefinitionManager.GetTypeDefinitionAsync(AccountsConstants.ContentTypes.Account) is { } account
            && !account.Parts.Any(part => part.PartDefinition?.Name == nameof(PsaPortalAccountPart)))
        {
            await _contentDefinitionManager.AlterTypeDefinitionAsync(AccountsConstants.ContentTypes.Account, type => type
                .WithPart(nameof(PsaPortalAccountPart), part => part.WithPosition("25")));
        }

        return 1;
    }
}
