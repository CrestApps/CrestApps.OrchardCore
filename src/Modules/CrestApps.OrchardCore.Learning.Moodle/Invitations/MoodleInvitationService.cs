using CrestApps.Core;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Moves.People;
using CrestApps.OrchardCore.Outreach;
using CrestApps.OrchardCore.Outreach.Models;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.LegacyPasswords;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Invitations;

/// <summary>
/// Invites the people a move brought: starts and stops waves of emails that tell them how to sign in here.
/// </summary>
public sealed class MoodleInvitationService
{
    private const int MaximumWaves = 50;

    private readonly IOutreachEngine _engine;
    private readonly ITemplatedEmailSender _emails;
    private readonly ISignInLinks _links;
    private readonly MoodleInvitationPeople _people;
    private readonly MoodleInvitationWriter _writer;
    private readonly ILegacyPasswordService _passwords;

    private MoodleInvitationLinks _known;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleInvitationService"/> class.
    /// </summary>
    /// <param name="engine">Sends the waves.</param>
    /// <param name="emails">Sends a test.</param>
    /// <param name="links">The pages a person signs in with.</param>
    /// <param name="people">The people.</param>
    /// <param name="writer">Writes the email.</param>
    /// <param name="passwords">The passwords from another system, while their feature is on.</param>
    public MoodleInvitationService(
        IOutreachEngine engine,
        ITemplatedEmailSender emails,
        ISignInLinks links,
        MoodleInvitationPeople people,
        MoodleInvitationWriter writer,
        ILegacyPasswordService passwords = null)
    {
        _engine = engine;
        _emails = emails;
        _links = links;
        _people = people;
        _writer = writer;
        _passwords = passwords;
    }

    /// <summary>
    /// Gets the pages an invitation can send a person to.
    /// </summary>
    /// <returns>The pages.</returns>
    public async Task<MoodleInvitationLinks> GetLinksAsync()
        => _known ??= new(await _links.GetSignInUrlAsync(), await _links.GetPasswordResetUrlAsync(), await _links.GetEmailCodeUrlAsync());

    /// <summary>
    /// Gets what the site can do for the people who are invited.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The state.</returns>
    public async Task<MoodleInvitationState> GetStateAsync(CancellationToken cancellationToken = default)
        => new(_emails.CanSend, await GetLinksAsync(), _passwords is null ? 0 : await _passwords.CountAsync(cancellationToken));

    /// <summary>
    /// Gets the waves of a move, the newest first.
    /// </summary>
    /// <param name="source">The move.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The waves.</returns>
    public Task<IReadOnlyList<OutreachRun>> GetWavesAsync(MoodleSource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        return _engine.GetRunsAsync(MoodleInvitationConstants.OwnerType, source.ItemId, MaximumWaves, cancellationToken);
    }

    /// <summary>
    /// Starts a wave, unless another one of the move has not ended.
    /// </summary>
    /// <param name="source">The move.</param>
    /// <param name="invitation">What to send, to whom and when.</param>
    /// <param name="userId">The person who sends it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="false"/> when another wave has not ended.</returns>
    public async Task<bool> StartAsync(MoodleSource source, MoodleInvitation invitation, string userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(invitation);

        if ((await GetWavesAsync(source, cancellationToken)).Any(wave => !wave.IsFinished))
        {
            return false;
        }

        var pace = MoodleInvitationPace.Of(invitation.PerHour);
        var run = new OutreachRun
        {
            Name = invitation.Subject,
            OwnerType = MoodleInvitationConstants.OwnerType,
            OwnerId = source.ItemId,
            AudienceSource = MoodleInvitationConstants.Name,
            Renderer = MoodleInvitationConstants.Name,
            Sender = MoodleInvitationConstants.Name,
            ActorId = userId,
            Template = new OutreachTemplate { Subject = invitation.Subject, Body = invitation.Message },
            NotBeforeUtc = invitation.StartUtc,
            PageSize = pace.PageSize,
            BatchInterval = pace.Interval,
        };

        run.Put(new MoodleInvitationSettings { SourceSystem = source.GetSourceSystem(), Audience = invitation.Audience });
        await _engine.StartAsync(run, cancellationToken);

        return true;
    }

    /// <summary>
    /// Stops a wave. At most the batch that is being sent at the moment still goes out.
    /// </summary>
    /// <param name="source">The move.</param>
    /// <param name="waveId">The wave.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when it was stopped.</returns>
    public async Task<bool> StopAsync(MoodleSource source, string waveId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        return await _engine.FindRunAsync(waveId, cancellationToken) is { OwnerType: MoodleInvitationConstants.OwnerType } wave &&
            wave.OwnerId == source.ItemId &&
            await _engine.CancelAsync(waveId, cancellationToken);
    }

    /// <summary>
    /// Stops what has not ended, for a move that is deleted.
    /// </summary>
    /// <param name="source">The move.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task StopAllAsync(MoodleSource source, CancellationToken cancellationToken = default)
    {
        foreach (var wave in (await GetWavesAsync(source, cancellationToken)).Where(wave => !wave.IsFinished))
        {
            await _engine.CancelAsync(wave.ItemId, cancellationToken);
        }
    }

    /// <summary>
    /// Sends an invitation to the person who writes it, as somebody who has just been moved would get it.
    /// </summary>
    /// <param name="invitation">What to send.</param>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The address it went to, or <see langword="null"/> when it could not be sent.</returns>
    public async Task<string> SendTestAsync(MoodleInvitation invitation, string userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invitation);

        var state = await GetStateAsync(cancellationToken);

        if (!state.IsReady || await _people.FindAsync(userId, cancellationToken) is not { Email.Length: > 0 } user)
        {
            return null;
        }

        var reader = _people.Describe(user, state.CarriedPasswords > 0 ? MoodleInvitationPassword.Moodle : MoodleInvitationPassword.None);
        var isSent = await _emails.SendAsync(
            new TemplatedEmail { To = user.Email, Culture = MoodleUserWriter.GetCulture(user), Reference = user.UserId },
            _ =>
            {
                var content = _writer.Write(new OutreachTemplate { Subject = invitation.Subject, Body = invitation.Message }, reader, state.Links);

                return Task.FromResult(new TemplatedEmailContent { Subject = content.Subject, Text = content.TextBody, Html = content.Body });
            },
            cancellationToken);

        return isSent ? user.Email : null;
    }
}
