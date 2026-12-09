using System.Security.Claims;
using CrestApps.Core;
using CrestApps.OrchardCore.Core.Liquid;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Modules;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Surveys.Core.Invitations;

/// <summary>
/// Runs the invitation lists of a survey as their admin pages do: who may manage them, their settings, and adding people
/// by user name, user audience, cohort or e-mail address. The admin pages and the AI tools both use it.
/// </summary>
public sealed class SurveyInvitationListManager
{
    /// <summary>
    /// The most people one invite adds to a list.
    /// </summary>
    public const int MaxRecipients = 5_000;

    private readonly SurveyStore _surveyStore;
    private readonly SurveyCollectorStore _collectorStore;
    private readonly SurveyInvitationService _invitations;
    private readonly ISurveyAuthorizationService _surveyAuthorization;
    private readonly IAuthorizationService _authorizationService;
    private readonly UserManager<IUser> _userManager;
    private readonly IEnumerable<IUserAudienceService> _audiences;
    private readonly IEnumerable<ICohortService> _cohorts;
    private readonly IEnumerable<ISurveyInvitationSender> _senders;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyInvitationListManager"/> class.
    /// </summary>
    /// <param name="surveyStore">The survey store.</param>
    /// <param name="collectorStore">The collector store.</param>
    /// <param name="invitations">The invitation service.</param>
    /// <param name="surveyAuthorization">The survey authorization service.</param>
    /// <param name="authorizationService">The authorization service, for the audiences and cohorts one may invite.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="audiences">The user audience service, when audiences are on.</param>
    /// <param name="cohorts">The cohort service, when cohorts are on.</param>
    /// <param name="senders">The invitation sender, which tells whether e-mail can be sent.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public SurveyInvitationListManager(
        SurveyStore surveyStore,
        SurveyCollectorStore collectorStore,
        SurveyInvitationService invitations,
        ISurveyAuthorizationService surveyAuthorization,
        IAuthorizationService authorizationService,
        UserManager<IUser> userManager,
        IEnumerable<IUserAudienceService> audiences,
        IEnumerable<ICohortService> cohorts,
        IEnumerable<ISurveyInvitationSender> senders,
        IClock clock,
        IStringLocalizer<SurveyInvitationListManager> stringLocalizer)
    {
        _surveyStore = surveyStore;
        _collectorStore = collectorStore;
        _invitations = invitations;
        _surveyAuthorization = surveyAuthorization;
        _authorizationService = authorizationService;
        _userManager = userManager;
        _audiences = audiences;
        _cohorts = cohorts;
        _senders = senders;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the name a new invitation list starts with.
    /// </summary>
    public string DefaultName => S["Invitations"];

    /// <summary>
    /// Finds a survey the user may manage the invitations of.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="surveyId">The survey's id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The survey, or <see langword="null"/>.</returns>
    public async Task<Survey> FindManagedSurveyAsync(ClaimsPrincipal user, string surveyId, CancellationToken cancellationToken = default)
    {
        var survey = string.IsNullOrEmpty(surveyId) ? null : await _surveyStore.FindByIdAsync(surveyId, cancellationToken);

        return survey is not null && await _surveyAuthorization.AuthorizeAsync(user, survey, SurveyOperation.ManageInvitations, cancellationToken) ? survey : null;
    }

    /// <summary>
    /// Finds an invitation list and its survey when the user may manage the survey's invitations.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="collectorId">The invitation list's id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The survey and the list, or two <see langword="null"/> values when it isn't an invitation list or the user
    /// may not manage it.</returns>
    public async Task<(Survey Survey, SurveyCollector Collector)> FindManagedListAsync(ClaimsPrincipal user, string collectorId, CancellationToken cancellationToken = default)
    {
        var collector = string.IsNullOrEmpty(collectorId) ? null : await _collectorStore.FindByIdAsync(collectorId, cancellationToken);

        if (collector is null || collector.Kind != SurveyCollectorKinds.Invitation)
        {
            return (null, null);
        }

        var survey = await FindManagedSurveyAsync(user, collector.SurveyId, cancellationToken);

        return survey is null ? (null, null) : (survey, collector);
    }

    /// <summary>
    /// Reads the settings of an invitation list.
    /// </summary>
    /// <param name="collector">The invitation list.</param>
    /// <returns>The settings.</returns>
    public static SurveyInvitationListSettings Read(SurveyCollector collector)
    {
        ArgumentNullException.ThrowIfNull(collector);

        var settings = SurveyInvitationService.Settings(collector);

        return new SurveyInvitationListSettings
        {
            Name = collector.Name,
            Subject = settings.Subject,
            Message = settings.Message,
            ExpiresAfterDays = settings.ExpiresAfterDays,
            ReminderCount = settings.ReminderCount,
            ReminderEveryDays = settings.ReminderEveryDays,
        };
    }

    /// <summary>
    /// Checks the settings an invitation list would be saved with. The subject and message are restricted Liquid: a
    /// template that doesn't parse, or uses a filter outside the restricted set, is refused here rather than silently
    /// replaced by the default text when it is sent.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The problems; empty when the settings can be saved.</returns>
    public IReadOnlyList<SurveyFieldError> Validate(SurveyInvitationListSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var errors = new List<SurveyFieldError>();

        if (string.IsNullOrWhiteSpace(settings.Name))
        {
            errors.Add(new SurveyFieldError(nameof(settings.Name), S["Give the invitation list a name."]));
        }

        if (!RestrictedLiquid.TryValidate(settings.Subject, out var subjectError))
        {
            errors.Add(new SurveyFieldError(nameof(settings.Subject), S["The subject's Liquid can't be used: {0}", subjectError]));
        }

        if (!RestrictedLiquid.TryValidate(settings.Message, out var messageError))
        {
            errors.Add(new SurveyFieldError(nameof(settings.Message), S["The message's Liquid can't be used: {0}", messageError]));
        }

        return errors;
    }

    /// <summary>
    /// Creates an invitation list for a survey, open, owned by the user.
    /// </summary>
    /// <param name="user">The user who creates it.</param>
    /// <param name="survey">The survey.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The list, or the problems that stopped it.</returns>
    public async Task<(SurveyCollector Collector, IReadOnlyList<SurveyFieldError> Errors)> CreateAsync(ClaimsPrincipal user, Survey survey, SurveyInvitationListSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(survey);

        var errors = Validate(settings);

        if (errors.Count > 0)
        {
            return (null, errors);
        }

        var collector = new SurveyCollector
        {
            ItemId = IdGenerator.GenerateId(),
            SurveyId = survey.ItemId,
            Kind = SurveyCollectorKinds.Invitation,
            Token = SurveyNames.NewToken(),
            Status = CollectorStatus.Open,
            CreatedUtc = _clock.UtcNow,
            ModifiedUtc = _clock.UtcNow,
            OwnerId = SurveyUserIds.Of(user),
            Author = user?.Identity?.Name,
        };

        Apply(collector, settings);
        await _collectorStore.CreateAsync(collector, cancellationToken);

        return (collector, []);
    }

    /// <summary>
    /// Saves the settings of an invitation list.
    /// </summary>
    /// <param name="collector">The invitation list.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The problems; empty when the settings were saved.</returns>
    public async Task<IReadOnlyList<SurveyFieldError>> SaveSettingsAsync(SurveyCollector collector, SurveyInvitationListSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collector);

        var errors = Validate(settings);

        if (errors.Count > 0)
        {
            return errors;
        }

        Apply(collector, settings);
        collector.ModifiedUtc = _clock.UtcNow;
        await _collectorStore.UpdateAsync(collector, cancellationToken);

        return [];
    }

    /// <summary>
    /// Adds people to an invitation list, and sends their invitations when asked. Any user name, audience, cohort or
    /// address that can't be invited stops the whole invite, so nobody is invited by half. Addresses that opted out are
    /// skipped and marked opted out when their invitations go out.
    /// </summary>
    /// <param name="user">The user who invites.</param>
    /// <param name="survey">The survey.</param>
    /// <param name="collector">The invitation list.</param>
    /// <param name="request">Who to invite.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What the invite did.</returns>
    public async Task<SurveyInviteOutcome> InviteAsync(ClaimsPrincipal user, Survey survey, SurveyCollector collector, SurveyInviteRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(survey);
        ArgumentNullException.ThrowIfNull(collector);
        ArgumentNullException.ThrowIfNull(request);

        var errors = new List<SurveyFieldError>();
        var requests = new List<SurveyInvitationRequest>();
        var userIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var userName in (request.UserNames ?? []).Where(name => !string.IsNullOrWhiteSpace(name)).Select(name => name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var invitee = await _userManager.FindByNameAsync(userName);

            if (invitee is null)
            {
                errors.Add(new SurveyFieldError(nameof(request.UserNames), S["No user has the user name {0}.", userName]));

                continue;
            }

            var userId = await _userManager.GetUserIdAsync(invitee);

            if (userIds.Add(userId))
            {
                requests.Add(new SurveyInvitationRequest { UserId = userId, DisplayName = userName });
            }
        }

        // Inviting an audience or a cohort opens its members (the invitation list names them), so only one the person
        // may list anyway can be invited: the survey's own audiences, or any with Manage user audiences; a cohort with
        // Manage cohorts.
        var audienceName = string.IsNullOrWhiteSpace(request.Audience) ? null : request.Audience.Trim();

        if (audienceName is not null && !await CanInviteAudienceAsync(user, survey, audienceName))
        {
            errors.Add(new SurveyFieldError(nameof(request.Audience), S["You cannot invite this audience."]));
        }
        else if (audienceName is not null && _audiences.FirstOrDefault() is { } audiences)
        {
            var (_, members) = await audiences.GetMembersAsync(audienceName, 0, MaxRecipients, cancellationToken);

            foreach (var userId in members.Where(userIds.Add))
            {
                requests.Add(new SurveyInvitationRequest { UserId = userId });
            }
        }

        var cohortId = string.IsNullOrWhiteSpace(request.CohortId) ? null : request.CohortId.Trim();

        if (cohortId is not null && !await CanInviteCohortsAsync(user))
        {
            errors.Add(new SurveyFieldError(nameof(request.CohortId), S["You cannot invite this cohort."]));
        }
        else if (cohortId is not null && _cohorts.FirstOrDefault() is { } cohorts)
        {
            var (_, members) = await cohorts.PageMembersAsync(cohortId, 0, MaxRecipients, cancellationToken);

            foreach (var member in members.Where(member => userIds.Add(member.UserId)))
            {
                requests.Add(new SurveyInvitationRequest { UserId = member.UserId });
            }
        }

        foreach (var line in (request.Emails ?? []).Where(line => !string.IsNullOrWhiteSpace(line)).Select(line => line.Trim()))
        {
            var parts = line.Split(',', 2, StringSplitOptions.TrimEntries);
            var email = parts.Length == 2 ? parts[1] : parts[0];
            var name = parts.Length == 2 ? parts[0] : null;

            if (!IsEmail(email))
            {
                errors.Add(new SurveyFieldError(nameof(request.Emails), S["{0} is not an e-mail address.", email]));

                continue;
            }

            requests.Add(new SurveyInvitationRequest { Email = email, DisplayName = name });
        }

        // E-mail invitations sent with no e-mail service would only wait; the administrator is told instead.
        if (request.SendNow && requests.Any(item => item.UserId is null) && _senders.LastOrDefault() is not { CanSendEmail: true })
        {
            errors.Add(new SurveyFieldError(nameof(request.Emails), S["E-mail isn't set up on this site, so e-mail invitations can't be sent. Turn on the Email feature, or don't send the invitations now and only create them."]));
        }

        if (errors.Count == 0 && requests.Count == 0)
        {
            errors.Add(new SurveyFieldError(string.Empty, S["Choose who to invite."]));
        }

        var outcome = new SurveyInviteOutcome
        {
            Errors = errors,
            Requested = requests.Count,
            Truncated = requests.Count > MaxRecipients,
            SendNow = request.SendNow,
        };

        if (errors.Count > 0)
        {
            return outcome;
        }

        try
        {
            // One send for the whole batch: the invitations are created, then sent under one batch of the daily e-mail
            // limit, which waits for its lock at most once and holds what it can't send for the hourly reminder task.
            outcome.Results = await _invitations.InviteManyAsync(survey.ItemId, collector.ItemId, requests.Take(MaxRecipients).ToList(), request.SendNow, cancellationToken);
        }
        catch (SurveyAnonymitySecretUnreadableException)
        {
            outcome.SecretUnreadable = true;
        }

        return outcome;
    }

    /// <summary>
    /// Gets whether the user may invite the members of a user audience to a survey, by the rule of the participation
    /// report: the survey's own audiences, or any audience with Manage user audiences.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="survey">The survey.</param>
    /// <param name="audienceName">The audience's name.</param>
    /// <returns><see langword="true"/> when allowed.</returns>
    public async Task<bool> CanInviteAudienceAsync(ClaimsPrincipal user, Survey survey, string audienceName)
        => SurveyAudiences.Own(survey).Contains(audienceName) || await CanListEveryAudienceAsync(user);

    /// <summary>
    /// Gets whether the user may list the members of every user audience: Manage user audiences.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when allowed.</returns>
    public async Task<bool> CanListEveryAudienceAsync(ClaimsPrincipal user)
        => user is not null && await _authorizationService.AuthorizeAsync(user, UserPermissions.ManageUserAudiences);

    /// <summary>
    /// Gets whether the user may invite the members of cohorts: Manage cohorts.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when allowed.</returns>
    public async Task<bool> CanInviteCohortsAsync(ClaimsPrincipal user)
        => user is not null && await _authorizationService.AuthorizeAsync(user, UserPermissions.ManageCohorts);

    /// <summary>
    /// Splits the user names a person typed: separated by commas, semicolons or lines, each once.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The user names.</returns>
    public static IList<string> SplitUserNames(string value)
        => (value ?? string.Empty).Split([',', ';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>
    /// Splits the e-mail addresses a person typed: one per line or separated by semicolons, each <c>address</c> or
    /// <c>name, address</c>.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The lines.</returns>
    public static IList<string> SplitEmails(string value)
        => (value ?? string.Empty).Split(['\r', '\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static void Apply(SurveyCollector collector, SurveyInvitationListSettings settings)
    {
        collector.Name = settings.Name?.Trim();
        collector.Put(new SurveyInvitationSettings
        {
            Subject = string.IsNullOrWhiteSpace(settings.Subject) ? null : settings.Subject.Trim(),
            Message = string.IsNullOrWhiteSpace(settings.Message) ? null : settings.Message,
            ExpiresAfterDays = settings.ExpiresAfterDays is > 0 ? settings.ExpiresAfterDays : null,
            ReminderCount = Math.Clamp(settings.ReminderCount, 0, 10),
            ReminderEveryDays = Math.Clamp(settings.ReminderEveryDays, 1, 90),
        });
    }

    private static bool IsEmail(string value)
        => !string.IsNullOrWhiteSpace(value) && value.Length <= 254 && System.Net.Mail.MailAddress.TryCreate(value, out var address) && address.Address == value;
}
