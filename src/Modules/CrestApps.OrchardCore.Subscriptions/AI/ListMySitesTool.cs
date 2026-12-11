using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Subscriptions.AI;

/// <summary>
/// Lists the sites the signed-in customer bought, as their My Sites page does
/// (<see cref="CustomerSitesExtensions.ListCustomerSitesAsync"/>): name, site name, where each stands in the customer's
/// words (<see cref="CustomerSite.State"/>), its address once it is ready, and when it was bought, in their time zone. It
/// acts only for the caller and takes no user. The setup's administrator password, user name and email, and the
/// technical error of a failed attempt, are never returned.
/// </summary>
internal sealed class ListMySitesTool : MySubscriptionsToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listMySites";

    private static readonly JsonElement _jsonSchema = Schema("""
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the sites the signed-in customer bought, with their address once ready and whether each is being created, retrying, ready or needs help.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (GetOwnerId(caller) is not { } ownerId)
        {
            return NotAllowedMessage;
        }

        var sites = await services.GetRequiredService<ITenantProvisioningJobStore>().ListCustomerSitesAsync(ownerId, cancellationToken);
        var items = new List<object>();

        foreach (var site in sites)
        {
            items.Add(new
            {
                title = string.IsNullOrEmpty(site.Job.TenantTitle) ? site.Job.TenantName : site.Job.TenantTitle,
                siteName = site.Job.TenantName,
                status = site.State switch
                {
                    CustomerSiteState.Ready => "ready",
                    CustomerSiteState.NeedsHelp => "needsHelp",
                    CustomerSiteState.Retrying => "retrying",
                    _ => "beingCreated",
                },
                url = site.SiteUrl,
                bought = await LocalTimeAsync(services, site.Job.CreatedUtc),
                note = site.State == CustomerSiteState.NeedsHelp ? "We could not finish setting this site up. Please contact support." : null,
            });
        }

        return Json(new
        {
            items,
            total = items.Count,
            message = items.Count == 0 ? "You have not bought a site." : null,
        });
    }
}
