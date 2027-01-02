using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// One thing a decision is based on, with where it comes from and when it was true. The facts of a decision are stored
/// with it, so it can be judged again later without asking the sources.
/// </summary>
public sealed class OutboundFact
{
    private static readonly JsonSerializerOptions _serializerOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        Converters = { new JsonStringEnumConverter() },
    };

    private object _typedValue;
    private JsonNode _value;

    /// <summary>
    /// Gets or sets the fact's key, one of <see cref="OutboundFactKeys"/>.
    /// </summary>
    public string Key { get; set; }

    /// <summary>
    /// Gets or sets how much the source could say.
    /// </summary>
    public OutboundFactState State { get; set; }

    /// <summary>
    /// Gets or sets the source's name.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets when the fact was read.
    /// </summary>
    public DateTime ReadUtc { get; set; }

    /// <summary>
    /// Gets or sets why the fact isn't known, in words for a person who looks into it. It holds nothing personal.
    /// </summary>
    public string Problem { get; set; }

    /// <summary>
    /// Gets or sets the value as it is stored.
    /// </summary>
    public JsonNode Value
    {
        get => _value ??= _typedValue is null ? null : JsonSerializer.SerializeToNode(_typedValue, _typedValue.GetType(), _serializerOptions);
        set
        {
            _value = value;
            _typedValue = null;
        }
    }

    /// <summary>
    /// Returns a known fact.
    /// </summary>
    /// <typeparam name="T">The value's type.</typeparam>
    /// <param name="key">The key.</param>
    /// <param name="value">The value.</param>
    /// <param name="source">The source's name.</param>
    public static OutboundFact Known<T>(string key, T value, string source = null)
        where T : class
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(value);

        return new OutboundFact
        {
            Key = key,
            State = OutboundFactState.Known,
            Source = source,
            _typedValue = value,
        };
    }

    /// <summary>
    /// Returns a fact the source doesn't know.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="problem">Why it isn't known.</param>
    /// <param name="source">The source's name.</param>
    public static OutboundFact Unknown(string key, string problem = null, string source = null)
        => WithoutValue(key, OutboundFactState.Unknown, problem, source);

    /// <summary>
    /// Returns a fact whose source couldn't be asked.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="problem">What went wrong.</param>
    /// <param name="source">The source's name.</param>
    public static OutboundFact Unavailable(string key, string problem = null, string source = null)
        => WithoutValue(key, OutboundFactState.Unavailable, problem, source);

    /// <summary>
    /// Returns the value, or <see langword="null"/> when the fact isn't known.
    /// </summary>
    /// <typeparam name="T">The value's type.</typeparam>
    public T As<T>()
        where T : class
    {
        if (State != OutboundFactState.Known)
        {
            return null;
        }

        if (_typedValue is T typed)
        {
            return typed;
        }

        // Read once: a stored fact is read by several rules.
        var value = _value?.Deserialize<T>(_serializerOptions);
        _typedValue = value;

        return value;
    }

    private static OutboundFact WithoutValue(string key, OutboundFactState state, string problem, string source)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);

        return new OutboundFact
        {
            Key = key,
            State = state,
            Source = source,
            Problem = problem,
        };
    }
}
