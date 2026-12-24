using CrestApps.Core;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.A2A.Services;
using CrestApps.OrchardCore.AI.A2A.ViewModels;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.A2A.Drivers;

/// <summary>
/// Picks the A2A connections of an AI profile. Adding or removing one is checked by
/// <see cref="A2AConnectionProfileAccessCheck"/>, the rule of the profiles API, version restore, the Profile Builder and
/// the profile tools, so only someone who may manage A2A connections changes them.
/// </summary>
internal sealed class AIProfileA2AConnectionsDisplayDriver : DisplayDriver<AIProfile>
{
    private static readonly LocalizationSource _capabilitiesSource = LocalizationSource.Create<AIProfileA2AConnectionsDisplayDriver>("Capabilities");
    private static readonly LocalizationSource _a2AConnectionsSource = LocalizationSource.Create<AIProfileA2AConnectionsDisplayDriver>("A2A connections");

    private readonly ICatalog<A2AConnection> _store;
    private readonly A2AConnectionProfileAccessCheck _accessCheck;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileA2AConnectionsDisplayDriver"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="accessCheck">The check of who may add or remove an A2A connection of a profile.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor, for the person who saves the profile.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfileA2AConnectionsDisplayDriver(
        ICatalog<A2AConnection> store,
        A2AConnectionProfileAccessCheck accessCheck,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<AIProfileA2AConnectionsDisplayDriver> stringLocalizer)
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

        return Initialize<EditProfileA2AConnectionsViewModel>("EditProfileA2AConnection_Edit", model =>
            model.A2AConnections = AIConnectionPicker.GetEntries(connections, profile.GetOrCreate<AIProfileA2AMetadata>().ConnectionIds))
            .Location(l => l.Zone("Content", "4").Tab(_capabilitiesSource, "8").Card(_a2AConnectionsSource, "30"));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProfile profile, UpdateEditorContext context)
    {
        var connections = await _store.GetAllAsync();

        if (connections.Count == 0)
        {
            return null;
        }

        var model = new EditProfileA2AConnectionsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // A deleted connection drops out of the profile without a check, as it always did; it can do nothing anyway.
        var saved = connections.Select(connection => connection.ItemId)
            .Intersect(profile.GetOrCreate<AIProfileA2AMetadata>().ConnectionIds ?? [])
            .ToArray();
        var posted = (model.A2AConnections ?? []).Where(entry => entry is not null).ToArray();

        // A saved connection that was not in the posted picker, because the user may not see it, stays.
        var kept = saved.Except(posted.Select(entry => entry.ItemId));

        var metadata = new AIProfileA2AMetadata
        {
            ConnectionIds = connections.Select(connection => connection.ItemId)
                .Intersect(posted.Where(entry => entry.IsSelected).Select(entry => entry.ItemId).Concat(kept))
                .ToArray(),
        };

        var current = new AIProfile();
        current.Put(new AIProfileA2AMetadata { ConnectionIds = saved });

        var changed = new AIProfile();
        changed.Put(metadata);

        var errors = new Dictionary<string, string[]>();

        await _accessCheck.CheckAsync(new AIProfileCapabilityAccessContext(current, changed, _httpContextAccessor.HttpContext?.User, errors));

        if (errors.Count > 0)
        {
            // Refused, not dropped: the profile keeps the connections it had and the save fails with the reason.
            foreach (var message in errors.Values.SelectMany(messages => messages))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.A2AConnections), message);
            }

            return await EditAsync(profile, context);
        }

        profile.Put(metadata);

        return await EditAsync(profile, context);
    }
}
