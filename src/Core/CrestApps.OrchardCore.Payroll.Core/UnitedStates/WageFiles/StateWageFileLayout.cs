using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;

/// <summary>
/// The layout of a state's quarterly wage file, read from the agency's own document. The shipped ones are written by
/// utilities/payroll-tax/build_wage_files.py from the field tables under tests/fixtures/tax.
/// </summary>
public sealed class StateWageFileLayout
{
    /// <summary>The kind of a file of comma-separated lines.</summary>
    public const string Csv = "csv";

    /// <summary>The kind of a file whose fields have a position.</summary>
    public const string FixedWidth = "fixedWidth";

    /// <summary>Gets or sets the name, such as US-CA, or US-WA-PFML for a program with a file of its own, from the record.</summary>
    [JsonIgnore]
    public string Id { get; set; }

    /// <summary>Gets or sets the state, such as US-CA, from the record.</summary>
    [JsonIgnore]
    public string State { get; set; }

    /// <summary>Gets or sets the kind: fixedWidth or csv.</summary>
    public string Kind { get; set; }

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

    /// <summary>Gets or sets the taxes whose wages the file reports, the largest of them on each statement: the state's unemployment tax when empty.</summary>
    public IList<string> WageTaxes { get; set; } = [];

    /// <summary>Gets or sets the tax whose taxable wages the file reports: the state's unemployment tax when empty.</summary>
    public string TaxableTax { get; set; }

    /// <summary>Gets or sets the taxes that make pay count for the hours and the months, with * for any characters: <see cref="WageTaxes"/> when empty.</summary>
    public IList<string> CoveredTaxes { get; set; } = [];

    /// <summary>Gets or sets the kinds of pay codes left out of the wages, such as Tips.</summary>
    public IList<string> WithoutKinds { get; set; } = [];

    /// <summary>Gets or sets the program a person can be exempt from that the file asks about, such as US-WA-LTC.</summary>
    public string CareProgram { get; set; }

    /// <summary>Gets or sets the codes that say which programs insure the person's wages, for a state that asks.</summary>
    public StateWagePlanCodes WagePlan { get; set; }

    /// <summary>Gets or sets the records, in the order they are written.</summary>
    public IList<StateWageFileRecord> Records { get; set; } = [];
}
