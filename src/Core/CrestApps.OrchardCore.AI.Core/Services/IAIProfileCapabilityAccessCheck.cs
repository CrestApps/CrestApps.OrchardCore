using System.Security.Claims;
using CrestApps.Core.AI.Models;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Adds a capability of an AI profile, such as its MCP or A2A connections, to the rule
/// <see cref="AIProfileCapabilityAccess"/> applies to every way a profile is changed: the profiles API, the profile
/// tools and the Profile Builder. A module that owns a capability registers one.
/// </summary>
public interface IAIProfileCapabilityAccessCheck
{
    /// <summary>
    /// Adds an error for each capability the user added or removed but may not.
    /// </summary>
    /// <param name="context">The change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    ValueTask CheckAsync(AIProfileCapabilityAccessContext context, CancellationToken cancellationToken = default);
}

/// <summary>
/// A change of an AI profile's capabilities, checked by <see cref="IAIProfileCapabilityAccessCheck"/>.
/// </summary>
public sealed class AIProfileCapabilityAccessContext
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileCapabilityAccessContext"/> class.
    /// </summary>
    /// <param name="current">The profile as saved, or <see langword="null"/> for a new one.</param>
    /// <param name="changed">The profile as it is to be saved.</param>
    /// <param name="user">The user changing it.</param>
    /// <param name="errors">The errors by capability.</param>
    public AIProfileCapabilityAccessContext(AIProfile current, AIProfile changed, ClaimsPrincipal user, IDictionary<string, string[]> errors)
    {
        Current = current;
        Changed = changed;
        User = user;
        Errors = errors;
    }

    /// <summary>
    /// Gets the profile as saved, or <see langword="null"/> for a new one.
    /// </summary>
    public AIProfile Current { get; }

    /// <summary>
    /// Gets the profile as it is to be saved.
    /// </summary>
    public AIProfile Changed { get; }

    /// <summary>
    /// Gets the user changing it.
    /// </summary>
    public ClaimsPrincipal User { get; }

    /// <summary>
    /// Gets the errors by capability.
    /// </summary>
    public IDictionary<string, string[]> Errors { get; }

    /// <summary>
    /// Names a record in a refusal by its title, with its ID for API callers, which send IDs.
    /// </summary>
    /// <param name="id">The record's ID.</param>
    /// <param name="displayText">The record's title, or <see langword="null"/> when it has none or no longer exists.</param>
    /// <returns>The title followed by the ID in parentheses, or the ID alone.</returns>
    public static string Describe(string id, string displayText)
        => string.IsNullOrWhiteSpace(displayText) || string.Equals(displayText, id, StringComparison.Ordinal)
            ? id
            : $"{displayText} ({id})";

    /// <summary>
    /// Gets the names in <paramref name="before"/> and <paramref name="after"/> that were added or removed although they
    /// are not in <paramref name="usable"/>.
    /// </summary>
    /// <param name="before">The names as saved.</param>
    /// <param name="after">The names as they are to be saved.</param>
    /// <param name="usable">The names the user may add or remove.</param>
    /// <returns>The refused names.</returns>
    public static string[] GetRefused(IEnumerable<string> before, IEnumerable<string> after, IEnumerable<string> usable)
    {
        var beforeNames = new HashSet<string>(before ?? [], StringComparer.OrdinalIgnoreCase);
        var afterNames = new HashSet<string>(after ?? [], StringComparer.OrdinalIgnoreCase);
        var usableNames = new HashSet<string>(usable ?? [], StringComparer.OrdinalIgnoreCase);

        return [.. afterNames.Where(name => !beforeNames.Contains(name))
            .Concat(beforeNames.Where(name => !afterNames.Contains(name)))
            .Where(name => !usableNames.Contains(name))
            .Order(StringComparer.OrdinalIgnoreCase)];
    }
}
