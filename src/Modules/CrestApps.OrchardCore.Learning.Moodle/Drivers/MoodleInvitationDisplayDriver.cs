using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Learning.Moodle.Invitations;
using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Learning.Moodle.Drivers;

/// <summary>
/// Edits a wave of invitations.
/// </summary>
internal sealed class MoodleInvitationDisplayDriver : DisplayDriver<MoodleInvitation>
{
    private static readonly LocalizationSource _emailSource = LocalizationSource.Create<MoodleInvitationDisplayDriver>("Email");
    private static readonly LocalizationSource _sendingSource = LocalizationSource.Create<MoodleInvitationDisplayDriver>("Sending");

    private const int MaximumSubjectLength = 200;
    private const int MaximumMessageLength = 5_000;

    private readonly ILocalClock _localClock;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleInvitationDisplayDriver"/> class.
    /// </summary>
    /// <param name="localClock">Turns times of the person into UTC and back.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleInvitationDisplayDriver(ILocalClock localClock, IClock clock, IStringLocalizer<MoodleInvitationDisplayDriver> stringLocalizer)
    {
        _localClock = localClock;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(MoodleInvitation invitation, BuildEditorContext context)
        => Combine(
            Initialize<MoodleInvitationFieldsViewModel>("MoodleInvitationEmail_Edit", model =>
            {
                model.Subject = invitation.Subject;
                model.Message = invitation.Message;
            }).Location(l => l.Zone("Content", "1").Card(_emailSource, "10")),
            Initialize<MoodleInvitationFieldsViewModel>("MoodleInvitationSending_Edit", async model =>
            {
                model.Audience = invitation.Audience;
                model.PerHour = invitation.PerHour;
                model.Start = invitation.StartUtc is { } start ? (await _localClock.ConvertToLocalAsync(DateTime.SpecifyKind(start, DateTimeKind.Utc))).DateTime : null;
            }).Location(l => l.Zone("Content", "1").Card(_sendingSource, "20")));

    /// <inheritdoc />
    public override async Task<IDisplayResult> UpdateAsync(MoodleInvitation invitation, UpdateEditorContext context)
    {
        var model = new MoodleInvitationFieldsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        invitation.Audience = model.Audience;
        invitation.Subject = model.Subject?.Trim();
        invitation.Message = model.Message?.Trim();
        invitation.PerHour = model.PerHour ?? 0;
        invitation.StartUtc = model.Start is { } start ? await _localClock.ToUtcLenientAsync(start) : null;

        if (!Enum.IsDefined(invitation.Audience))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Audience), S["Choose who gets the email."]);
        }

        CheckText(context, nameof(model.Subject), invitation.Subject, MaximumSubjectLength, S["Write a subject."], S["The subject can have up to {0} characters.", MaximumSubjectLength]);
        CheckText(context, nameof(model.Message), invitation.Message, MaximumMessageLength, S["Write a message."], S["The message can have up to {0} characters.", MaximumMessageLength]);

        if (invitation.PerHour is < 1 or > MoodleInvitationConstants.MaximumPerHour)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.PerHour), S["Choose between 1 and {0} people an hour.", MoodleInvitationConstants.MaximumPerHour]);
        }

        if (invitation.StartUtc < _clock.UtcNow)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Start), S["This time has passed. Choose a later one, or leave it empty to start now."]);
        }

        return Edit(invitation, context);
    }

    private void CheckText(UpdateEditorContext context, string field, string text, int maximum, LocalizedString missing, LocalizedString tooLong)
    {
        if (string.IsNullOrEmpty(text))
        {
            context.Updater.ModelState.AddModelError(Prefix, field, missing);
        }
        else if (text.Length > maximum)
        {
            context.Updater.ModelState.AddModelError(Prefix, field, tooLong);
        }
    }
}
