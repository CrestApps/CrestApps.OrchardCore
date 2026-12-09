using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.AI;

/// <summary>
/// Reads or binds an in-memory filter through its display drivers. The caller owns authorization and execution.
/// </summary>
public interface IAIFilterEditor
{
    /// <summary>
    /// Returns the editable sections and any validation errors. Omit changes to inspect the fields.
    /// Reserved fields are supplied separately by the caller.
    /// </summary>
    Task<(object Sections, object Errors)> BindAsync<T>(T filter, JsonObject changes, params string[] reserved) where T : class;
}
