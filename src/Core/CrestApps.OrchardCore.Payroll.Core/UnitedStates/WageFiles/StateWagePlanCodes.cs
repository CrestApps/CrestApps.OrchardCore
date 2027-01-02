namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;

/// <summary>
/// The codes a state's wage file says with which programs insure a person's wages: unemployment insurance, and disability
/// insurance of the state or of the employer's own plan.
/// </summary>
public sealed class StateWagePlanCodes
{
    /// <summary>Gets or sets the tax of the state's disability insurance, such as US-CA-SDI.</summary>
    public string DisabilityTax { get; set; }

    /// <summary>Gets or sets the code for both.</summary>
    public string Both { get; set; }

    /// <summary>Gets or sets the code for disability insurance alone.</summary>
    public string DisabilityOnly { get; set; }

    /// <summary>Gets or sets the code for unemployment insurance alone, of a person exempt from disability insurance.</summary>
    public string UnemploymentExempt { get; set; }

    /// <summary>Gets or sets the code for unemployment insurance with the employer's own disability plan.</summary>
    public string UnemploymentVoluntary { get; set; }

    /// <summary>Gets or sets the code for the employer's own disability plan alone.</summary>
    public string VoluntaryOnly { get; set; }

    /// <summary>Gets or sets the code for neither.</summary>
    public string None { get; set; }
}
