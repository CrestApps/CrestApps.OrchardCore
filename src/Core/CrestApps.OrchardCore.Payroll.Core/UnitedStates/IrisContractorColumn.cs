namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// A column of the Internal Revenue Service's file of Forms 1099-NEC: a fact of the form, or a value that is always the
/// same. A column with neither is left empty.
/// </summary>
public sealed class IrisContractorColumn
{
    /// <summary>Gets or sets the name in the header.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the fact the column holds, such as payer.tin.</summary>
    public string Key { get; set; }

    /// <summary>Gets or sets the value the column always holds.</summary>
    public string Value { get; set; }

    /// <summary>Gets or sets the value for a recipient who is a person, when it isn't <see cref="Value"/>.</summary>
    public string PersonValue { get; set; }

    /// <summary>Gets or sets the fact without which the value is left out, such as payer.phone.</summary>
    public string When { get; set; }
}
