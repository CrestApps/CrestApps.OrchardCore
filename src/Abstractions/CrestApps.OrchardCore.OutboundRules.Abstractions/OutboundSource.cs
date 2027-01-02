using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Consent;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// A path that calls or texts people, registered with <c>AddOutboundSource</c>. The gate refuses a path it doesn't
/// know.
/// </summary>
public sealed class OutboundSource
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundSource"/> class.
    /// </summary>
    /// <param name="key">The path's key, such as <c>telephony.soft-phone</c>.</param>
    public OutboundSource(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);

        Key = key;
    }

    /// <summary>
    /// Gets the path's key.
    /// </summary>
    public string Key { get; }

    /// <summary>
    /// Gets or sets a value indicating whether a person dials the number, so a contact that names no purpose has the one the
    /// site chose for hand-dialed calls.
    /// </summary>
    public bool UsesHandDialedPurpose { get; set; }

    /// <summary>
    /// Gets or sets the name people read.
    /// </summary>
    [JsonIgnore]
    public LocalizationSource DisplayName { get; set; }

    /// <summary>
    /// Gets or sets the channel, one of <see cref="ConsentChannels"/>.
    /// </summary>
    public string Channel { get; set; } = ConsentChannels.Phone;

    /// <summary>
    /// Gets or sets how the path contacts people when a request doesn't say.
    /// </summary>
    public OutboundTechnology Technology { get; set; } = OutboundTechnology.AutomatedDialing;

    /// <summary>
    /// Gets or sets the purpose of a request that names none.
    /// </summary>
    public string DefaultPurpose { get; set; } = ConsentPurposes.Marketing;

    /// <summary>
    /// Gets the purposes the path may be used for; empty for any. <see cref="DefaultPurpose"/> is always one of them.
    /// </summary>
    public HashSet<string> PermittedPurposes { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets how long a decision may take before it is given up, which refuses.
    /// </summary>
    public TimeSpan TimeLimit { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Returns whether the path may be used for a purpose.
    /// </summary>
    /// <param name="purpose">The purpose.</param>
    public bool Permits(string purpose)
        => PermittedPurposes.Count == 0 ||
            PermittedPurposes.Contains(purpose) ||
            string.Equals(purpose, DefaultPurpose, StringComparison.OrdinalIgnoreCase);
}
