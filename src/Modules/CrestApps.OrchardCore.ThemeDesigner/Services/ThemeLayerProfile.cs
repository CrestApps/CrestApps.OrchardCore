namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A profile with widgets in a layer.
/// </summary>
/// <param name="ProfileId">The identifier of the profile.</param>
/// <param name="ProfileName">The name of the profile.</param>
/// <param name="IsSaved">Whether the profile has them now. Otherwise only its published version does.</param>
/// <param name="IsPublished">Whether visitors see the profile with them.</param>
public sealed record ThemeLayerProfile(string ProfileId, string ProfileName, bool IsSaved, bool IsPublished);
