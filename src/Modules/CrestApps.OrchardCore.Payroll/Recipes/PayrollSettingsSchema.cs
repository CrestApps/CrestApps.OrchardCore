using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;

namespace CrestApps.OrchardCore.Payroll.Recipes;

/// <summary>
/// Describes Payroll's site settings in Orchard Core's Settings recipe step.
/// </summary>
internal sealed class PayrollSettingsSchema : SiteSettingsSchemaBase
{
    public override string Name => nameof(PayrollSettings);

    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("Payroll's settings.")
            .Properties(
                (nameof(PayrollSettings.AllowPreparerToApprove), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the person who prepared a pay run may approve it. Off by default.")),
                (nameof(PayrollSettings.AllowChangingOwnPay), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether people may change their own pay through the admin pages. Off by default.")),
                (nameof(PayrollSettings.EmployeeReview), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether employees review their coming pay in My Pay before a run is submitted. Off by default.")),
                (nameof(PayrollSettings.DefaultCountryPack), new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The country pack of a new employer, such as US.")),
                (nameof(PayrollSettings.DefaultCurrency), new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The currency of a new employer, such as USD.")),
                (nameof(PayrollSettings.MinimumHourlyWage), new JsonSchemaBuilder().Type(SchemaValueType.Number | SchemaValueType.Null).Description("The least an hour a tipped person must earn with their tips, or null for no check.")),
                (nameof(PayrollSettings.MaximumTipCredit), new JsonSchemaBuilder().Type(SchemaValueType.Number | SchemaValueType.Null).Description("The most an hour of tips counts toward the minimum wage.")),
                (nameof(PayrollSettings.TaxProvider), new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The name of the tax provider that works out taxes, or null for the only one there is.")),
                (nameof(PayrollSettings.MinimumNetPay), new JsonSchemaBuilder().Type(SchemaValueType.Number).Minimum(0).Description("The least net pay a statement may have; deductions taken after tax are cut below it. Defaults to 0.")),
                (nameof(PayrollSettings.CompanyEmployerId), new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The id of the employer that is the site's own company: the one Payroll pays its staff as, and the one a new pay run or pay profile belongs to unless another employer is chosen. Null takes the oldest employer.")))
            .AdditionalProperties(true);
}
