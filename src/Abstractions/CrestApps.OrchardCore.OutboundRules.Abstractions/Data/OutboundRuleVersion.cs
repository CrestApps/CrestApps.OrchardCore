using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.OutboundRules.Data;

/// <summary>
/// What a rule said during a time.
/// </summary>
public sealed class OutboundRuleVersion
{
    private static readonly JsonSerializerOptions _serializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter() },
    };

    private object _typedParameters;

    /// <summary>
    /// Gets or sets the first day it is in force, at the person's place.
    /// </summary>
    public DateOnly EffectiveFrom { get; set; }

    /// <summary>
    /// Gets or sets the last day it is in force; <see langword="null"/> while it is the newest.
    /// </summary>
    public DateOnly? EffectiveTo { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a person with the permission may set a refusal of it aside.
    /// </summary>
    public bool Overridable { get; set; }

    /// <summary>
    /// Gets or sets the words of the source the values come from.
    /// </summary>
    public string Quote { get; set; }

    /// <summary>
    /// Gets or sets the values. Their shape depends on the rule's family.
    /// </summary>
    public JsonObject Parameters { get; set; } = [];

    /// <summary>
    /// Returns the values as their type, which is read once.
    /// </summary>
    /// <typeparam name="T">The type of the family's values.</typeparam>
    public T GetParameters<T>()
        where T : class
    {
        if (_typedParameters is T typed)
        {
            return typed;
        }

        typed = Parameters.Deserialize<T>(_serializerOptions);
        _typedParameters = typed;

        return typed;
    }
}
