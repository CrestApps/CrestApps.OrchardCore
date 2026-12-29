using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Accounts.Recipes;

/// <summary>
/// Describes <see cref="AccountHealthSettings"/> for the Settings recipe step.
/// </summary>
internal sealed class AccountHealthSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(AccountHealthSettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => Record(
            "How much each signal counts in the health score of an account.",
            (nameof(AccountHealthSettings.Weights), MapOf(WholeNumber("The weight, 0 to 10; 0 leaves the signal out of the score.").Minimum(0).Maximum(AccountHealthSettings.MaxWeight), "The weights, by the key of the signal, such as tickets.open. A signal without a weight counts 1.")));
}
