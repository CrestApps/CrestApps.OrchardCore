using System.Globalization;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PersonalData;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;

/// <summary>
/// A person's payment authorizations in a personal data request, found by the user or e-mail address that signs and by
/// the user who pays.
/// </summary>
/// <remarks>
/// An erasure keeps an authorization that was granted, because it proves that the charges were allowed, and adds a warning
/// that says how many were kept. One that was never granted proves nothing: its names and address are removed, and one
/// that still waits is cancelled.
/// </remarks>
internal sealed class PaymentAuthorizationPersonalDataContributor : IPersonalDataContributor
{
    private readonly PaymentAuthorizationStore _store;
    private readonly PaymentAuthorizationRetention _retention;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public PaymentAuthorizationPersonalDataContributor(
        PaymentAuthorizationStore store,
        PaymentAuthorizationRetention retention,
        IClock clock,
        IStringLocalizer<PaymentAuthorizationPersonalDataContributor> stringLocalizer)
    {
        _store = store;
        _retention = retention;
        _clock = clock;
        S = stringLocalizer;
    }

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

        foreach (var authorization in await _store.ListForPersonAsync(context.Subject.Emails, context.Subject.UserIds, cancellationToken))
        {
            if (authorization.GrantedUtc is not null)
            {
                kept++;

                continue;
            }

            if (authorization.Status == PaymentAuthorizationStatus.Pending)
            {
                authorization.Status = PaymentAuthorizationStatus.Cancelled;
                authorization.EndedUtc = DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc);
                authorization.RetainUntilUtc = await _retention.GetRetainUntilUtcAsync(authorization.EndedUtc.Value);
                authorization.EndReason = S["The signer's personal data was erased."].Value;
            }

            authorization.SignerName = context.ReplaceName(authorization.SignerName);
            authorization.PayerName = context.ReplaceName(authorization.PayerName);
            authorization.SignerEmail = null;
            authorization.SignerUserId = null;
            authorization.MethodLabel = null;
            authorization.Last4 = null;
            authorization.Text = null;
            authorization.EndReason = context.Scrub(authorization.EndReason);

            await _store.UpdateAsync(authorization, cancellationToken);
            context.Result.Count(PaymentAuthorizationsConstants.RecordKind);
        }

        if (kept > 0)
        {
            context.Result.Warnings.Add(S["{0} granted payment authorizations were kept with their evidence, because they prove that charges were allowed. Check whether the business still has to keep them, and revoke those that are still active if the person asks.", kept].Value);
        }
    }
}
