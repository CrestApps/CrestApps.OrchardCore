using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Downloads.Models;
using CrestApps.OrchardCore.Downloads.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Downloads.AI;

/// <summary>
/// Lists what the signed-in customer can download, from all their paid orders, as their Downloads page does
/// (<see cref="AccountDownloadService"/>): file, product, order, downloads left, expiry, and whether each link works, with
/// the link to that page. It acts only for the caller and takes no user. The per-file download links
/// (<c>downloads/{token}</c>) are bearer links to the files and are never returned: the customer downloads from their
/// Downloads page. Like that page, it needs only a signed-in customer.
/// </summary>
internal sealed class ListMyDownloadsTool : DownloadsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listMyDownloads";

    /// <summary>
    /// The name of the route of the customer's Downloads page.
    /// </summary>
    public const string DownloadsPageRouteName = "AccountDownloads";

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
    public override string Description => "Lists the signed-in customer's own downloads: file, product, order, downloads left, expiry and whether each still works, plus the link to their Downloads page, where they download the files.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var userId = caller.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            return NotAllowedMessage;
        }

        var downloads = await services.GetRequiredService<AccountDownloadService>().ListAsync(userId, cancellationToken);
        var items = new List<object>();

        foreach (var download in downloads)
        {
            var entitlement = download.Entitlement;

            items.Add(new
            {
                fileName = entitlement.FileName,
                product = entitlement.ProductTitle,
                orderNumber = entitlement.OrderNumber ?? download.Order.OrderNumber,
                downloadsUsed = entitlement.DownloadCount,
                downloadLimit = entitlement.DownloadLimit,
                remaining = entitlement.Remaining,
                expiresAt = await LocalTimeAsync(services, entitlement.ExpiresUtc),
                works = download.Problem == DownloadProblem.None,
                state = download.Problem switch
                {
                    DownloadProblem.None => "working",
                    DownloadProblem.Revoked => "revoked",
                    DownloadProblem.Expired => "expired",
                    DownloadProblem.LimitReached => "overLimit",
                    _ => "notFound",
                },
            });
        }

        return Json(new
        {
            items,
            total = items.Count,
            downloadsPageUrl = GetAdminPath(services, DownloadsPageRouteName, new { }),
            message = items.Count == 0
                ? "You have nothing to download yet: none of your paid orders bought a digital file."
                : "Download the files from your Downloads page. For a download that no longer works, contact the store.",
        });
    }
}
