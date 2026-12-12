using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Waivers.Models;

namespace CrestApps.OrchardCore.Waivers.Recipes;

/// <summary>
/// Creates or updates waiver documents with their versions, matched by <c>ItemId</c>.
/// </summary>
internal sealed class WaiverDocumentsRecipeStep : CatalogRecipeStep<WaiverDocument>
{
    public const string EntriesName = "Documents";

    public WaiverDocumentsRecipeStep(ICatalogManager<WaiverDocument> manager)
        : base(WaiversConstants.RecipeSteps.Documents, EntriesName, manager)
    {
    }
}

/// <summary>
/// Creates or updates waiver signatures, matched by <c>ItemId</c>, such as signatures moved from another site.
/// </summary>
internal sealed class WaiverSignaturesRecipeStep : CatalogRecipeStep<WaiverSignature>
{
    public const string EntriesName = "Signatures";

    public WaiverSignaturesRecipeStep(ICatalogManager<WaiverSignature> manager)
        : base(WaiversConstants.RecipeSteps.Signatures, EntriesName, manager)
    {
    }
}
