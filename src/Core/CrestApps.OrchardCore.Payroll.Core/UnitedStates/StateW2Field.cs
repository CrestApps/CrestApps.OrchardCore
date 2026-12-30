using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// A field of a state's record.
/// </summary>
public sealed class StateW2Field
{
    /// <summary>Gets or sets the first position, from 1.</summary>
    public int Start { get; set; }

    /// <summary>Gets or sets the length.</summary>
    public int Length { get; set; }

    /// <summary>Gets or sets the text, or the value it stands for when it begins with @; blanks when empty.</summary>
    public string Value { get; set; }

    /// <summary>Gets or sets whether a text is filled with zeros on the left. An amount and a count always are.</summary>
    public bool Zeros { get; set; }
}
