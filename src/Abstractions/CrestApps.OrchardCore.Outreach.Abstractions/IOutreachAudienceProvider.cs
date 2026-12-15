using System.Security.Claims;
using CrestApps.OrchardCore.Outreach.Models;

namespace CrestApps.OrchardCore.Outreach;

/// <summary>
/// An audience a person picks for a bulk send, such as a mailing list for a newsletter: a broadcast or a campaign
/// offers its audiences and sets up its outreach run for the one picked, so no sender knows the feature behind it.
/// </summary>
public interface IOutreachAudienceProvider
{
    /// <summary>
    /// Gets the provider's name, kept with what was picked; the run's audience source is usually of the same name.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the name people see, such as "A mailing list".
    /// </summary>
    string DisplayName { get; }

    /// <summary>
    /// Returns whether the audience can be sent to on a channel, such as mailing lists on e-mail only.
    /// </summary>
    /// <param name="channel">The channel.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    bool Supports(string channel);

    /// <summary>
    /// Returns the audiences people can pick now.
    /// </summary>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>The audiences.</returns>
    Task<IReadOnlyList<OutreachAudienceOption>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether a person may send to the provider's audiences, such as a mailing list, on top of the permission the
    /// send itself asks for. A feature that offers the audiences asks it before it lists them and before it starts a send.
    /// The default lets everyone who may start the send.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns><see langword="true"/> when the person may.</returns>
    Task<bool> CanSendAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => Task.FromResult(true);

    /// <summary>
    /// Returns one audience, whether people can pick it now or not.
    /// </summary>
    /// <param name="id">The audience's id.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>The audience, or <see langword="null"/> when it doesn't exist.</returns>
    Task<OutreachAudienceOption> FindAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets an outreach run up to send to an audience: its audience source and what it reads, its consent purpose, and
    /// the scope of its recipients' unsubscribe link (<see cref="OutreachConstants.UnsubscribeScopeKindProperty"/>).
    /// </summary>
    /// <param name="run">The run, not started yet.</param>
    /// <param name="id">The audience's id.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns><see langword="false"/> when the audience can't be sent to, such as a list that was deleted or turned off.</returns>
    Task<bool> ConfigureAsync(OutreachRun run, string id, CancellationToken cancellationToken = default);
}

/// <summary>
/// An audience a person can pick.
/// </summary>
/// <param name="Id">The audience's id.</param>
/// <param name="DisplayText">The name people see.</param>
/// <param name="IsAvailable">Whether it can be sent to now.</param>
public sealed record OutreachAudienceOption(string Id, string DisplayText, bool IsAvailable);
