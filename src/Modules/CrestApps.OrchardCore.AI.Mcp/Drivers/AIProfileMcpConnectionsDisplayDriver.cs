using CrestApps.Core;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.AI.Mcp.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Mcp.Drivers;

/// <summary>
/// Picks the MCP connections of an AI profile. Adding or removing one is checked by
/// <see cref="McpConnectionProfileAccessCheck"/>, the rule of the profiles API, version restore, the Profile Builder and
/// the profile tools, so only someone who may manage MCP connections changes them.
/// </summary>
internal sealed class AIProfileMcpConnectionsDisplayDriver : DisplayDriver<AIProfile>
{
    private static readonly LocalizationSource _capabilitiesSource = LocalizationSource.Create<AIProfileMcpConnectionsDisplayDriver>("Capabilities");
    private static readonly LocalizationSource _mCPConnectionsSource = LocalizationSource.Create<AIProfileMcpConnectionsDisplayDriver>("MCP connections");

    private readonly ICatalog<McpConnection> _store;
    private readonly McpConnectionProfileAccessCheck _accessCheck;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileMcpConnectionsDisplayDriver"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="accessCheck">The check of who may add or remove an MCP connection of a profile.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor, for the person who saves the profile.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfileMcpConnectionsDisplayDriver(
        ICatalog<McpConnection> store,
        McpConnectionProfileAccessCheck accessCheck,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<AIProfileMcpConnectionsDisplayDriver> stringLocalizer)
    {
        _store = store;
        _accessCheck = accessCheck;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(AIProfile profile, BuildEditorContext context)
    {
        // A connection shows what the site talks to, so only someone who may add or remove it sees its name.
        if (!await _accessCheck.MayManageAsync(_httpContextAccessor.HttpContext?.User))
        {
            return null;
        }

        var connections = await _store.GetAllAsync();

        if (connections.Count == 0)
        {
            return null;
        }

        return Initialize<EditProfileMcpConnectionsViewModel>("EditProfileMcpConnection_Edit", model =>
            model.Connections = AIConnectionPicker.GetEntries(connections, profile.GetOrCreate<AIProfileMcpMetadata>().ConnectionIds))
            .Location(l => l.Zone("Content", "3").Tab(_capabilitiesSource, "8").Card(_mCPConnectionsSource, "20"));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProfile profile, UpdateEditorContext context)
    {
        var connections = await _store.GetAllAsync();

        if (connections.Count == 0)
        {
            return null;
        }

        var model = new EditProfileMcpConnectionsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // A deleted connection drops out of the profile without a check, as it always did; it can do nothing anyway.
        var saved = connections.Select(connection => connection.ItemId)
            .Intersect(profile.GetOrCreate<AIProfileMcpMetadata>().ConnectionIds ?? [])
            .ToArray();
        var posted = (model.Connections ?? []).Where(entry => entry is not null).ToArray();

        // A saved connection that was not in the posted picker, because the user may not see it, stays.
        var kept = saved.Except(posted.Select(entry => entry.ItemId));

        var metadata = new AIProfileMcpMetadata
        {
            ConnectionIds = connections.Select(connection => connection.ItemId)
                .Intersect(posted.Where(entry => entry.IsSelected).Select(entry => entry.ItemId).Concat(kept))
                .ToArray(),
        };

        var current = new AIProfile();
        current.Put(new AIProfileMcpMetadata { ConnectionIds = saved });

        var changed = new AIProfile();
        changed.Put(metadata);

        var errors = new Dictionary<string, string[]>();

        await _accessCheck.CheckAsync(new AIProfileCapabilityAccessContext(current, changed, _httpContextAccessor.HttpContext?.User, errors));

        if (errors.Count > 0)
        {
            // Refused, not dropped: the profile keeps the connections it had and the save fails with the reason.
            foreach (var message in errors.Values.SelectMany(messages => messages))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.Connections), message);
            }

            return await EditAsync(profile, context);
        }

        profile.Put(metadata);

        return await EditAsync(profile, context);
    }
}
