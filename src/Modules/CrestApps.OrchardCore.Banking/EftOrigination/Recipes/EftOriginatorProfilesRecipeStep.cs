using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Core.Recipes;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Recipes;

/// <summary>
/// Imports EFT originators, matched by id and then by name. Their bank account is matched by id, so import the
/// <c>BankAccounts</c> step first.
/// </summary>
internal sealed class EftOriginatorProfilesRecipeStep : NamedCatalogRecipeStep<EftOriginatorProfile>
{
    /// <summary>
    /// The property that holds the originators.
    /// </summary>
    public const string EntriesName = "Originators";

    public EftOriginatorProfilesRecipeStep(INamedCatalogManager<EftOriginatorProfile> manager)
        : base(EftOriginationConstants.ProfilesRecipeStepName, EntriesName, manager)
    {
    }

    protected override bool MatchByName => true;
}
