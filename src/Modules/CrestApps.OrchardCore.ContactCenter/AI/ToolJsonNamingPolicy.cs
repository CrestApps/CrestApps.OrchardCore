using System.Text.Json;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// Names the fields of a tool's answer in camel case, without the <c>Utc</c> ending of a stored time: the times are written
/// in the time zone of the person who asks, so the ending would tell the model the wrong zone.
/// </summary>
internal sealed class ToolJsonNamingPolicy : JsonNamingPolicy
{
    private const string UtcEnding = "Utc";

    /// <inheritdoc />
    public override string ConvertName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        return CamelCase.ConvertName(name.Length > UtcEnding.Length && name.EndsWith(UtcEnding, StringComparison.Ordinal)
            ? name[..^UtcEnding.Length]
            : name);
    }
}
