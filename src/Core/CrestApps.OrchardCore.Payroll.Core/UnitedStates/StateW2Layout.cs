using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// What a state's W-2 file has of its own beside the Social Security Administration's EFW2 records, from the state's
/// published specifications.
/// </summary>
public sealed class StateW2Layout
{
    /// <summary>Gets or sets the state, such as US-OH.</summary>
    public string Jurisdiction { get; set; }

    /// <summary>Gets or sets the state's name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets whether the file can be written.</summary>
    public StateW2FileStatus Status { get; set; }

    /// <summary>Gets or sets why the file can't be written, or why there is none.</summary>
    public string Reason { get; set; }

    /// <summary>Gets or sets the state's numeric code, such as 39.</summary>
    public string Code { get; set; }

    /// <summary>Gets or sets the records of the file, among RA, RE, RW, RS, RT, RV and RF.</summary>
    public IList<string> Records { get; set; } = [];

    /// <summary>Gets or sets what ends a record: a carriage return and a line feed, unless the state wants none.</summary>
    public string LineEnd { get; set; } = "\r\n";

    /// <summary>Gets or sets whether the last record ends that way too.</summary>
    public bool LastLineEnd { get; set; } = true;

    /// <summary>
    /// Gets or sets who is filed only when tax was withheld: Person leaves out each person without the state's tax,
    /// Employer an employer that withheld none; empty files everyone.
    /// </summary>
    public string OnlyWithheld { get; set; }

    /// <summary>Gets or sets the tax code of the state's income tax, when another tax of the state has fields of its own.</summary>
    public string IncomeTax { get; set; }

    /// <summary>Gets or sets the jurisdiction of the local tax the state takes, such as US-IN-COUNTY.</summary>
    public string Locality { get; set; }

    /// <summary>Gets or sets how the state writes the employer's account number.</summary>
    public StateW2Account Account { get; set; } = new();

    /// <summary>Gets or sets the fields of the RS record that aren't the Social Security Administration's.</summary>
    public IList<StateW2Field> Fields { get; set; } = [];

    /// <summary>Gets or sets the fields of the state's own RV record.</summary>
    public IList<StateW2Field> ReturnFields { get; set; } = [];

    /// <summary>Gets or sets the fields of the state's own RT record, or none for the federal one.</summary>
    public IList<StateW2Field> TotalFields { get; set; } = [];

    /// <summary>Gets or sets the fields of the state's own RF record, or none for the federal one.</summary>
    public IList<StateW2Field> FinalFields { get; set; } = [];

    /// <summary>Gets or sets the title of the state's specifications.</summary>
    public string Source { get; set; }

    /// <summary>Gets or sets the address of the state's specifications.</summary>
    public string SourceUrl { get; set; }

    /// <summary>Gets whether the file reads the amounts of single taxes, not only the income tax.</summary>
    [JsonIgnore]
    public bool ReadsTaxes
        => !string.IsNullOrEmpty(IncomeTax) || Fields.Any(item => item.Value?.StartsWith("@Tax:", StringComparison.Ordinal) == true);
}
