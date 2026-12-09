using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Models;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// The tokens <see cref="PreviewSurveyPublishTool"/> issues and <see cref="PublishSurveyTool"/> takes
/// (<see cref="AIActionPreviewTokens"/>): bound to the tenant, the caller and the survey's draft as it was previewed, so a
/// draft or a published version that changed after the preview is refused.
/// </summary>
internal static class SurveyPublishTokens
{
    /// <summary>
    /// The purpose of the tokens.
    /// </summary>
    public const string Purpose = "surveys-publish-preview";

    /// <summary>
    /// Writes the fingerprint of publishing a survey: its id, the stamp of its draft and its published version.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <returns>The fingerprint.</returns>
    public static string Fingerprint(Survey survey)
        => string.Join('|', "survey-publish", survey.ItemId, survey.DraftModifiedUtc?.Ticks.ToString(CultureInfo.InvariantCulture) ?? string.Empty, survey.PublishedVersionId ?? string.Empty);

    /// <summary>
    /// Issues a token for publishing a survey as previewed.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="user">The caller.</param>
    /// <param name="survey">The survey.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The token and when it expires, or <see langword="null"/> when the site can't keep tokens.</returns>
    public static async Task<(string Token, DateTime ExpiresUtc)?> IssueAsync(IServiceProvider services, ClaimsPrincipal user, Survey survey, CancellationToken cancellationToken)
    {
        if (services.GetService<IDistributedCache>() is not { } cache)
        {
            return null;
        }

        return await AIActionPreviewTokens.IssueAsync(cache, Purpose, Scope(services, user), Fingerprint(survey), services.GetRequiredService<IClock>().UtcNow, cancellationToken);
    }

    /// <summary>
    /// Takes a token for publishing a survey: it must have been issued to the caller for the survey as it is now.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="user">The caller.</param>
    /// <param name="survey">The survey.</param>
    /// <param name="token">The token given.</param>
    /// <param name="refused">How a refusal starts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="null"/> when the token was taken, or the sentence that says why not.</returns>
    public static async Task<string> TakeAsync(IServiceProvider services, ClaimsPrincipal user, Survey survey, string token, string refused, CancellationToken cancellationToken)
    {
        var preview = SurveysAIConstants.Tools.PreviewSurveyPublish;

        if (string.IsNullOrWhiteSpace(token))
        {
            return $"{refused}: call {preview} first, show its result to the user, and pass the previewToken it returns once they agree. A token works once and expires 10 minutes after the preview.";
        }

        if (services.GetService<IDistributedCache>() is not { } cache || services.GetService<IDistributedLock>() is not { } locks)
        {
            return $"{refused}: the site can't check preview tokens right now. Publish on the survey's Publish page.";
        }

        var taken = await AIActionPreviewTokens.TakeAsync(cache, locks, Purpose, Scope(services, user), token, Fingerprint(survey), services.GetRequiredService<IClock>().UtcNow, cancellationToken);

        return taken switch
        {
            AIActionPreviewTokenResult.Taken => null,
            AIActionPreviewTokenResult.Mismatch => $"{refused}: the draft or the published version changed since the preview, or the token is for another survey. Call {preview} again, show the result to the user, and use the new token.",
            AIActionPreviewTokenResult.Expired => $"{refused}: the previewToken expired. Call {preview} again, show the result to the user, and use the new token.",
            AIActionPreviewTokenResult.Busy => $"{refused}: another call is using the same previewToken at this moment.",
            _ => $"{refused}: the previewToken is not one {preview} issued to you, or it was already used or has expired. Call {preview} again, show the result to the user, and use the new token.",
        };
    }

    private static string Scope(IServiceProvider services, ClaimsPrincipal user)
        => $"{services.GetService<ShellSettings>()?.Name}|ai-tool:surveys-publish|{SurveyUserIds.Of(user)}";
}
