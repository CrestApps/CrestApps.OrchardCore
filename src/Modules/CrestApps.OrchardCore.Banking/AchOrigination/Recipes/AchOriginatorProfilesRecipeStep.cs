using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Core.Recipes;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Recipes;

/// <summary>
/// Imports ACH originators, matched by id and then by name. Their bank account is matched by id, so import the
/// <c>BankAccounts</c> step first.
/// </summary>
internal sealed class AchOriginatorProfilesRecipeStep : NamedCatalogRecipeStep<AchOriginatorProfile>
{
    /// <summary>
    /// The property that holds the originators.
    /// </summary>
    public const string EntriesName = "Originators";

    public AchOriginatorProfilesRecipeStep(INamedCatalogManager<AchOriginatorProfile> manager)
        : base(AchOriginationConstants.ProfilesRecipeStepName, EntriesName, manager)
    {
    }

    protected override bool MatchByName => true;
}
