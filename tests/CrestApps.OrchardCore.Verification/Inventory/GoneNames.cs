namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// What the older of two sides has and the newer one doesn't.
/// </summary>
/// <param name="Features">The feature IDs.</param>
/// <param name="Migrations">The full names of the migration classes. A renamed class runs again on a site that has its tables.</param>
/// <param name="RecipeSteps">The names of the recipe steps.</param>
/// <param name="Permissions">The names of the permissions.</param>
internal sealed record GoneNames(
    IReadOnlyList<string> Features,
    IReadOnlyList<string> Migrations,
    IReadOnlyList<string> RecipeSteps,
    IReadOnlyList<string> Permissions);
