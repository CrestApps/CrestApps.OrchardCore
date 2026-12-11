using System.Security.Claims;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Surveys.Core.Scoring;

/// <summary>
/// Grants and revokes the accommodations of a survey as the accommodations pages do: a user by user name or a user
/// audience, times entered in the user's time zone, a reason, and an audit entry when one is revoked. The admin pages and
/// the AI tools both use it.
/// </summary>
public sealed class SurveyOverrideEditor
{
    private readonly ISurveyOverrideService _overrides;
    private readonly SurveyOverrideStore _store;
    private readonly ISurveyAuditTrail _auditTrail;
    private readonly UserManager<IUser> _userManager;
    private readonly IEnumerable<IUserAudienceService> _audiences;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyOverrideEditor"/> class.
    /// </summary>
    /// <param name="overrides">The accommodation service.</param>
    /// <param name="store">The accommodation store.</param>
    /// <param name="auditTrail">The audit trail.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="audiences">The user audience service, when the Audiences feature is on.</param>
    /// <param name="localClock">The local clock, which turns the times people enter into UTC.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public SurveyOverrideEditor(
        ISurveyOverrideService overrides,
        SurveyOverrideStore store,
        ISurveyAuditTrail auditTrail,
        UserManager<IUser> userManager,
        IEnumerable<IUserAudienceService> audiences,
        ILocalClock localClock,
        IStringLocalizer<SurveyOverrideEditor> stringLocalizer)
    {
        _overrides = overrides;
        _store = store;
        _auditTrail = auditTrail;
        _userManager = userManager;
        _audiences = audiences;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Checks an accommodation before it is granted.
    /// </summary>
    /// <param name="grant">The accommodation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The problems; empty when it can be granted.</returns>
    public async Task<IReadOnlyList<SurveyFieldError>> ValidateAsync(SurveyOverrideGrant grant, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(grant);

        var (errors, _, _, _) = await ParseAsync(grant, cancellationToken);

        return errors;
    }

    /// <summary>
    /// Grants an accommodation on a survey.
    /// </summary>
    /// <param name="actor">The user who grants it.</param>
    /// <param name="survey">The survey.</param>
    /// <param name="grant">The accommodation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The accommodation granted, or the problems that stopped it. A problem with an empty field means the
    /// accommodation could not be saved.</returns>
    public async Task<(SurveyOverride Override, IReadOnlyList<SurveyFieldError> Errors)> GrantAsync(ClaimsPrincipal actor, Survey survey, SurveyOverrideGrant grant, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(survey);
        ArgumentNullException.ThrowIfNull(grant);

        var (errors, userId, opensUtc, closesUtc) = await ParseAsync(grant, cancellationToken);

        if (errors.Count > 0)
        {
            return (null, errors);
        }

        var accommodation = new SurveyOverride
        {
            SurveyId = survey.ItemId,
            UserId = userId,
            AudienceId = userId is null ? grant.AudienceId?.Trim() : null,
            Context = !string.IsNullOrWhiteSpace(grant.ContextKind) && !string.IsNullOrWhiteSpace(grant.ContextId)
                ? new RecordRef(grant.ContextKind.Trim(), grant.ContextId.Trim())
                : null,
            ExtraMinutes = grant.ExtraMinutes,
            ExtraAttempts = grant.ExtraAttempts,
            OpensUtc = opensUtc,
            ClosesUtc = closesUtc,
            Reason = grant.Reason,
            Actor = SurveyUserIds.Of(actor),
        };

        if (await _overrides.GrantAsync(accommodation, cancellationToken) != SurveyErrorCode.None)
        {
            return (null, [new SurveyFieldError(string.Empty, S["The accommodation could not be granted."])]);
        }

        return (accommodation, []);
    }

    /// <summary>
    /// Revokes an accommodation of a survey and records who revoked it.
    /// </summary>
    /// <param name="actor">The user who revokes it.</param>
    /// <param name="survey">The survey.</param>
    /// <param name="overrideId">The accommodation's id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The accommodation revoked, or <see langword="null"/> when the survey has no such accommodation.</returns>
    public async Task<SurveyOverride> RevokeAsync(ClaimsPrincipal actor, Survey survey, string overrideId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(survey);

        var existing = string.IsNullOrEmpty(overrideId) ? null : await _store.FindByIdAsync(overrideId, cancellationToken);

        if (existing is null || !string.Equals(existing.SurveyId, survey.ItemId, StringComparison.Ordinal))
        {
            return null;
        }

        if (!await _overrides.RevokeAsync(overrideId, cancellationToken))
        {
            return null;
        }

        await _auditTrail.RecordAsync(SurveyAuditEvents.OverrideRevoked, new SurveyAuditEntry
        {
            ActorId = SurveyUserIds.Of(actor),
            SurveyId = survey.ItemId,
            SurveyName = survey.Name,
            Reason = existing.Reason,
        }, cancellationToken);

        return existing;
    }

    private async Task<(List<SurveyFieldError> Errors, string UserId, DateTime? OpensUtc, DateTime? ClosesUtc)> ParseAsync(SurveyOverrideGrant grant, CancellationToken cancellationToken)
    {
        var errors = new List<SurveyFieldError>();
        string userId = null;

        if (!string.IsNullOrWhiteSpace(grant.UserName))
        {
            var user = await _userManager.FindByNameAsync(grant.UserName.Trim());

            if (user is null)
            {
                errors.Add(new SurveyFieldError(nameof(grant.UserName), S["No user has this user name."]));
            }
            else
            {
                userId = await _userManager.GetUserIdAsync(user);
            }
        }
        else if (string.IsNullOrWhiteSpace(grant.AudienceId))
        {
            errors.Add(new SurveyFieldError(nameof(grant.UserName), S["Enter a user name or pick an audience."]));
        }
        else if (_audiences.FirstOrDefault() is { } audiences
            && !(await audiences.ListAsync(cancellationToken)).Any(audience => string.Equals(audience.Name, grant.AudienceId.Trim(), StringComparison.Ordinal)))
        {
            // The page offers only the audiences that exist; a name typed elsewhere must name one of them.
            errors.Add(new SurveyFieldError(nameof(grant.AudienceId), S["There is no user audience {0}.", grant.AudienceId.Trim()]));
        }

        if (string.IsNullOrWhiteSpace(grant.Reason))
        {
            errors.Add(new SurveyFieldError(nameof(grant.Reason), S["Say why the accommodation is granted."]));
        }

        if (grant.ExtraMinutes < 0 || grant.ExtraAttempts < 0)
        {
            errors.Add(new SurveyFieldError(nameof(grant.ExtraMinutes), S["Extra minutes and attempts cannot be negative."]));
        }

        DateTime? opensUtc = grant.Opens is { } opens ? await _localClock.ToUtcLenientAsync(DateTime.SpecifyKind(opens, DateTimeKind.Unspecified)) : null;
        DateTime? closesUtc = grant.Closes is { } closes ? await _localClock.ToUtcLenientAsync(DateTime.SpecifyKind(closes, DateTimeKind.Unspecified)) : null;

        if (opensUtc is not null && closesUtc is not null && closesUtc <= opensUtc)
        {
            errors.Add(new SurveyFieldError(nameof(grant.Closes), S["The closing time must be after the opening time."]));
        }

        return (errors, userId, opensUtc, closesUtc);
    }
}
