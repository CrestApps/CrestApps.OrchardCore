using System.Globalization;
using CrestApps.OrchardCore.Customers.PersonalData;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Exports the estimates made out to a person, with how they accepted or signed them, and on erasure scrubs their
/// contact details, the name they signed with, the hash of the address they signed from and the address they accepted
/// from.
/// </summary>
/// <remarks>
/// A person's estimates are those made out to them as a user, to their customer record or to them as a guest; one made
/// out to a business account is the business's record and is left alone, as with invoices. Erasure keeps the number,
/// amounts, dates, when it was signed and the hash of the signed document, which show the business that the estimate
/// was accepted, and says so on the result.
/// </remarks>
public sealed class EstimatePersonalDataContributor : ICommercePersonalDataContributor
{
    /// <summary>
    /// The kind of an exported or anonymized estimate.
    /// </summary>
    public const string EstimateRecordKind = "Estimate";

    private const int PageSize = 100;
    private const int MaxDocuments = 10_000;

    private readonly IEstimateStore _estimates;
    private readonly IPartyMembershipService _membership;

    internal readonly IStringLocalizer S;

    public EstimatePersonalDataContributor(
        IEstimateStore estimates,
        IPartyMembershipService membership,
        IStringLocalizer<EstimatePersonalDataContributor> stringLocalizer)
    {
        _estimates = estimates;
        _membership = membership;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public bool TakesPartInRetentionExpiry => false;

    /// <inheritdoc/>
    public async Task IdentifyAsync(CommercePersonalDataSubject subject, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subject);

        foreach (var estimate in await FindAsync(subject, cancellationToken))
        {
            subject.AddName(estimate.BillTo?.Contact?.Name);
            subject.AddName(estimate.Signature?.Name);
            subject.AddName(estimate.Acceptance?.Name);
            subject.AddEmail(estimate.BillTo?.Contact?.Email);
        }
    }

    /// <inheritdoc/>
    public async Task ExportAsync(CommercePersonalDataExportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var estimate in await FindAsync(context.Subject, cancellationToken))
        {
            var contact = estimate.BillTo?.Contact;

            context.Export.Records.Add(new CommercePersonalDataRecord
            {
                Kind = EstimateRecordKind,
                Id = estimate.ItemId,
                CreatedUtc = estimate.CreatedUtc,
                Values =
                {
                    [nameof(Estimate.Number)] = estimate.Number,
                    [nameof(Estimate.Status)] = estimate.Status.ToString(),
                    [nameof(Estimate.Currency)] = estimate.Currency,
                    ["Total"] = (estimate.Totals?.Total ?? 0m).ToString(CultureInfo.InvariantCulture),
                    ["BillToName"] = contact?.Name,
                    ["BillToEmail"] = contact?.Email,
                    ["BillToPhone"] = contact?.Phone.ToString() is { Length: > 0 } phone ? phone : null,
                    ["BillToAddress"] = contact?.Address?.ToString(),
                    ["SignatureName"] = estimate.Signature?.Name,
                    ["SignedUtc"] = estimate.Signature?.SignedUtc.ToString("O", CultureInfo.InvariantCulture),
                    ["SignatureIpHash"] = estimate.Signature?.IpHash,
                    ["AcceptanceName"] = estimate.Acceptance?.Name,
                    ["AcceptedUtc"] = estimate.Acceptance?.AcceptedUtc.ToString("O", CultureInfo.InvariantCulture),
                    ["AcceptanceIpAddress"] = estimate.Acceptance?.IpAddress,
                    [nameof(Estimate.DeclineReason)] = estimate.DeclineReason,
                },
            });
        }
    }

    /// <inheritdoc/>
    public async Task AnonymizeAsync(CommercePersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var keptAcceptance = false;

        foreach (var estimate in await FindAsync(context.Subject, cancellationToken))
        {
            Anonymize(estimate, context);
            await _estimates.UpdateAsync(estimate, cancellationToken);
            context.Result.Count(EstimateRecordKind);
            keptAcceptance |= estimate.Signature is not null || estimate.Acceptance is not null;
        }

        if (keptAcceptance)
        {
            context.Result.Warnings.Add(S["The numbers, amounts and dates of the person's accepted estimates, when they were signed and the hash of the signed document were kept: they show the business that the estimate was accepted."].Value);
        }
    }

    /// <summary>
    /// Removes the person's details from one estimate: its bill-to, notes and history, the signature's name and address
    /// hash, and the acceptance's name and address.
    /// </summary>
    internal static void Anonymize(Estimate estimate, CommercePersonalDataAnonymizeContext context)
    {
        InvoicingPersonalDataContributor.Anonymize(estimate, context);

        if (estimate.Signature is { } signature)
        {
            signature.Name = context.ReplaceName(signature.Name);
            signature.IpHash = null;
            signature.UserId = null;
        }

        if (estimate.Acceptance is { } acceptance)
        {
            acceptance.Name = context.ReplaceName(acceptance.Name);
            acceptance.IpAddress = null;
            acceptance.UserId = null;
        }

        estimate.DeclineReason = context.Scrub(estimate.DeclineReason);
    }

    private async Task<IReadOnlyList<Estimate>> FindAsync(CommercePersonalDataSubject subject, CancellationToken cancellationToken)
    {
        var parties = await InvoicingPersonalDataContributor.PersonalPartiesAsync(subject, _membership, cancellationToken);

        if (parties.Count == 0)
        {
            return [];
        }

        var found = new Dictionary<string, Estimate>(StringComparer.Ordinal);
        var query = new EstimateQuery { BillTo = [.. parties] };

        for (var page = 1; (page - 1) * PageSize < MaxDocuments; page++)
        {
            var result = await _estimates.PageAsync(page, PageSize, query, cancellationToken);
            var entries = result.Entries?.ToArray() ?? [];

            foreach (var estimate in entries)
            {
                found.TryAdd(estimate.ItemId, estimate);
            }

            if (entries.Length < PageSize)
            {
                break;
            }
        }

        return [.. found.Values.OrderBy(estimate => estimate.CreatedUtc)];
    }
}
