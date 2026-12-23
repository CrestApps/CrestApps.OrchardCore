using CrestApps.OrchardCore.FollowUps.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.FollowUps.Services;

/// <summary>
/// The display names of the kinds of follow-up.
/// </summary>
public sealed class FollowUpKindNames
{
    private readonly IFollowUpKindCatalog _kinds;
    private readonly IStringLocalizerFactory _localizerFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpKindNames"/> class.
    /// </summary>
    /// <param name="kinds">The registered kinds.</param>
    /// <param name="localizerFactory">The localizer factory.</param>
    public FollowUpKindNames(IFollowUpKindCatalog kinds, IStringLocalizerFactory localizerFactory)
    {
        _kinds = kinds;
        _localizerFactory = localizerFactory;
    }

    /// <summary>
    /// Gets a kind's display name: its localized name, or its technical name when it has none or is not registered.
    /// </summary>
    /// <param name="name">The kind's name.</param>
    /// <returns>The display name.</returns>
    public string Get(string name)
        => _kinds.Find(name) is { DisplayName: { } displayName } ? _localizerFactory.Localize(displayName).Value : name;
}
