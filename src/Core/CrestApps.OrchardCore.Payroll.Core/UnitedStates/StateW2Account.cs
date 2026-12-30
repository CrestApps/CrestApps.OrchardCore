using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// How a state writes the employer's account number.
/// </summary>
public sealed class StateW2Account
{
    /// <summary>Gets or sets the pattern the number has, without its hyphens and spaces and in capitals.</summary>
    public string Pattern { get; set; }

    /// <summary>Gets or sets what the number looks like, for a person who has to correct it.</summary>
    public string Hint { get; set; }

    /// <summary>Gets or sets the group of the pattern written, or 0 for the whole number.</summary>
    public int Group { get; set; }

    /// <summary>Gets or sets the length of the field.</summary>
    public int Length { get; set; } = 20;

    /// <summary>Gets or sets whether the field is filled with zeros on the left rather than blanks on the right.</summary>
    public bool Zeros { get; set; }

    /// <summary>Gets or sets whether the number is needed only when tax was withheld.</summary>
    public bool WhenWithheld { get; set; }
}
