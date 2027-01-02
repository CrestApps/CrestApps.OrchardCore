namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// The feature profiles a parent tenant may use in the plans it sells: the ones its policy allows.
/// </summary>
public sealed class ChildTenantFeatureProfileCatalog : ITenantFeatureProfileCatalog
{
    private readonly SoldChildTenants _children;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildTenantFeatureProfileCatalog"/> class.
    /// </summary>
    /// <param name="children">The child tenants a parent tenant sells.</param>
    public ChildTenantFeatureProfileCatalog(SoldChildTenants children)
    {
        _children = children;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<string>> GetProfileIdsAsync(CancellationToken cancellationToken = default)
        => _children.IsAvailable
            ? [.. (await _children.GetFeatureProfilesAsync(cancellationToken)).Select(profile => profile.Id)]
            : [];
}
