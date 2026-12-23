using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Banking.BankDebits.Recipes;

/// <summary>
/// Describes the BankDebitSettings recipe step to CrestApps Recipes.
/// </summary>
internal sealed class BankDebitSettingsRecipeStepSchema : RecipeStepSchemaBase
{
    /// <inheritdoc />
    public override string Name => BankDebitsConstants.SettingsRecipeStep;

    /// <inheritdoc />
    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                ("ClearingDays", Integer(BankDebitSettings.MinClearingDays, BankDebitSettings.MaxClearingDays, "How many banking days after the money moved a debit counts as paid.")),
                ("MaxRepresentments", Integer(0, BankDebitSettings.MaxRepresentmentLimit, "How often a debit returned for missing funds is presented again.")),
                ("RepresentmentDelayDays", Integer(0, BankDebitSettings.MaxRepresentmentDelayDays, "How many banking days pass before it is presented again.")),
                ("MaxAmount", new JsonSchemaBuilder()
                    .Type(SchemaValueType.Number | SchemaValueType.Null)
                    .ExclusiveMinimum(0)
                    .Description("The largest debit in US dollars, or null for no limit besides those of the ACH originator.")),
                ("EntryDescription", new JsonSchemaBuilder()
                    .Type(SchemaValueType.String)
                    .MaxLength(BankDebitSettings.MaxEntryDescriptionLength)
                    .Description("What the payer's bank statement calls the debits, in letters, digits and spaces.")),
                ("KeepAuthorizationAfterCorrection", new JsonSchemaBuilder()
                    .Type(SchemaValueType.Boolean)
                    .Description("Whether an authorization goes on after the payer's bank corrected the account's numbers. Ask your bank before turning it on.")),
                ("CheckTries", Integer(1, BankDebitSettings.MaxCheckTries, "How often the amounts of the small deposits can be entered.")),
                ("CheckDays", Integer(1, BankDebitSettings.MaxCheckDays, "How many days there are to enter them.")),
                ("MaxChecksPerAccount", Integer(1, BankDebitSettings.MaxChecksPerAccountLimit, "How often one account number is checked within thirty days.")),
            ],
            []);

    private static JsonSchemaBuilder Integer(int least, int most, string description)
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Integer)
            .Minimum(least)
            .Maximum(most)
            .Description(description);
}
