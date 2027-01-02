using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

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
    /// <returns>
    /// The agreements of the call, how many were left out of it, and how many of those have something to invoice.
    /// </returns>
    public static async Task<(IReadOnlyList<AgreementBillingPreview> Agreements, int Left, int LeftToInvoice)> ListAsync(IServiceProvider services, string agreementId, DateOnly through, CancellationToken cancellationToken)
    {
        if (agreementId is not null)
        {
            return await PreviewAsync(services, agreementId, through, cancellationToken) is { } asked ? ([asked], 0, 0) : ([], 0, 0);
        }

        var found = new List<AgreementBillingPreview>();

        foreach (var id in await services.GetRequiredService<IAgreementBillingService>().ListOpenAsync(cancellationToken))
        {
            if (await PreviewAsync(services, id, through, cancellationToken) is { } preview &&
                (HasToInvoice(preview) || preview.Problems.Count + preview.Skipped.Count + preview.Credits.Count + preview.Voided.Count > 0))
            {
                found.Add(preview);
            }
        }

        List<AgreementBillingPreview> ordered = [.. found.OrderBy(preview => !HasToInvoice(preview))];

        return ([.. ordered.Take(MaxAgreements)], Math.Max(0, ordered.Count - MaxAgreements), ordered.Skip(MaxAgreements).Count(HasToInvoice));
    }

    /// <summary>
    /// Whether billing an agreement makes or issues an invoice.
    /// </summary>
    /// <param name="preview">What the agreement comes to.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool HasToInvoice(AgreementBillingPreview preview)
        => preview.Invoices.Count + preview.Drafts.Count > 0;

    // One agreement that can't be worked out is said, and doesn't keep the others from being shown and billed.
    private static async Task<AgreementBillingPreview> PreviewAsync(IServiceProvider services, string agreementId, DateOnly through, CancellationToken cancellationToken)
    {
        try
        {
            return await services.GetRequiredService<IAgreementBillingForecaster>().PreviewAsync(agreementId, through, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(AgreementBillingDue)).LogError(exception, "What the agreement '{AgreementId}' comes to couldn't be worked out.", agreementId.SanitizeLogValue());

            if (await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, cancellationToken) is not { } agreement)
            {
                return null;
            }

            var preview = new AgreementBillingPreview
            {
                AgreementId = agreement.ItemId,
                Number = agreement.Number,
                Name = agreement.Name,
                Status = agreement.Status,
                BillTo = AgreementInvoiceBuilder.PayerOf(agreement),
            };
            preview.Problems.Add("What it comes to couldn't be worked out because of an error, so it isn't billed from here. The reason is in the site's log.");

            return preview;
        }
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
