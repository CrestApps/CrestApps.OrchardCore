using System.Globalization;
using System.Security.Claims;
using System.Text;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Credentials.Core.OpenBadges;
using CrestApps.OrchardCore.Learning.Credentials.Core.Services;
using CrestApps.OrchardCore.Learning.Credentials.Models;
using CrestApps.OrchardCore.Learning.Credentials.ViewModels;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Credentials.Services;

/// <summary>
/// What the Credential awards pages decide, for the pages and the credential AI tools alike: the list filter, the text of
/// a refusal, and which award the review of an enrollment may revoke.
/// </summary>
public sealed class CredentialAwardsAdmin
{
    private readonly ICredentialAwardService _awards;
    private readonly LearnerUserLookup _userLookup;
    private readonly IAuthorizationService _authorizationService;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CredentialAwardsAdmin"/> class.
    /// </summary>
    public CredentialAwardsAdmin(
        ICredentialAwardService awards,
        LearnerUserLookup userLookup,
        IAuthorizationService authorizationService,
        ILocalClock localClock,
        IStringLocalizer<CredentialAwardsAdmin> stringLocalizer)
    {
        _awards = awards;
        _userLookup = userLookup;
        _authorizationService = authorizationService;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Makes the filter of the awards list from the list's options: the definition, the status (active, expired or
    /// revoked), the days of issue in the user's time zone (yyyy-MM-dd), and the recipient's user name.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <returns>The filter, and whether nothing can match (a user name no user has).</returns>
    public async Task<(CredentialAwardAdminFilter Filter, bool NothingMatches)> CreateFilterAsync(CredentialAwardListOptions options)
    {
        options ??= new CredentialAwardListOptions();

        var filter = new CredentialAwardAdminFilter
        {
            DefinitionId = Clean(options.Definition),
            Status = options.Status switch
            {
                "active" => CredentialAwardStatus.Active,
                "expired" => CredentialAwardStatus.Expired,
                "revoked" => CredentialAwardStatus.Revoked,
                _ => null,
            },
            IssuedFromUtc = await LocalDayToUtcAsync(options.From, 0),
            IssuedToUtc = await LocalDayToUtcAsync(options.To, 1),
        };

        var search = Clean(options.Search);

        if (search is null)
        {
            return (filter, false);
        }

        filter.RecipientUserId = await _userLookup.FindUserIdAsync(search);

        return (filter, filter.RecipientUserId is null);
    }

    /// <summary>
    /// Gets the text of an award or revocation refusal.
    /// </summary>
    /// <param name="errorCode">The error code.</param>
    /// <returns>The text.</returns>
    public LocalizedString Refusal(string errorCode)
        => errorCode switch
        {
            CredentialAwardErrors.DefinitionNotFound => S["The credential is not published."],
            CredentialAwardErrors.RecipientNotFound => S["The person is not a user of the site."],
            CredentialAwardErrors.RecipientHasNoAddress => S["The person has no identity the credential can name them by."],
            CredentialAwardErrors.InvalidRecipientIdentity => S["The person's identity has a type Open Badges does not know, so the credential cannot name them."],
            CredentialAwardErrors.NoIssuerAddress => S["The site's address is unknown. Set the base URL in the site's settings."],
            CredentialAwardErrors.Busy => S["Another credential is being awarded. Try again."],
            CredentialAwardErrors.AlreadyRevoked => S["The credential is already revoked."],
            CredentialAwardErrors.ReasonRequired => S["Say why the credential is revoked."],
            CredentialAwardErrors.AwardNotFound => S["The award was not found."],
            _ => S["The request was refused ({0}).", errorCode],
        };

    /// <summary>
    /// Finds the award the review of an enrollment may revoke: the enrollment needs review, the person manages it, and
    /// the award was given for completing the course in this enrollment.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="enrollment">The enrollment under review.</param>
    /// <param name="awardId">The award.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The award, or <see langword="null"/> when this review may not revoke it.</returns>
    public async Task<CredentialAward> FindReviewAwardAsync(ClaimsPrincipal user, Enrollment enrollment, string awardId, CancellationToken cancellationToken = default)
    {
        if (enrollment is null || !enrollment.NeedsReview || string.IsNullOrEmpty(awardId) || !await _authorizationService.AuthorizeAsync(user, LearningPermissions.ManageEnrollments, enrollment))
        {
            return null;
        }

        var award = await _awards.FindByIdAsync(awardId, cancellationToken);

        return award is null || award.RuleKind != CredentialsConstants.RuleKinds.CourseCompleted || award.SourceId != enrollment.ItemId
            ? null
            : award;
    }

    /// <summary>
    /// Revokes an award from the review of an enrollment, with a reason that names the enrollment.
    /// </summary>
    /// <param name="enrollment">The enrollment under review.</param>
    /// <param name="award">The award <see cref="FindReviewAwardAsync"/> found.</param>
    /// <param name="actor">The user id of who revokes it.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The result.</returns>
    public Task<CredentialAwardResult> RevokeFromReviewAsync(Enrollment enrollment, CredentialAward award, string actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(award);

        return _awards.RevokeAsync(award.ItemId, actor, S["Revoked after the review of enrollment {0}.", enrollment.Number ?? enrollment.ItemId], cancellationToken);
    }

    private async Task<DateTime?> LocalDayToUtcAsync(string day, int addDays)
    {
        if (!DateTime.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return null;
        }

        return await _localClock.ToUtcLenientAsync(DateTime.SpecifyKind(date.AddDays(addDays), DateTimeKind.Unspecified));
    }

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// Builds the public verification page of a credential: what it says, whether it is valid, and the recipient's name only
/// when they chose to show it. The page and the <c>verifyCredential</c> AI tool show the same.
/// </summary>
public sealed class CredentialVerificationPage
{
    private readonly ICredentialAwardService _awards;
    private readonly CredentialVerifier _verifier;
    private readonly CredentialRecipientResolver _recipients;
    private readonly CredentialIssuerContext _issuerContext;

    /// <summary>
    /// Initializes a new instance of the <see cref="CredentialVerificationPage"/> class.
    /// </summary>
    public CredentialVerificationPage(
        ICredentialAwardService awards,
        CredentialVerifier verifier,
        CredentialRecipientResolver recipients,
        CredentialIssuerContext issuerContext)
    {
        _awards = awards;
        _verifier = verifier;
        _recipients = recipients;
        _issuerContext = issuerContext;
    }

    /// <summary>
    /// Builds the page of the credential with a public id.
    /// </summary>
    /// <param name="publicId">The public id the verification link carries.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The page, and whether a credential has the id.</returns>
    public async Task<(CredentialVerificationViewModel Model, bool Found)> BuildAsync(string publicId, CancellationToken cancellationToken = default)
    {
        var award = string.IsNullOrWhiteSpace(publicId) ? null : await _awards.FindByPublicIdAsync(publicId.Trim(), cancellationToken);
        var result = await _verifier.VerifyAsync(award, cancellationToken);
        var model = new CredentialVerificationViewModel { Outcome = result.Outcome };

        if (award is null)
        {
            return (model, false);
        }

        var issued = string.IsNullOrEmpty(award.Credential) ? null : JsonNode.Parse(award.Credential);
        var issuer = await _issuerContext.GetAsync();

        model.SignatureValid = result.SignatureValid;
        model.Erased = result.Erased;
        model.AchievementName = award.Achievement?.Name;
        model.AchievementDescription = award.Achievement?.Description;
        model.Criteria = award.Achievement?.Criteria;
        model.ImageUrl = award.Achievement?.ImageUrl;
        model.AchievementType = award.Achievement?.AchievementType;
        model.IssuerName = issued?["issuer"]?["name"]?.GetValue<string>() ?? issuer?.Name;
        model.IssuedUtc = DateTime.SpecifyKind(award.IssuedUtc, DateTimeKind.Utc);
        model.ValidUntilUtc = result.ValidUntilUtc ?? (award.ExpiresUtc is { } expires ? DateTime.SpecifyKind(expires, DateTimeKind.Utc) : null);
        model.RevokedUtc = result.Revoked && award.RevokedUtc is { } revoked ? DateTime.SpecifyKind(revoked, DateTimeKind.Utc) : null;
        model.RecipientName = award.ShowName && !result.Erased ? await _recipients.GetDisplayNameAsync(award.RecipientUserId) : null;

        if (!result.Erased && issuer is not null)
        {
            model.CredentialUrl = CredentialUrls.Credential(issuer.BaseUrl, award.PublicId);
            model.JwtUrl = CredentialUrls.CredentialJwt(issuer.BaseUrl, award.PublicId);
            model.KeySetUrl = CredentialUrls.KeySet(issuer.BaseUrl);
        }

        return (model, true);
    }
}

/// <summary>
/// The signed-in learner's own credentials, for My credentials and the learner's AI tools: their awards with status and
/// share link, and one of their own awards. Another person's award is never returned.
/// </summary>
public sealed class LearnerCredentials
{
    private readonly ICredentialAwardService _awards;
    private readonly CredentialIssuerContext _issuerContext;
    private readonly IAuthorizationService _authorizationService;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="LearnerCredentials"/> class.
    /// </summary>
    public LearnerCredentials(
        ICredentialAwardService awards,
        CredentialIssuerContext issuerContext,
        IAuthorizationService authorizationService,
        IClock clock)
    {
        _awards = awards;
        _issuerContext = issuerContext;
        _authorizationService = authorizationService;
        _clock = clock;
    }

    /// <summary>
    /// Builds the learner's list of credentials.
    /// </summary>
    /// <param name="userId">The learner.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The model of My credentials.</returns>
    public async Task<MyCredentialsViewModel> BuildAsync(string userId, CancellationToken cancellationToken = default)
    {
        var issuer = await _issuerContext.GetAsync();
        var model = new MyCredentialsViewModel();

        if (string.IsNullOrEmpty(userId))
        {
            return model;
        }

        foreach (var award in await _awards.ListForUserAsync(userId, cancellationToken))
        {
            model.Entries.Add(new MyCredentialEntry
            {
                Award = award,
                Status = award.GetStatus(_clock.UtcNow),
                ShareUrl = issuer is null ? null : CredentialUrls.Verify(issuer.BaseUrl, award.PublicId),
            });
        }

        return model;
    }

    /// <summary>
    /// Finds one of the learner's own awards: they need Access learning and the award must name them.
    /// </summary>
    /// <param name="user">The learner.</param>
    /// <param name="awardId">The award.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The award, or <see langword="null"/>.</returns>
    public async Task<CredentialAward> FindOwnAsync(ClaimsPrincipal user, string awardId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(awardId) || !await _authorizationService.AuthorizeAsync(user, LearningPermissions.AccessLearning))
        {
            return null;
        }

        var award = await _awards.FindByIdAsync(awardId, cancellationToken);
        var userId = user?.FindFirstValue(ClaimTypes.NameIdentifier);

        return award is not null && !string.IsNullOrEmpty(userId) && string.Equals(award.RecipientUserId, userId, StringComparison.Ordinal)
            ? award
            : null;
    }

    /// <summary>
    /// Makes a file name for a credential download from its name.
    /// </summary>
    /// <param name="name">The credential's name.</param>
    /// <returns>The file name, without an extension.</returns>
    public static string FileName(string name)
    {
        var builder = new StringBuilder();

        foreach (var character in name ?? string.Empty)
        {
            builder.Append(char.IsLetterOrDigit(character) ? char.ToLowerInvariant(character) : '-');
        }

        var result = builder.ToString().Trim('-');

        return string.IsNullOrEmpty(result) ? "credential" : result;
    }
}
