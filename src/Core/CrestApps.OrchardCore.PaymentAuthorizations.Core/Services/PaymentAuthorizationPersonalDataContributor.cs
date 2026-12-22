using System.Globalization;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;

/// <summary>
/// A person's payment authorizations in a personal data request, found by the user or e-mail address that signs and by
/// the user who pays.
/// </summary>
/// <remarks>
/// An erasure keeps an authorization that was granted, because it proves that the charges were allowed, and adds a warning
/// that says how many were kept. One that was never granted proves nothing: one that still waits is withdrawn with its
/// signature request, the names and addresses of the person are removed, and its signature request and timeline, which
/// repeat them, are deleted.
/// </remarks>
internal sealed class PaymentAuthorizationPersonalDataContributor : IPersonalDataContributor
{
    private readonly PaymentAuthorizationStore _store;
    private readonly IPaymentAuthorizationService _authorizations;
    private readonly ISignatureRequestService _signatures;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    public PaymentAuthorizationPersonalDataContributor(
        PaymentAuthorizationStore store,
        IPaymentAuthorizationService authorizations,
        ISignatureRequestService signatures,
        IServiceProvider services,
        IStringLocalizer<PaymentAuthorizationPersonalDataContributor> stringLocalizer)
    {
        _store = store;
        _authorizations = authorizations;
        _signatures = signatures;
        _services = services;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the order: before the signature requests and their timeline are erased, because withdrawing an authorization
    /// closes its request and writes on the timeline.
    /// </summary>
    public int Order => -20;

    /// <inheritdoc/>
    public async Task ExportAsync(PersonalDataExportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var authorization in await _store.ListForPersonAsync(context.Subject.Emails, context.Subject.UserIds, cancellationToken))
        {
            var record = context.Add(PaymentAuthorizationsConstants.RecordKind, authorization.ItemId, authorization.TextTitle, authorization.CreatedUtc);
            record.Fields[nameof(PaymentAuthorization.Status)] = authorization.Status.ToString();
            record.Fields[nameof(PaymentAuthorization.PayerName)] = authorization.PayerName;
            record.Fields[nameof(PaymentAuthorization.SignerName)] = authorization.SignerName;
            record.Fields[nameof(PaymentAuthorization.SignerEmail)] = authorization.SignerEmail;
            record.Fields[nameof(PaymentAuthorization.Rail)] = authorization.Rail;
            record.Fields[nameof(PaymentAuthorization.MethodLabel)] = authorization.MethodLabel;
            record.Fields[nameof(PaymentAuthorization.Last4)] = authorization.Last4;
            record.Fields[nameof(PaymentAuthorization.Text)] = authorization.Text;
            record.Fields[nameof(PaymentAuthorization.GrantedUtc)] = authorization.GrantedUtc?.ToString("O", CultureInfo.InvariantCulture);
            record.Fields[nameof(PaymentAuthorization.EndedUtc)] = authorization.EndedUtc?.ToString("O", CultureInfo.InvariantCulture);
            record.Fields[nameof(PaymentAuthorization.EndReason)] = authorization.EndReason;
        }
    }

    /// <inheritdoc/>
    public async Task AnonymizeAsync(PersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var kept = 0;

        foreach (var found in await _store.ListForPersonAsync(context.Subject.Emails, context.Subject.UserIds, cancellationToken))
        {
            var authorization = found;

            if (authorization.Status == PaymentAuthorizationStatus.Pending)
            {
                // The link must stop working before the request no longer says who it is for.
                var withdrawn = await _authorizations.RevokeAsync(new PaymentAuthorizationRevoke
                {
                    AuthorizationId = authorization.ItemId,
                    Reason = S["The signer's or the payer's personal data was erased."].Value,
                }, cancellationToken);

                if (!withdrawn.Succeeded)
                {
                    context.Result.Warnings.Add(S["The payment authorization {0} waits for a signature and could not be withdrawn, so it still names the person. Erase again in a moment.", authorization.ItemId].Value);

                    continue;
                }

                authorization = await _store.FindFreshAsync(authorization.ItemId, cancellationToken);
            }

            if (authorization is null)
            {
                continue;
            }

            if (authorization.GrantedUtc is not null)
            {
                kept++;

                continue;
            }

            await EraseAsync(authorization, context, cancellationToken);
            context.Result.Count(PaymentAuthorizationsConstants.RecordKind);
        }

        if (kept > 0)
        {
            context.Result.Warnings.Add(S["{0} granted payment authorizations were kept with their evidence, because they prove that charges were allowed. Check whether the business still has to keep them, and revoke those that are still active if the person asks.", kept].Value);
        }
    }

    private async Task EraseAsync(PaymentAuthorization authorization, PersonalDataAnonymizeContext context, CancellationToken cancellationToken)
    {
        // The signer and the payer can be two people, or a person and a company: only this person's data goes.
        if (context.Subject.IsUser(authorization.SignerUserId) || context.Subject.IsEmail(authorization.SignerEmail))
        {
            authorization.SignerName = context.ReplaceName(authorization.SignerName);
            authorization.SignerEmail = null;
            authorization.SignerUserId = null;
        }

        if (string.Equals(authorization.Payer.Kind, PartyKinds.User, StringComparison.OrdinalIgnoreCase) && context.Subject.IsUser(authorization.Payer.Id))
        {
            authorization.PayerName = context.ReplaceName(authorization.PayerName);
        }

        authorization.MethodLabel = null;
        authorization.Last4 = null;
        authorization.Text = null;
        authorization.EndReason = context.Scrub(authorization.EndReason);

        if (authorization.Scope is { } scope)
        {
            scope.SourceName = context.Scrub(scope.SourceName);
            scope.SourceDescription = context.Scrub(scope.SourceDescription);
        }

        await _store.UpdateAsync(authorization, cancellationToken);

        // Both hold the names again, also where the person paid and someone else was asked to sign, which nothing else finds.
        // A request that was signed is evidence even though nothing was granted, so it stays with Signatures.
        if (!string.IsNullOrEmpty(authorization.SignatureRequestId)
            && await _signatures.FindAsync(authorization.SignatureRequestId, cancellationToken) is { Status: not SignatureRequestStatus.Signed })
        {
            await _signatures.DeleteAsync(authorization.SignatureRequestId, cancellationToken);
        }

        if (_services.GetService<ITimelineService>() is { } timeline)
        {
            await timeline.DeleteAllAsync(new RecordRef(PaymentAuthorizationsConstants.RecordKind, authorization.ItemId), cancellationToken);
        }
    }
}
