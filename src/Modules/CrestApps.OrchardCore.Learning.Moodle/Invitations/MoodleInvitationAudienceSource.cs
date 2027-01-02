using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.Outreach;
using CrestApps.OrchardCore.Outreach.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Invitations;

/// <summary>
/// The people a wave of invitations goes to. It walks over the users of the site, so that a run of the move meanwhile
/// changes nothing for it.
/// </summary>
internal sealed class MoodleInvitationAudienceSource : IOutreachAudienceSource
{
    private const int ReadSize = 200;

    // A batch that finds nobody among this many users ends, so that it does not outlive its lease on a large site.
    private const int MaximumRead = 5_000;

    private readonly MoodleInvitationPeople _people;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleInvitationAudienceSource"/> class.
    /// </summary>
    /// <param name="people">The people.</param>
    public MoodleInvitationAudienceSource(MoodleInvitationPeople people)
    {
        _people = people;
    }

    /// <inheritdoc/>
    public string Name
        => MoodleInvitationConstants.Name;

    /// <inheritdoc/>
    public async Task<OutreachAudiencePage> GetPageAsync(OutreachRun run, string cursor, int pageSize, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);

        var settings = run.GetOrCreate<MoodleInvitationSettings>();
        var recipients = new List<OutreachRecipient>();
        var after = long.TryParse(cursor, NumberStyles.None, CultureInfo.InvariantCulture, out var position) ? position : 0;

        for (var read = 0; read < MaximumRead;)
        {
            var users = await _people.PageAsync(after, ReadSize, cancellationToken);

            foreach (var user in users)
            {
                after = user.Id;

                // Somebody this run invited before it was interrupted has left the audience, which is as it should be.
                if (!_people.IsInvited(user, settings))
                {
                    continue;
                }

                recipients.Add(new OutreachRecipient
                {
                    Key = user.UserId,
                    Address = user.Email,
                    DisplayName = user.UserName,
                    SkipReason = string.IsNullOrWhiteSpace(user.Email) ? OutreachConstants.SkipReasons.NoAddress : null,
                });

                if (recipients.Count >= pageSize)
                {
                    return new OutreachAudiencePage { Recipients = recipients, NextCursor = after.ToString(CultureInfo.InvariantCulture) };
                }
            }

            if (users.Count < ReadSize)
            {
                return new OutreachAudiencePage { Recipients = recipients };
            }

            read += users.Count;
        }

        return new OutreachAudiencePage { Recipients = recipients, NextCursor = after.ToString(CultureInfo.InvariantCulture) };
    }
}
