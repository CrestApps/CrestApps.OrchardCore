namespace CrestApps.OrchardCore.Payroll.LocalTaxes;

/// <summary>
/// The names the module uses.
/// </summary>
public static class LocalTaxesConstants
{
    /// <summary>The feature that suggests local tax codes from an address.</summary>
    public const string Feature = "CrestApps.OrchardCore.Payroll.LocalTaxes";

    /// <summary>The recipe step that imports how each state's local tax codes are found.</summary>
    public const string CodeRulesRecipeStepName = "PayrollLocalTaxCodeRules";
}
