using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Agreements.Invoicing.AI;

/// <summary>
/// What previewing and billing agreements share: which agreements a call is about, and the token that ties what is billed
/// to what was shown.
/// </summary>
internal static class AgreementBillingDue
{
    /// <summary>
    /// How many agreements one call shows or bills at most.
    /// </summary>
    public const int MaxAgreements = 50;

    private const string Purpose = "agreement-billing";

    /// <summary>
    /// Works out what agreements come to until a day: those with something to invoice first, then those with something to
    /// say, such as what is skipped.
    /// </summary>
    /// <param name="services">The services of the tool call.</param>
    /// <param name="agreementId">The only agreement asked for, or <see langword="null"/> for all.</param>
    /// <param name="through">The last day to look at.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>The agreements of the call, and how many were left out of it.</returns>
    public static async Task<(IReadOnlyList<AgreementBillingPreview> Agreements, int Left)> ListAsync(IServiceProvider services, string agreementId, DateOnly through, CancellationToken cancellationToken)
    {
        var forecaster = services.GetRequiredService<IAgreementBillingForecaster>();

        if (agreementId is not null)
        {
            return await forecaster.PreviewAsync(agreementId, through, cancellationToken) is { } asked ? ([asked], 0) : ([], 0);
        }

        var found = new List<AgreementBillingPreview>();

        foreach (var id in await services.GetRequiredService<IAgreementBillingService>().ListOpenAsync(cancellationToken))
        {
            if (await forecaster.PreviewAsync(id, through, cancellationToken) is { } preview &&
                preview.Invoices.Count + preview.Problems.Count + preview.Skipped.Count + preview.Credits.Count + preview.Voided.Count > 0)
            {
                found.Add(preview);
            }
        }

        return ([.. found.OrderBy(preview => preview.Invoices.Count == 0).Take(MaxAgreements)], Math.Max(0, found.Count - MaxAgreements));
    }

    /// <summary>
    /// Gives a token for invoices that were shown to the user.
    /// </summary>
    /// <param name="services">The services of the tool call.</param>
    /// <param name="due">The agreements with something due today.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>The token and when it expires, or nothing when the site can't keep tokens now.</returns>
    public static Task<(string Token, string ExpiresAt)> IssueTokenAsync(IServiceProvider services, IReadOnlyList<AgreementBillingPreview> due, CancellationToken cancellationToken)
        => AIActionPreviews.IssueAsync(services, Purpose, AIActionPreviews.Fingerprint(due), cancellationToken);

    /// <summary>
    /// Uses up the token, when what is due is still what was shown.
    /// </summary>
    /// <param name="services">The services of the tool call.</param>
    /// <param name="token">The token.</param>
    /// <param name="due">The agreements with something due today, as worked out now.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>Why nothing is billed, or <see langword="null"/>.</returns>
    public static Task<string> TakeTokenAsync(IServiceProvider services, string token, IReadOnlyList<AgreementBillingPreview> due, CancellationToken cancellationToken)
        => AIActionPreviews.TakeAsync(services, Purpose, token, AIActionPreviews.Fingerprint(due), "Nothing was billed", PreviewAgreementBillingTool.TheName, cancellationToken);
}
