using System.Globalization;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;

/// <summary>
/// A person's payment authorizations in a personal data request, found by the user or e-mail address that signs and by
/// the user who pays.
/// </summary>
/// <remarks>
/// An erasure keeps an authorization that was granted, because it proves that the charges were allowed, and adds a warning
/// that says how many were kept. One that was never granted proves nothing: one that still waits is withdrawn with its
/// signature request, the names and addresses of the person are removed, and its signature request and timeline, which
/// repeat them, are deleted. Everything is left to the caller to save, like the changes of the other contributors: a save
/// here would make the session forget what the caller read, such as the customer who is erased, and its next save would add
/// a second document and leave the first with the name.
/// </remarks>
internal sealed class PaymentAuthorizationPersonalDataContributor : IPersonalDataContributor
{
    private readonly PaymentAuthorizationStore _store;
    private readonly PaymentAuthorizationRetention _retention;
    private readonly ISignatureRequestService _signatures;
    private readonly SignatureRequestStore _requests;
    private readonly IServiceProvider _services;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public PaymentAuthorizationPersonalDataContributor(
        PaymentAuthorizationStore store,
        PaymentAuthorizationRetention retention,
        ISignatureRequestService signatures,
        SignatureRequestStore requests,
        IServiceProvider services,
        IClock clock,
        IStringLocalizer<PaymentAuthorizationPersonalDataContributor> stringLocalizer)
    {
        _store = store;
        _retention = retention;
        _signatures = signatures;
        _requests = requests;
        _services = services;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the order: before the signature requests and their timeline are erased, because the request says who was asked.
    /// </summary>
    public int Order => -20;

    /// <inheritdoc/>
    public async Task ExportAsync(PersonalDataExportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var authorization in await _store.ListForPersonAsync(context.Subject.Emails, context.Subject.UserIds, context.Subject.Parties, cancellationToken))
        {
            var record = context.Add(PaymentAuthorizationsConstants.RecordKind, authorization.ItemId, authorization.TextTitle, authorization.CreatedUtc);
            record.Fields[nameof(PaymentAuthorization.Status)] = authorization.Status.ToString();
            record.Fields[nameof(PaymentAuthorization.PayerName)] = authorization.PayerName;
            record.Fields[nameof(PaymentAuthorization.SignerName)] = authorization.SignerName;
            record.Fields[nameof(PaymentAuthorization.SignerEmail)] = IsSigner(authorization, context.Subject) ? authorization.SignerEmail : null;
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

        // Each is read again by its id when its turn comes, so what is saved is always the document as it is now.
        var ids = (await _store.ListForPersonAsync(context.Subject.Emails, context.Subject.UserIds, context.Subject.Parties, cancellationToken))
            .Select(found => found.ItemId)
            .ToArray();

        foreach (var id in ids)
        {
            var authorization = await _store.FindFreshAsync(id, cancellationToken);

            if (authorization is null)
            {
                continue;
            }

            if (authorization.GrantedUtc is not null || !await WithdrawAsync(authorization, cancellationToken))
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

    // Closes one that waits, with its link. Returns false when it was signed and is about to be granted: that is evidence too.
    private async Task<bool> WithdrawAsync(PaymentAuthorization authorization, CancellationToken cancellationToken)
    {
        if (authorization.Status != PaymentAuthorizationStatus.Pending)
        {
            return true;
        }

        var request = string.IsNullOrEmpty(authorization.SignatureRequestId)
            ? null
            : await _requests.FindFreshAsync(authorization.SignatureRequestId, cancellationToken);

        if (request?.Status == SignatureRequestStatus.Signed)
        {
            return false;
        }

        var now = DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc);
        var reason = S["The signer's or the payer's personal data was erased."].Value;

        if (request?.Status == SignatureRequestStatus.Pending)
        {
            // Saved with a version check before it is deleted, so when someone signs it at this moment the erasure fails as a
            // whole and nothing is lost.
            request.Status = SignatureRequestStatus.Revoked;
            request.ClosedUtc = now;
            request.RevokeReason = reason;
            await _requests.UpdateAsync(request, cancellationToken);
        }

        authorization.Status = PaymentAuthorizationStatus.Cancelled;
        authorization.EndedUtc = now;
        authorization.EndReason = reason;
        authorization.RetainUntilUtc = await _retention.GetRetainUntilUtcAsync(now);

        return true;
    }

    private static bool IsPayer(PaymentAuthorization authorization, PersonalDataSubject subject)
        => subject.IsParty(authorization.Payer)
            || (string.Equals(authorization.Payer.Kind, PartyKinds.User, StringComparison.OrdinalIgnoreCase) && subject.IsUser(authorization.Payer.Id));

    // Someone who pays and signs under one name is one person, also when the request doesn't know the address they signed with.
    private static bool IsSigner(PaymentAuthorization authorization, PersonalDataSubject subject)
        => subject.IsUser(authorization.SignerUserId)
            || subject.IsEmail(authorization.SignerEmail)
            || (IsPayer(authorization, subject) && HasOneName(authorization));

    private static bool HasOneName(PaymentAuthorization authorization)
        => !string.IsNullOrWhiteSpace(authorization.SignerName)
            && string.Equals(authorization.PayerName?.Trim(), authorization.SignerName.Trim(), StringComparison.OrdinalIgnoreCase);

    private async Task EraseAsync(PaymentAuthorization authorization, PersonalDataAnonymizeContext context, CancellationToken cancellationToken)
    {
        // The signer and the payer can be two people, or a person and a company: only this person's data goes.
        PersonalDataSubject signer = null;
        var isPayer = IsPayer(authorization, context.Subject);

        if (IsSigner(authorization, context.Subject))
        {
            // The request may know the person by their e-mail address alone, while the record holds their name. It is only
            // used to scrub, which looks at addresses and names, so the payer's id stands in once an earlier
            // erasure removed both.
            var hasNoAddress = string.IsNullOrWhiteSpace(authorization.SignerUserId) && string.IsNullOrWhiteSpace(authorization.SignerEmail);
            signer = new PersonalDataSubject(hasNoAddress ? authorization.Payer.Id : authorization.SignerUserId, authorization.SignerEmail);
            signer.AddName(authorization.SignerName);

            // A contact, a customer or a dependent is a person too, and one who signs for themself has the same name twice.
            isPayer = isPayer || HasOneName(authorization);
            authorization.SignerName = context.ReplaceName(authorization.SignerName);
            authorization.SignerEmail = null;
            authorization.SignerUserId = null;
        }

        authorization.PayerName = isPayer ? context.ReplaceName(authorization.PayerName) : context.Scrub(authorization.PayerName);
        authorization.MethodLabel = null;
        authorization.Last4 = null;
        authorization.Text = null;
        authorization.EndReason = Scrub(authorization.EndReason);

        if (authorization.Scope is { } scope)
        {
            scope.SourceName = Scrub(scope.SourceName);
            scope.SourceDescription = Scrub(scope.SourceDescription);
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

        string Scrub(string text)
            => context.Scrub(signer is null ? text : signer.Scrub(text, context.ReplacementText));
    }
}
