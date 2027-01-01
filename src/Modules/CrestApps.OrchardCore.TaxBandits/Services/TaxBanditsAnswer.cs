using System.Net;
using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// What TaxBandits answered to a call about one return.
/// </summary>
/// <param name="StatusCode">The HTTP status.</param>
/// <param name="Body">The answer, or <see langword="null"/> when it isn't one TaxBandits writes.</param>
/// <param name="FormName">The form as TaxBandits names it, such as <c>Form941</c>.</param>
public sealed record TaxBanditsAnswer(HttpStatusCode StatusCode, JsonObject Body, string FormName)
{
    /// <summary>Gets the submission the return is in.</summary>
    public string SubmissionId
        => Text(Body, "SubmissionId");

    /// <summary>Gets the return among those that went well, or <see langword="null"/>.</summary>
    public JsonObject Record
        => First("SuccessRecords");

    /// <summary>Gets the return's status wherever it is listed, such as <c>Transmitted</c>, or <see langword="null"/>.</summary>
    public string RecordStatus
        => StatusOf(Record) ?? StatusOf(First("ErrorRecords"));

    /// <summary>Gets the return's id.</summary>
    public string RecordId
        => Text(Record, "RecordId") ?? Text(First("ErrorRecords"), "RecordId");

    /// <summary>
    /// Lists what is wrong, as TaxBandits says it.
    /// </summary>
    /// <returns>The errors, each with the field it is about or the rule it broke.</returns>
    public IReadOnlyList<string> ListErrors()
        => ListErrors(Body, First("ErrorRecords"), Record);

    /// <summary>
    /// Lists the records of a set of statements, each with its own answer.
    /// </summary>
    /// <param name="state">The state whose answers to read, or <see langword="null"/> for the federal ones.</param>
    /// <returns>The records.</returns>
    public IReadOnlyList<TaxBanditsStatement> ListStatements(string state = null)
        =>
        [
            .. new[] { "SuccessRecords", "ErrorRecords" }
                .SelectMany(list => (Body?[TaxBanditsForms.RecordsOf(FormName)] as JsonObject)?[list] as JsonArray ?? [])
                .OfType<JsonObject>()
                .Select(record => (Record: record, Return: ReturnOf(record, state)))
                .Select(pair => new TaxBanditsStatement(
                    Text(pair.Record, "SequenceId"),
                    Text(pair.Record, "RecordId"),
                    (Text(pair.Return, "Status") ?? Text(pair.Record, "Status"))?.ToUpperInvariant(),
                    ListErrors(pair.Record, pair.Return),
                    Text(pair.Return, "Info"))),
        ];

    internal static string Text(JsonObject node, string name)
        => node?[name] is JsonValue value && value.ToString() is { Length: > 0 } text ? text : null;

    private static IReadOnlyList<string> ListErrors(params JsonObject[] parts)
        =>
        [
            .. parts
                .Where(part => part is not null)
                .SelectMany(part => part["Errors"] as JsonArray ?? [])
                .OfType<JsonObject>()
                .Select(error => (Name: NameOf(error), Message: Text(error, "Message")))
                .Where(error => error.Message is not null)
                .Select(error => error.Name is null ? error.Message : $"{error.Name}: {error.Message}")
                .Distinct(StringComparer.Ordinal),
        ];

    private static JsonObject ReturnOf(JsonObject record, string state)
        => state is null
            ? record["FederalReturn"] as JsonObject
            : (record["StateReturns"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(candidate => string.Equals(Text(candidate, "StateCd"), state, StringComparison.OrdinalIgnoreCase));

    // A return the Internal Revenue Service rejected has no field to name, only the number of the rule it broke.
    private static string NameOf(JsonObject error)
        => Text(error, "Name") is { } name && name is not ("Rejected Record" or "Rejected State") ? name : Text(error, "Id");

    // A state's return has the shorter name.
    private static string StatusOf(JsonObject record)
        => Text(record, "RecordStatus") ?? Text(record, "Status");

    private JsonObject First(string list)
        => Records()?[list] is JsonArray { Count: > 0 } records ? records[0] as JsonObject : null;

    // The answer about a state's return has its records at the top, or, asked for its status, in a list of its own.
    private JsonObject Records()
        => TaxBanditsStateReturns.IsReturn(FormName)
            ? (Body?["StateFilingRecords"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault() ?? Body
            : Body?[TaxBanditsForms.RecordsOf(FormName)] as JsonObject;
}
