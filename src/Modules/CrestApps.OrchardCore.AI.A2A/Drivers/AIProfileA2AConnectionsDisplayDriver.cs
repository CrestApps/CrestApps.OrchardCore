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
        var connections = await _store.GetAllAsync();

        if (connections.Count == 0)
        {
            return null;
        }

        return Initialize<EditProfileA2AConnectionsViewModel>("EditProfileA2AConnection_Edit", model =>
        {
            var a2aMetadata = profile.GetOrCreate<AIProfileA2AMetadata>();

            model.A2AConnections = connections
            .Select(entry => new ToolEntry
            {
                ItemId = entry.ItemId,
                DisplayText = entry.DisplayText,
                IsSelected = a2aMetadata.ConnectionIds?.Contains(entry.ItemId) ?? false,
            }).OrderBy(entry => entry.DisplayText)
        .ToArray();
        }).Location(l => l.Zone("Content", "4").Tab(_capabilitiesSource, "8").Card(_a2AConnectionsSource, "30"));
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

        var ids = model.A2AConnections?.Where(x => x.IsSelected).Select(x => x.ItemId).ToArray();

        var metadata = new AIProfileA2AMetadata();

        if (ids is null || ids.Length == 0)
        {
            metadata.ConnectionIds = [];
        }
        else
        {
            metadata.ConnectionIds = connections.Select(x => x.ItemId)
                .Intersect(ids)
                .ToArray();
        }

        // A deleted connection drops out of the profile without a check, as it always did; it can do nothing anyway.
        var current = new AIProfile();
        current.Put(new AIProfileA2AMetadata
        {
            ConnectionIds = connections.Select(x => x.ItemId)
                .Intersect(profile.GetOrCreate<AIProfileA2AMetadata>().ConnectionIds ?? [])
                .ToArray(),
        });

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

            return Edit(profile, context);
        }

        profile.Put(metadata);

        return Edit(profile, context);
    }
}
