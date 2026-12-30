using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// Whether a state takes Forms W-2, and whether this site has its file.
/// </summary>
public enum StateWageFileStatus
{
    /// <summary>The state's file can be written.</summary>
    Supported,

    /// <summary>The state takes Forms W-2, but its file can't be written, for the reason given.</summary>
    Refused,

    /// <summary>The state doesn't take Forms W-2.</summary>
    NotFiled,
}

/// <summary>
/// What a state's W-2 file has of its own beside the Social Security Administration's EFW2 records, from the state's
/// published specifications.
/// </summary>
public sealed class StateWageLayout
{
    /// <summary>Gets or sets the state, such as US-OH.</summary>
    public string Jurisdiction { get; set; }

    /// <summary>Gets or sets the state's name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets whether the file can be written.</summary>
    public StateWageFileStatus Status { get; set; }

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
    public StateWageAccount Account { get; set; } = new();

    /// <summary>Gets or sets the fields of the RS record that aren't the Social Security Administration's.</summary>
    public IList<StateWageField> Fields { get; set; } = [];

    /// <summary>Gets or sets the fields of the state's own RV record.</summary>
    public IList<StateWageField> ReturnFields { get; set; } = [];

    /// <summary>Gets or sets the fields of the state's own RT record, or none for the federal one.</summary>
    public IList<StateWageField> TotalFields { get; set; } = [];

    /// <summary>Gets or sets the fields of the state's own RF record, or none for the federal one.</summary>
    public IList<StateWageField> FinalFields { get; set; } = [];

    /// <summary>Gets or sets the title of the state's specifications.</summary>
    public string Source { get; set; }

    /// <summary>Gets or sets the address of the state's specifications.</summary>
    public string SourceUrl { get; set; }

    /// <summary>Gets whether the file reads the amounts of single taxes, not only the income tax.</summary>
    [JsonIgnore]
    public bool ReadsTaxes
        => !string.IsNullOrEmpty(IncomeTax) || Fields.Any(item => item.Value?.StartsWith("@Tax:", StringComparison.Ordinal) == true);
}

/// <summary>
/// How a state writes the employer's account number.
/// </summary>
public sealed class StateWageAccount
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

/// <summary>
/// A field of a state's record.
/// </summary>
public sealed class StateWageField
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

/// <summary>
/// The states' W-2 files.
/// </summary>
public static class StateWageLayouts
{
    private const string ResourceName = "CrestApps.OrchardCore.Payroll.Core.us-state-wage-files.json";

    private static readonly JsonSerializerOptions _options = new() { Converters = { new JsonStringEnumConverter() } };

    /// <summary>Gets the states with a rule about Forms W-2. A state without an income tax has none.</summary>
    public static IReadOnlyDictionary<string, StateWageLayout> All { get; } = Load();

    /// <summary>
    /// Gets a state's file.
    /// </summary>
    /// <param name="jurisdiction">The state, such as US-OH.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="InvalidOperationException">When the state has no file, or this site can't write it.</exception>
    public static StateWageLayout Get(string jurisdiction)
    {
        if (string.IsNullOrEmpty(jurisdiction) || !All.TryGetValue(jurisdiction, out var layout))
        {
            throw new InvalidOperationException($"This site has no W-2 file for {(string.IsNullOrEmpty(jurisdiction) ? "a state that isn't given" : jurisdiction)}.");
        }

        return layout.Status switch
        {
            StateWageFileStatus.NotFiled => throw new InvalidOperationException($"There is no file to make: {layout.Reason}"),
            StateWageFileStatus.Refused => throw new InvalidOperationException($"The W-2 file of {layout.Name} can't be made here: {layout.Reason}"),
            _ => layout,
        };
    }

    private static Dictionary<string, StateWageLayout> Load()
    {
        using var stream = typeof(StateWageLayouts).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The resource {ResourceName} is missing.");

        return JsonSerializer.Deserialize<List<StateWageLayout>>(stream, _options).ToDictionary(layout => layout.Jurisdiction, StringComparer.OrdinalIgnoreCase);
    }
}

/// <summary>An employer of a state's W-2 file.</summary>
/// <param name="Employer">The employer; the people of its records are those of <paramref name="People"/>.</param>
/// <param name="AccountId">The employer's account number with the state, as typed.</param>
/// <param name="PrivatePlans">The numbers of the employer's approved private plans of the year, by program.</param>
/// <param name="People">The people.</param>
public sealed record StateWageEmployer(Efw2Employer Employer, string AccountId, IReadOnlyDictionary<string, string> PrivatePlans, IReadOnlyList<StateWagePerson> People);

/// <summary>A person of a state's W-2 file.</summary>
/// <param name="StaffMemberId">The staff member, to name them in a problem.</param>
/// <param name="Person">The person.</param>
/// <param name="Wages">The state wages (box 16).</param>
/// <param name="Tax">The state income tax (box 17).</param>
/// <param name="Taxes">The amounts of each tax the person paid the state, or <see langword="null"/> when they weren't kept.</param>
/// <param name="Localities">The local amounts of the state (boxes 18 to 20).</param>
public sealed record StateWagePerson(string StaffMemberId, Efw2Person Person, decimal Wages, decimal Tax, IReadOnlyList<PayrollFilingTaxAmount> Taxes, IReadOnlyList<PayrollFilingJurisdictionAmount> Localities);
