using System.Text.Json;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;

/// <summary>
/// The layout of a state's quarterly wage file, read from the agency's own document. The layouts are written by
/// utilities/payroll-tax/build_wage_files.py from the field tables under tests/fixtures/tax: never edit the file by hand.
/// </summary>
public sealed class StateWageFileLayout
{
    /// <summary>The kind of a file of comma-separated lines.</summary>
    public const string Csv = "csv";

    private static readonly Lazy<IReadOnlyList<StateWageFileLayout>> _all = new(Load);

    /// <summary>Gets the layouts.</summary>
    public static IReadOnlyList<StateWageFileLayout> All => _all.Value;

    /// <summary>Gets or sets the name, such as US-CA, or US-WA-PFML for a program with a file of its own.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets the state, such as US-CA.</summary>
    public string State { get; set; }

    /// <summary>Gets or sets the kind: fixedWidth or csv.</summary>
    public string Kind { get; set; }

    /// <summary>Gets or sets the title of the agency's document.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets the document's edition.</summary>
    public string Edition { get; set; }

    /// <summary>Gets or sets the document's address.</summary>
    public string Url { get; set; }

    /// <summary>Gets or sets whether letters are written in capitals.</summary>
    public bool UpperCase { get; set; }

    /// <summary>Gets or sets whether the file starts with the columns' names.</summary>
    public bool Header { get; set; }

    /// <summary>Gets or sets whether a file holds one employer only.</summary>
    public bool OneEmployer { get; set; }

    /// <summary>Gets or sets the most people a file holds, or zero for no limit.</summary>
    public int MaximumPeople { get; set; }

    /// <summary>Gets or sets the most hours of a person, or zero for no limit.</summary>
    public int MaximumHours { get; set; }

    /// <summary>Gets or sets the characters a name may have beside letters.</summary>
    public string NameCharacters { get; set; } = " -'";

    /// <summary>Gets or sets the characters other text may have beside letters and digits.</summary>
    public string TextCharacters { get; set; } = " -'.,#/&";

    /// <summary>Gets or sets what the file needs beside the usual: birthDate.</summary>
    public IList<string> Requires { get; set; } = [];

    /// <summary>Gets or sets the records, in the order they are written.</summary>
    public IList<StateWageFileRecord> Records { get; set; } = [];

    /// <summary>
    /// Finds a layout.
    /// </summary>
    /// <param name="id">The name, such as US-CA.</param>
    /// <returns>The layout, or <see langword="null"/> when the state's file isn't supported.</returns>
    public static StateWageFileLayout Find(string id)
        => All.FirstOrDefault(layout => string.Equals(layout.Id, id, StringComparison.OrdinalIgnoreCase));

    private static List<StateWageFileLayout> Load()
    {
        using var stream = typeof(StateWageFileLayout).Assembly.GetManifestResourceStream("CrestApps.OrchardCore.Payroll.Core.state-wage-files.json");

        return JsonSerializer.Deserialize<List<StateWageFileLayout>>(stream, JsonSerializerOptions.Web);
    }
}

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

/// <summary>
/// A field of a wage file.
/// </summary>
public sealed class StateWageFileField
{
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
