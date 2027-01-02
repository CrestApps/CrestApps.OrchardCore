using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Learning.Moodle.Moves.People;
using CrestApps.OrchardCore.Outreach;
using CrestApps.OrchardCore.Outreach.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Invitations;

/// <summary>
/// Writes the invitation of one person, in their language.
/// </summary>
internal sealed class MoodleInvitationRenderer : IOutreachTemplateRenderer
{
    private readonly MoodleInvitationPeople _people;
    private readonly MoodleInvitationWriter _writer;
    private readonly MoodleInvitationService _service;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleInvitationRenderer"/> class.
    /// </summary>
    /// <param name="people">The people.</param>
    /// <param name="writer">Writes the email.</param>
    /// <param name="service">Knows what the site can do.</param>
    public MoodleInvitationRenderer(MoodleInvitationPeople people, MoodleInvitationWriter writer, MoodleInvitationService service)
    {
        _people = people;
        _writer = writer;
        _service = service;
    }

    /// <inheritdoc/>
    public string Name
        => MoodleInvitationConstants.Name;

    /// <inheritdoc/>
    public async Task<OutreachContent> RenderAsync(OutreachRun run, OutreachRecipient recipient, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(recipient);

        var links = await _service.GetLinksAsync();

        // The batch is tried again later, and the run fails with this text when the address is still missing.
        if (links.SignIn is null)
        {
            throw new InvalidOperationException("Invitations need the site's base URL for the links in them.");
        }

        if (await _people.FindAsync(recipient.Key, cancellationToken) is not { } user)
        {
            return new OutreachContent();
        }

        using var language = TemplatedEmailCulture.Use(MoodleUserWriter.GetCulture(user));

        return _writer.Write(run.Template, _people.Describe(user), links);
    }
}
