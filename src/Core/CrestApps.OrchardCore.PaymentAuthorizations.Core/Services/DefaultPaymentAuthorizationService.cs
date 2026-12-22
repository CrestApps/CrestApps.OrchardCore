using CrestApps.Core;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.FollowUps;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.SensitiveData;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Entities;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;

/// <summary>
/// The default <see cref="IPaymentAuthorizationService"/>. Everything that changes an authorization or counts a charge
/// runs one at a time per payer under a distributed lock, on a fresh copy, and commits before the lock is released. A
/// reservation also writes the authorization with a version check, so two servers that share no distributed lock still
/// can't both use the last charge of a period. The observers are told once the change is saved.
/// </summary>
public sealed class DefaultPaymentAuthorizationService : IPaymentAuthorizationService
{
    private const int MaxNameLength = 255;
    private const int MaxReasonLength = 500;
    private const int MaxLabelLength = 200;
    private const int MaxChargesPerPeriod = 1_000;
    private const int DefaultOneTimeDays = 90;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(2);

    private readonly PaymentAuthorizationStore _store;
    private readonly PaymentAuthorizationUseStore _uses;
    private readonly PaymentAuthorizationRetention _retention;
    private readonly PaymentAuthorizationRailOptions _rails;
    private readonly IPaymentAuthorizationTextService _texts;
    private readonly ISignatureRequestService _signatures;
    private readonly IPartyDirectory _parties;
    private readonly IRecordDirectory _records;
    private readonly PaymentAuthorizationDescriptions _descriptions;
    private readonly ILeasedWorkQueue<PaymentAuthorizationWork> _queue;
    private readonly LeasedWorkRunner<PaymentAuthorizationWork> _runner;
    private readonly IServiceProvider _services;
    private readonly IDistributedLock _distributedLock;
    private readonly ISession _session;
    private readonly SiteCalendar _calendar;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultPaymentAuthorizationService"/> class.
    /// </summary>
    public DefaultPaymentAuthorizationService(
        PaymentAuthorizationStore store,
        PaymentAuthorizationUseStore uses,
        PaymentAuthorizationRetention retention,
        IOptions<PaymentAuthorizationRailOptions> rails,
        IPaymentAuthorizationTextService texts,
        ISignatureRequestService signatures,
        IPartyDirectory parties,
        IRecordDirectory records,
        PaymentAuthorizationDescriptions descriptions,
        ILeasedWorkQueue<PaymentAuthorizationWork> queue,
        LeasedWorkRunner<PaymentAuthorizationWork> runner,
        IServiceProvider services,
        IDistributedLock distributedLock,
        ISession session,
        SiteCalendar calendar,
        IClock clock,
        ILogger<DefaultPaymentAuthorizationService> logger,
        IStringLocalizer<DefaultPaymentAuthorizationService> stringLocalizer)
    {
        _store = store;
        _uses = uses;
        _retention = retention;
        _rails = rails.Value;
        _texts = texts;
        _signatures = signatures;
        _parties = parties;
        _records = records;
        _descriptions = descriptions;
        _queue = queue;
        _runner = runner;
        _services = services;
        _distributedLock = distributedLock;
        _session = session;
        _calendar = calendar;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<PaymentAuthorizationResult> RequestAsync(PaymentAuthorizationCreate request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var result = new PaymentAuthorizationResult();
        var today = await _calendar.GetTodayAsync();
        var authorization = Create(request, today, result);

        if (!result.Succeeded)
        {
            return result;
        }

        authorization.PayerName = PlainText.OneLine(request.PayerName) ?? PlainText.OneLine(await _parties.GetNameAsync(request.Payer, cancellationToken));

        if (authorization.PayerName is null)
        {
            return result.Fail(S["The payer was not found."]);
        }

        // Part of the text that is signed. It comes from the payer's record, which staff can't always change, so a number in
        // it is masked instead of refused.
        authorization.PayerName = Fit(AccountNumberMask.Apply(authorization.PayerName), MaxNameLength);
        request.Initialize?.Invoke(authorization);
        authorization.Scope.SourceName = Fit(PlainText.OneLine(await GetSourceNameAsync(authorization.Scope, cancellationToken)), MaxNameLength);

        if (await _texts.RenderAsync(authorization) is not { } text)
        {
            return result.Fail(S["The authorization text could not be written. Check the text of this payment method in the settings."]);
        }

        authorization.TextTitle = text.Title;
        authorization.Text = text.Text;
        authorization.TextVersion = text.Version;
        authorization.TextSha256 = AssentHashing.Sha256(text.Text);

        await _store.CreateAsync(authorization, cancellationToken);

        SignatureRequestResult signature;

        try
        {
            // Saves this session, so the authorization and its signature request are kept together or not at all.
            signature = await _signatures.CreateAsync(new SignatureRequestCreate
            {
                Owner = new RecordRef(PaymentAuthorizationsConstants.RecordKind, authorization.ItemId),
                DocumentTitle = authorization.TextTitle,
                DocumentVersion = authorization.TextVersion,
                DocumentText = authorization.Text,
                DocumentIsHtml = false,
                Signer = new SignatureSigner
                {
                    Name = authorization.SignerName,
                    Email = authorization.SignerEmail,
                    UserId = authorization.SignerUserId,
                    Party = authorization.Payer,
                },
                Message = AccountNumberMask.Apply(Clean(request.Message)),
                RequestedByUserId = authorization.RequestedByUserId,
                RequestedByName = Clean(request.RequestedByName),
                SendEmail = request.SendEmail,
                Initialize = created => created.ItemId = authorization.SignatureRequestId,
            }, cancellationToken);
        }
        catch
        {
            _store.Forget(authorization);

            throw;
        }

        if (!signature.Succeeded)
        {
            _store.Forget(authorization);

            foreach (var error in signature.Errors)
            {
                result.Fail(error);
            }

            return result;
        }

        result.Authorization = authorization;
        result.SignUrl = signature.SignUrl;
        result.EmailSent = signature.EmailSent;
        result.Changed = true;

        return result;
    }

    /// <inheritdoc/>
    public async Task<bool> RecordLinkShownAsync(string authorizationId, string userId, CancellationToken cancellationToken = default)
    {
        if (await FindAsync(authorizationId, cancellationToken) is not { } found)
        {
            return false;
        }

        var (locker, locked) = await LockAsync(found.Payer);

        if (!locked)
        {
            throw Busy(found.ItemId);
        }

        await using (locker)
        {
            if (await _store.FindFreshAsync(found.ItemId, cancellationToken) is not { } authorization)
            {
                return false;
            }

            authorization.LinkViews ??= [];
            authorization.LinkViews.Add(new PaymentAuthorizationLinkView
            {
                UserId = Clean(userId),
                ShownUtc = Now(),
            });

            await SaveAsync(authorization);

            return true;
        }
    }

    /// <inheritdoc/>
    public Task<PaymentAuthorizationResult> RecordAsync(SignatureRequest signed, CancellationToken cancellationToken = default)
        => RecordAnswerAsync(signed, (authorization, request, result) =>
        {
            if (request.Status != SignatureRequestStatus.Signed || request.Evidence is not { } evidence)
            {
                result.Fail(S["The document was not signed."]);

                return Task.FromResult<PaymentAuthorizationEvent?>(null);
            }

            // The payer signed the text hashed in the evidence. It must be the text this authorization keeps.
            if (!AssentHashing.Matches(authorization.Text, authorization.TextSha256)
                || !AssentHashing.Matches(authorization.Text, request.DocumentSha256)
                || !AssentHashing.Matches(authorization.Text, evidence.DocumentSha256))
            {
                _logger.LogError("The text of the payment authorization '{AuthorizationId}' isn't the text that was signed; it was not granted.", authorization.ItemId.SanitizeLogValue());
                result.Fail(S["The text that was signed isn't the text of this authorization."]);

                return Task.FromResult<PaymentAuthorizationEvent?>(null);
            }

            authorization.Status = PaymentAuthorizationStatus.Active;
            authorization.GrantedUtc = evidence.SignedUtc;

            // Typed by the signer. One that holds a number is left to the evidence: the name they were asked as stays here.
            if (PlainText.OneLine(evidence.SignerName) is { } signerName && !PaymentMethodDetails.HasLongNumber(signerName))
            {
                authorization.SignerName = Fit(signerName, MaxNameLength);
            }

            return Task.FromResult<PaymentAuthorizationEvent?>(PaymentAuthorizationEvent.Granted);
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<PaymentAuthorizationResult> RecordNotSignedAsync(SignatureRequest closed, CancellationToken cancellationToken = default)
        => RecordAnswerAsync(closed, async (authorization, request, result) =>
        {
            if (request.Status is not (SignatureRequestStatus.Declined or SignatureRequestStatus.Revoked))
            {
                result.Fail(S["The document still waits for an answer."]);

                return null;
            }

            authorization.RevokedByPayer = request.Status == SignatureRequestStatus.Declined;
            authorization.RevokedByUserId = request.RevokedByUserId;

            await EndAsync(authorization, PaymentAuthorizationStatus.Cancelled, request.DeclineReason ?? request.RevokeReason);

            // Nobody relied on it, so there is nobody to tell.
            return null;
        }, cancellationToken);

    /// <inheritdoc/>
    public async Task<PaymentAuthorizationResult> RevokeAsync(PaymentAuthorizationRevoke revoke, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(revoke);

        var result = new PaymentAuthorizationResult();
        var found = await FindAsync(revoke.AuthorizationId, cancellationToken);

        if (found is null)
        {
            return result.Fail(S["The payment authorization was not found."]);
        }

        var reason = Fit(AccountNumberMask.Apply(Clean(revoke.Reason)), MaxReasonLength);
        var requestClosed = false;

        if (found.Status == PaymentAuthorizationStatus.Pending)
        {
            // The signature request decides: once it is closed nobody can sign, and one that was signed a moment ago is an
            // authorization to revoke, not to withdraw.
            (requestClosed, var error) = await CloseSignatureRequestAsync(found, Clean(revoke.UserId), reason, cancellationToken);

            if (error is not null)
            {
                result.Authorization = found;

                return result.Fail(error);
            }
        }

        IReadOnlyList<string> work = [];
        var (locker, locked) = await LockAsync(found.Payer);

        if (!locked)
        {
            return result.Fail(S["The payment authorization is being changed. Try again in a moment."]);
        }

        PaymentAuthorization authorization;

        await using (locker)
        {
            authorization = await _store.FindFreshAsync(found.ItemId, cancellationToken);
            result.Authorization = authorization;

            if (authorization is null)
            {
                return result.Fail(S["The payment authorization was not found."]);
            }

            // The observer of the signature request this call closed may have written it down already, without knowing who
            // asked.
            var withdrawn = authorization.Status == PaymentAuthorizationStatus.Pending
                || (requestClosed && authorization.Status == PaymentAuthorizationStatus.Cancelled);

            if (!withdrawn && authorization.Status != PaymentAuthorizationStatus.Active)
            {
                return result;
            }

            authorization.RevokedByUserId = Clean(revoke.UserId);
            authorization.RevokedByPayer = revoke.ByPayer;

            await EndAsync(authorization, withdrawn ? PaymentAuthorizationStatus.Cancelled : PaymentAuthorizationStatus.Revoked, reason);

            if (!withdrawn)
            {
                work = await AddWorkAsync(authorization, PaymentAuthorizationEvent.Revoked);
            }

            await SaveAsync(authorization);
            result.Changed = true;
        }

        await _runner.RunAsync(work);

        return result;
    }

    /// <inheritdoc/>
    public async Task<PaymentAuthorization> FindAsync(string authorizationId, CancellationToken cancellationToken = default)
        => string.IsNullOrWhiteSpace(authorizationId) ? null : await _store.FindByIdAsync(authorizationId, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PaymentAuthorization>> ListForPayersAsync(IEnumerable<PartyRef> payers, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payers);

        var authorizations = new List<PaymentAuthorization>();

        foreach (var payer in payers.Where(payer => !payer.IsEmpty).Distinct())
        {
            authorizations.AddRange(await _store.ListForPayerAsync(payer, cancellationToken));
        }

        return [.. authorizations.DistinctBy(authorization => authorization.ItemId, StringComparer.Ordinal).OrderByDescending(authorization => authorization.CreatedUtc)];
    }

    /// <inheritdoc/>
    public async Task<PaymentAuthorization> GetActiveForAsync(PaymentAuthorizationQuery charge, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(charge);

        return await FindMatchAsync(charge, await _calendar.GetTodayAsync(), fresh: false, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<PaymentAuthorizationReservation> ReserveAsync(PaymentAuthorizationQuery charge, string chargeKey, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(charge);
        ArgumentException.ThrowIfNullOrWhiteSpace(chargeKey);

        if (chargeKey.Length > PaymentAuthorizationsConstants.MaxChargeKeyLength)
        {
            throw new ArgumentException($"A charge key has at most {PaymentAuthorizationsConstants.MaxChargeKeyLength} characters.", nameof(chargeKey));
        }

        if (!IsKnownCharge(charge))
        {
            return new PaymentAuthorizationReservation();
        }

        var (locker, locked) = await LockAsync(charge.Payer);

        if (!locked)
        {
            return new PaymentAuthorizationReservation { IsBusy = true };
        }

        await using (locker)
        {
            var today = await _calendar.GetTodayAsync();

            if (await _uses.FindByKeyAsync(chargeKey, cancellationToken) is { } earlier)
            {
                // The same charge again: it counted already, but the authorization must still allow it.
                var counted = await _store.FindFreshAsync(earlier.AuthorizationId, cancellationToken);

                if (earlier.Amount != charge.Amount
                    || !string.Equals(earlier.Currency, charge.Currency, StringComparison.OrdinalIgnoreCase)
                    || !PaymentAuthorizationMatcher.Covers(counted, charge, today))
                {
                    return new PaymentAuthorizationReservation();
                }

                if (PaymentAuthorizationMatcher.GetPeriod(counted.Scope, today) is { } current
                    && (earlier.Day < current.From || earlier.Day > current.To))
                {
                    // It is sent in this period, so it takes one of this period's charges and gives the old one back.
                    if (await _uses.CountAsync(counted.ItemId, current.From, current.To, cancellationToken) >= PaymentAuthorizationMatcher.GetMaxCharges(counted.Scope))
                    {
                        return new PaymentAuthorizationReservation { IsLimitReached = true };
                    }

                    earlier.Day = today;
                    await _uses.UpdateAsync(earlier, cancellationToken);
                    counted.UsesVersion++;
                    await SaveAsync(counted);
                }

                return new PaymentAuthorizationReservation { Authorization = counted, Use = earlier };
            }

            var authorization = await FindMatchAsync(charge, today, fresh: true, cancellationToken);

            if (authorization is null)
            {
                return new PaymentAuthorizationReservation();
            }

            var use = new PaymentAuthorizationUse
            {
                AuthorizationId = authorization.ItemId,
                ChargeKey = chargeKey,
                Amount = charge.Amount,
                Currency = charge.Currency,
                Source = charge.Sources?.FirstOrDefault(source => !source.IsEmpty) ?? default,
                Day = today,
                ReservedUtc = Now(),
            };

            await _uses.CreateAsync(use, cancellationToken);
            authorization.UsesVersion++;

            // Committed before the lock is released, so the next charge sees this one counted.
            await SaveAsync(authorization);

            return new PaymentAuthorizationReservation { Authorization = authorization, Use = use };
        }
    }

    /// <inheritdoc/>
    public async Task<bool> ReleaseAsync(string authorizationId, string chargeKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(chargeKey) || await FindAsync(authorizationId, cancellationToken) is not { } found)
        {
            return false;
        }

        var (locker, locked) = await LockAsync(found.Payer);

        if (!locked)
        {
            throw Busy(found.ItemId);
        }

        await using (locker)
        {
            var authorization = await _store.FindFreshAsync(found.ItemId, cancellationToken);
            var use = await _uses.FindByKeyAsync(chargeKey, cancellationToken);

            if (authorization is null || use is null || !string.Equals(use.AuthorizationId, authorization.ItemId, StringComparison.Ordinal))
            {
                return false;
            }

            await _uses.DeleteAsync(use, cancellationToken);
            authorization.UsesVersion++;
            await SaveAsync(authorization);

            return true;
        }
    }

    /// <summary>
    /// Writes down that an active authorization is past its last day.
    /// </summary>
    /// <param name="authorizationId">The authorization.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether it was changed.</returns>
    internal async Task<bool> ExpireAsync(string authorizationId, CancellationToken cancellationToken = default)
    {
        if (await FindAsync(authorizationId, cancellationToken) is not { } found)
        {
            return false;
        }

        IReadOnlyList<string> work;
        var (locker, locked) = await LockAsync(found.Payer);

        if (!locked)
        {
            return false;
        }

        await using (locker)
        {
            var authorization = await _store.FindFreshAsync(found.ItemId, cancellationToken);

            if (authorization?.Status != PaymentAuthorizationStatus.Active
                || authorization.GetStatus(await _calendar.GetTodayAsync()) != PaymentAuthorizationStatus.Expired)
            {
                return false;
            }

            await EndAsync(authorization, PaymentAuthorizationStatus.Expired, reason: null);
            work = await AddWorkAsync(authorization, PaymentAuthorizationEvent.Expired);
            await SaveAsync(authorization);
        }

        await _runner.RunAsync(work);

        return true;
    }

    /// <summary>
    /// Brings an authorization that waits in line with its signature request: records an answer that didn't reach it, and
    /// closes it when the request is gone or expired long ago.
    /// </summary>
    /// <param name="authorizationId">The authorization.</param>
    /// <param name="expiredBeforeUtc">A request that expired before this time is closed.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether it was changed.</returns>
    internal async Task<bool> ReconcileAsync(string authorizationId, DateTime expiredBeforeUtc, CancellationToken cancellationToken = default)
    {
        if (await FindAsync(authorizationId, cancellationToken) is not { Status: PaymentAuthorizationStatus.Pending } authorization)
        {
            return false;
        }

        var request = await _signatures.FindAsync(authorization.SignatureRequestId, cancellationToken);

        switch (request?.Status)
        {
            case SignatureRequestStatus.Signed:
                return (await RecordAsync(request, cancellationToken)).Changed;

            case SignatureRequestStatus.Declined:
            case SignatureRequestStatus.Revoked:
                return (await RecordNotSignedAsync(request, cancellationToken)).Changed;

            case not null when request.ExpiresUtc >= expiredBeforeUtc:
                return false;

            default:
                return (await RevokeAsync(new PaymentAuthorizationRevoke
                {
                    AuthorizationId = authorization.ItemId,
                    Reason = S["It was not signed in time."],
                }, cancellationToken)).Changed;
        }
    }

    private PaymentAuthorization Create(PaymentAuthorizationCreate request, DateOnly today, PaymentAuthorizationResult result)
    {
        var scope = request.Scope ?? new PaymentAuthorizationScope();
        var reference = request.MethodReference?.Trim();
        var label = PlainText.OneLine(request.MethodLabel);
        var last4 = Clean(request.Last4);
        var signerName = PlainText.OneLine(request.SignerName);
        var signerEmail = Clean(request.SignerEmail);
        var signerUserId = Clean(request.SignerUserId);

        if (request.Payer.IsEmpty)
        {
            result.Fail(S["Choose who pays."]);
        }

        if (string.IsNullOrEmpty(request.Rail) || !_rails.Rails.ContainsKey(request.Rail))
        {
            result.Fail(S["Choose how they pay."]);
        }

        // What is refused here may be an account or card number, so no message repeats it.
        if (!PaymentMethodDetails.IsReference(reference))
        {
            result.Fail(S["Enter the reference of a saved payment method. It is never an account or card number."]);
        }

        if (label is null || label.Length > MaxLabelLength)
        {
            result.Fail(S["Enter a name for the payment method, such as the bank and the type of account."]);
        }
        else if (PaymentMethodDetails.HasLongNumber(label))
        {
            result.Fail(S["The name of the payment method must not hold an account or card number."]);
        }

        if (!PaymentMethodDetails.IsLast4(last4))
        {
            result.Fail(S["Enter only the last four digits of the payment method."]);
        }

        if (signerName is null || signerName.Length > MaxNameLength)
        {
            result.Fail(S["Enter the full name of the person who signs."]);
        }
        else if (PaymentMethodDetails.HasLongNumber(signerName))
        {
            result.Fail(S["The name of the person who signs must not hold an account or card number."]);
        }

        if (AccountNumberMask.IsFound(PlainText.OneLine(scope.SourceDescription)))
        {
            result.Fail(S["The description of the payments must not hold an account or card number."]);
        }

        if (signerEmail is null && signerUserId is null)
        {
            result.Fail(S["Enter the e-mail address of the person who signs. Their copy is sent there."]);
        }

        var details = GetBankDebitDetails(request, result);

        ValidateScope(scope, today, result);

        if (!result.Succeeded)
        {
            return null;
        }

        var authorization = new PaymentAuthorization
        {
            ItemId = UniqueId.GenerateId(),
            Payer = request.Payer,
            Rail = request.Rail,
            MethodReference = reference,
            MethodLabel = label,
            Last4 = last4,
            Scope = Copy(scope, today),
            SignatureRequestId = UniqueId.GenerateId(),
            SignerName = signerName,
            SignerEmail = signerEmail,
            SignerUserId = signerUserId,
            Status = PaymentAuthorizationStatus.Pending,
            CreatedUtc = Now(),
            RequestedByUserId = Clean(request.RequestedByUserId),
        };

        if (details is not null)
        {
            authorization.Put(details);
        }

        return authorization;
    }

    private BankDebitAuthorizationDetails GetBankDebitDetails(PaymentAuthorizationCreate request, PaymentAuthorizationResult result)
    {
        if (!string.Equals(request.Rail, PaymentAuthorizationsConstants.Rails.BankDebit, StringComparison.Ordinal))
        {
            return null;
        }

        if (request.HolderType is not { } holder || !Enum.IsDefined(holder))
        {
            result.Fail(S["Say whether a business or a consumer owns the bank account."]);

            return null;
        }

        var code = Clean(request.StandardEntryClass)?.ToUpperInvariant() ?? (holder == BankAccountHolderType.Business ? "CCD" : "WEB");

        if (code.Length != 3 || !code.All(char.IsAsciiLetterUpper))
        {
            result.Fail(S["Enter a standard entry class code of three letters."]);
        }

        return new BankDebitAuthorizationDetails
        {
            HolderType = holder,
            StandardEntryClass = code,
        };
    }

    private void ValidateScope(PaymentAuthorizationScope scope, DateOnly today, PaymentAuthorizationResult result)
    {
        if (!IsCurrency(scope.Currency))
        {
            result.Fail(S["Choose a currency."]);
        }
        else if (scope.MaxAmount != CurrencyScale.Round(scope.MaxAmount, scope.Currency))
        {
            result.Fail(S["The largest amount has more decimals than the currency."]);
        }

        if (scope.MaxAmount <= 0)
        {
            result.Fail(S["Enter the largest amount one payment may take."]);
        }

        if (!Enum.IsDefined(scope.Frequency))
        {
            result.Fail(S["Choose how often a payment is allowed."]);
        }

        if (scope.MaxChargesPerPeriod is < 1 or > MaxChargesPerPeriod)
        {
            result.Fail(S["Enter how many payments one period allows, from 1 to {0}.", MaxChargesPerPeriod]);
        }

        var covered = scope.SourceScope switch
        {
            PaymentAuthorizationSourceScope.Record => !scope.Source.IsEmpty,
            PaymentAuthorizationSourceScope.Kind => !string.IsNullOrWhiteSpace(scope.SourceKind),
            PaymentAuthorizationSourceScope.Any => true,
            _ => false,
        };

        if (!covered)
        {
            result.Fail(S["Choose what the payments are for."]);
        }

        var start = scope.StartDate == default ? today : scope.StartDate;

        if (scope.EndDate < start)
        {
            result.Fail(S["The last day can't be before the first day."]);
        }
        else if (scope.EndDate < today)
        {
            result.Fail(S["The last day is over already."]);
        }
    }

    private static PaymentAuthorizationScope Copy(PaymentAuthorizationScope scope, DateOnly today)
    {
        var start = scope.StartDate == default ? today : scope.StartDate;
        var once = scope.Frequency == PaymentAuthorizationFrequency.Once;

        return new PaymentAuthorizationScope
        {
            SourceScope = scope.SourceScope,
            Source = scope.SourceScope == PaymentAuthorizationSourceScope.Record ? scope.Source : default,
            SourceKind = scope.SourceScope == PaymentAuthorizationSourceScope.Kind ? scope.SourceKind.Trim() : null,
            SourceDescription = Fit(PlainText.OneLine(scope.SourceDescription), MaxNameLength),
            MaxAmount = scope.MaxAmount,
            Currency = scope.Currency.Trim().ToUpperInvariant(),
            Frequency = scope.Frequency,
            MaxChargesPerPeriod = once || scope.Frequency == PaymentAuthorizationFrequency.AsNeeded ? 1 : scope.MaxChargesPerPeriod,
            StartDate = start,

            // One payment that nobody took must not stay open for good.
            EndDate = scope.EndDate ?? (once ? (start < today ? today : start).AddDays(DefaultOneTimeDays) : null),
        };
    }

    private async Task<PaymentAuthorizationResult> RecordAnswerAsync(
        SignatureRequest answered,
        Func<PaymentAuthorization, SignatureRequest, PaymentAuthorizationResult, Task<PaymentAuthorizationEvent?>> change,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(answered);

        var result = new PaymentAuthorizationResult();

        // Read again, so only what the signature request really says counts, not what the caller holds.
        var request = await _signatures.FindAsync(answered.ItemId, cancellationToken);
        var found = request is null || !string.Equals(request.Owner.Kind, PaymentAuthorizationsConstants.RecordKind, StringComparison.Ordinal)
            ? null
            : await FindAsync(request.Owner.Id, cancellationToken);

        if (found is null || !string.Equals(found.SignatureRequestId, request.ItemId, StringComparison.Ordinal))
        {
            return result.Fail(S["The payment authorization was not found."]);
        }

        IReadOnlyList<string> work = [];
        var (locker, locked) = await LockAsync(found.Payer);

        if (!locked)
        {
            throw Busy(found.ItemId);
        }

        await using (locker)
        {
            var authorization = await _store.FindFreshAsync(found.ItemId, cancellationToken);
            result.Authorization = authorization;

            if (authorization is null)
            {
                return result.Fail(S["The payment authorization was not found."]);
            }

            if (authorization.Status != PaymentAuthorizationStatus.Pending)
            {
                // Told twice, or told late: an authorization that was granted, revoked or withdrawn stays as it is.
                return result;
            }

            var changed = await change(authorization, request, result);

            if (!result.Succeeded)
            {
                return result;
            }

            if (changed is { } happened)
            {
                work = await AddWorkAsync(authorization, happened);
            }

            await SaveAsync(authorization);
            result.Changed = true;
        }

        await _runner.RunAsync(work);

        return result;
    }

    private async Task<PaymentAuthorization> FindMatchAsync(PaymentAuthorizationQuery charge, DateOnly today, bool fresh, CancellationToken cancellationToken)
    {
        if (!IsKnownCharge(charge))
        {
            return null;
        }

        var covering = (await _store.ListActiveAsync(charge.Payer, charge.Rail, cancellationToken))
            .Where(authorization => PaymentAuthorizationMatcher.Covers(authorization, charge, today));

        foreach (var candidate in PaymentAuthorizationMatcher.InOrder(covering).ToArray())
        {
            // This session may have read it before the lock was taken.
            var authorization = fresh ? await _store.FindFreshAsync(candidate.ItemId, cancellationToken) : candidate;

            if (!PaymentAuthorizationMatcher.Covers(authorization, charge, today))
            {
                continue;
            }

            if (PaymentAuthorizationMatcher.GetPeriod(authorization.Scope, today) is not { } period
                || await _uses.CountAsync(authorization.ItemId, period.From, period.To, cancellationToken) < PaymentAuthorizationMatcher.GetMaxCharges(authorization.Scope))
            {
                return authorization;
            }
        }

        return null;
    }

    private bool IsKnownCharge(PaymentAuthorizationQuery charge)
        => PaymentAuthorizationMatcher.IsComplete(charge) && _rails.Rails.ContainsKey(charge.Rail);

    private async Task EndAsync(PaymentAuthorization authorization, PaymentAuthorizationStatus status, string reason)
    {
        var now = Now();

        authorization.Status = status;
        authorization.EndedUtc = now;
        authorization.EndReason = Fit(AccountNumberMask.Apply(Clean(reason)), MaxReasonLength);
        authorization.RetainUntilUtc = await _retention.GetRetainUntilUtcAsync(now);
    }

    // What the payer reads must name what the charges are really matched against, so the name comes from the record, never
    // from the caller.
    private async Task<string> GetSourceNameAsync(PaymentAuthorizationScope scope, CancellationToken cancellationToken)
    {
        switch (scope.SourceScope)
        {
            case PaymentAuthorizationSourceScope.Kind:
                return _descriptions.GetKind(_records.GetSource(scope.SourceKind), scope.SourceKind);

            case PaymentAuthorizationSourceScope.Record:
                var kind = _descriptions.GetKind(_records.GetSource(scope.Source.Kind), scope.Source.Kind);
                var title = AccountNumberMask.ApplyToTitle(PlainText.OneLine((await _records.GetSummaryAsync(scope.Source, cancellationToken))?.Title));

                return string.IsNullOrWhiteSpace(title) ? scope.Source.ToString() : S["{0}: {1}", kind, title].Value;

            default:
                return null;
        }
    }

    // Closes the signature request of an authorization that waits. Says whether this call closed it, and what is wrong when
    // it can still be signed.
    private async Task<(bool Closed, LocalizedString Error)> CloseSignatureRequestAsync(PaymentAuthorization authorization, string userId, string reason, CancellationToken cancellationToken)
    {
        try
        {
            var request = await _signatures.FindAsync(authorization.SignatureRequestId, cancellationToken);

            if (request?.Status == SignatureRequestStatus.Pending)
            {
                if ((await _signatures.RevokeAsync(request.ItemId, userId, reason, CancellationToken.None)).Succeeded)
                {
                    return (true, null);
                }

                request = await _signatures.FindAsync(authorization.SignatureRequestId, cancellationToken);
            }

            switch (request?.Status)
            {
                case SignatureRequestStatus.Pending:
                    return (false, S["The request could not be withdrawn, so it can still be signed. Try again in a moment."]);

                case SignatureRequestStatus.Signed:
                    // Signed before it could be withdrawn: the signer was told it worked, so it is granted first.
                    await RecordAsync(request, cancellationToken);

                    return (false, null);

                default:
                    return (false, null);
            }
        }
        catch (Exception exception) when (!exception.IsFatal() && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(exception, "The signature request of the payment authorization '{AuthorizationId}' could not be revoked, so the authorization was not withdrawn.", authorization.ItemId.SanitizeLogValue());

            return (false, S["The request could not be withdrawn, so it can still be signed. Try again in a moment."]);
        }
    }

    private async Task<IReadOnlyList<string>> AddWorkAsync(PaymentAuthorization authorization, PaymentAuthorizationEvent happened)
    {
        var ids = new List<string>();

        // Read when needed: an observer may itself use this service.
        foreach (var observer in _services.GetServices<IPaymentAuthorizationObserver>())
        {
            var work = new PaymentAuthorizationWork
            {
                ItemId = UniqueId.GenerateId(),
                AuthorizationId = authorization.ItemId,
                Event = happened,
                Observer = observer.GetType().FullName,
                CreatedUtc = Now(),
            };

            await _queue.EnqueueAsync(work, CancellationToken.None);
            ids.Add(work.ItemId);
        }

        return ids;
    }

    private async Task SaveAsync(PaymentAuthorization authorization)
    {
        await _store.UpdateAsync(authorization, CancellationToken.None);
        await _session.SaveChangesAsync(CancellationToken.None);
    }

    private Task<(ILocker Locker, bool Locked)> LockAsync(PartyRef payer)
        => _distributedLock.TryAcquireLockAsync($"PaymentAuthorizations:{payer.Kind.ToUpperInvariant()}:{payer.Id}", _lockTimeout, _lockExpiration);

    private DateTime Now()
        => DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc);

    private static InvalidOperationException Busy(string authorizationId)
        => new($"The payment authorization '{authorizationId}' is being changed. Try again.");

    // A runtime without culture data knows no currency by name; there a code of three letters has to do.
    private static bool IsCurrency(string code)
        => CurrencyCodes.All.Count > 0
            ? CurrencyCodes.IsKnown(code)
            : code?.Trim() is { Length: 3 } letters && letters.All(char.IsAsciiLetter);

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string Fit(string value, int length)
        => value?.Length > length ? value[..length] : value;
}
