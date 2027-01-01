using System.Text.Json;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;

/// <summary>
/// A field of a wage file.
/// </summary>
public sealed class StateWageFileField
{
    /// <summary>The key of a field with a city's tax; its format is the city, such as US-NY-NYC.</summary>
    public const string CityTaxKey = "incomeTax.city";

    /// <summary>Gets or sets the first position, or the column's number in a file of comma-separated lines; from 1.</summary>
    public int Start { get; set; }

    /// <summary>Gets or sets the length, or the most characters of a column; zero for no limit.</summary>
    public int Length { get; set; }

    /// <summary>Gets or sets what the field holds, such as person.ssn.</summary>
    public string Key { get; set; }

    /// <summary>Gets or sets how the value is written when it isn't the usual way of its key.</summary>
    public string Format { get; set; }

    /// <summary>Gets or sets the text that is always written.</summary>
    public string Value { get; set; }
}
