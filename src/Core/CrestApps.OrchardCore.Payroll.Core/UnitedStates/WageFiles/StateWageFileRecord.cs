using System.Text.Json;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;

/// <summary>
/// A record of a wage file.
/// </summary>
public sealed class StateWageFileRecord
{
    /// <summary>Written once a file.</summary>
    public const string File = "File";

    /// <summary>Written once an employer.</summary>
    public const string Employer = "Employer";

    /// <summary>Written once a person.</summary>
    public const string Person = "Person";

    /// <summary>Gets or sets the record's code, such as S.</summary>
    public string Code { get; set; }

    /// <summary>Gets or sets how often it is written: File, Employer or Person.</summary>
    public string Level { get; set; }

    /// <summary>Gets or sets the record's length, or zero in a file of comma-separated lines.</summary>
    public int Length { get; set; }

    /// <summary>Gets or sets the names of the columns of a file of comma-separated lines.</summary>
    public IList<string> Columns { get; set; } = [];

    /// <summary>Gets or sets the fields that aren't blank.</summary>
    public IList<StateWageFileField> Fields { get; set; } = [];
}
