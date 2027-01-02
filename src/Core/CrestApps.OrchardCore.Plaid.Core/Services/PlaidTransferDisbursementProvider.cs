using CrestApps.Core;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.DirectDeposit;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Plaid.Models;
using CrestApps.OrchardCore.SensitiveData;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Plaid.Services;

/// <summary>
/// Sends a batch of ACH disbursements through Plaid Transfer instead of a bank file: each disbursement is authorized and
/// created as one Plaid credit transfer, from the Plaid Ledger to the payee's account. The transfer id is kept as the
/// disbursement's trace number, so the events Plaid reports later (settled, returned, failed) find it.
/// </summary>
/// <remarks>
/// A payee account is sent to through the Plaid item that holds it: the one kept from Plaid Link, or one Plaid Transfer
/// made from the account's numbers (<c>/transfer/migrate_account</c>) when <see cref="PlaidTransferSettings.SendToAccountsEnteredByNumber"/>
/// is on. Every authorization uses the disbursement id as its idempotency key and every transfer its authorization,
/// so a batch released again after a failure never pays anyone twice.
/// </remarks>
internal sealed class PlaidTransferDisbursementProvider : IDisbursementProvider
{
    // Account-level refusals fail one disbursement; anything else before the first transfer leaves the batch unsent.
    private static readonly HashSet<string> _accountErrorTypes = new(StringComparer.Ordinal) { "ITEM_ERROR", "TRANSFER_ERROR" };

    private readonly PlaidClient _client;
    private readonly IPlaidCredentialsProvider _credentialsProvider;
    private readonly IPlaidItemStore _items;
    private readonly ISensitiveValueProtector _protector;
    private readonly IBankAccountManager _bankAccounts;
    private readonly IBankAccountService _bankAccountService;
    private readonly IEnumerable<IAchOriginatorProfileService> _originators;
    private readonly ISiteService _siteService;
    private readonly IBankingCalendar _calendar;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlaidTransferDisbursementProvider"/> class.
    /// </summary>
    /// <param name="client">The Plaid client.</param>
    /// <param name="credentialsProvider">The tenant's Plaid credentials.</param>
    /// <param name="items">The kept Plaid items.</param>
    /// <param name="protector">The protector of access tokens.</param>
    /// <param name="bankAccounts">The bank accounts.</param>
    /// <param name="bankAccountService">The bank account rules, which read account numbers.</param>
    /// <param name="originators">Finds the ACH originator of an account; empty when ACH Origination is off.</param>
    /// <param name="siteService">The site settings.</param>
    /// <param name="calendar">The days banks are open.</param>
    /// <param name="localClock">The site's clock.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PlaidTransferDisbursementProvider(
        PlaidClient client,
        IPlaidCredentialsProvider credentialsProvider,
        IPlaidItemStore items,
        ISensitiveValueProtector protector,
        IBankAccountManager bankAccounts,
        IBankAccountService bankAccountService,
        IEnumerable<IAchOriginatorProfileService> originators,
        ISiteService siteService,
        IBankingCalendar calendar,
        ILocalClock localClock,
        IClock clock,
        IStringLocalizer<PlaidTransferDisbursementProvider> stringLocalizer)
    {
        _client = client;
        _credentialsProvider = credentialsProvider;
        _items = items;
        _protector = protector;
        _bankAccounts = bankAccounts;
        _bankAccountService = bankAccountService;
        _originators = originators;
        _siteService = siteService;
        _calendar = calendar;
        _localClock = localClock;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name => PlaidConstants.TransferProviderName;

    /// <inheritdoc />
    public LocalizedString DisplayName => S["Plaid Transfer (ACH)"];

    /// <inheritdoc />
    public string Method => DisbursementsConstants.Methods.Ach;

    /// <inheritdoc />
    public Task<bool> CanSendFromAsync(BankAccount account, CancellationToken cancellationToken = default)
        => Task.FromResult(string.Equals(account?.Currency, "USD", StringComparison.OrdinalIgnoreCase));

    /// <inheritdoc />
    public Task<DateOnly> GetNextArrivalDateAsync(string bankAccountId, DateOnly day, CancellationToken cancellationToken = default)
        => Task.FromResult(_calendar.NextBusinessDay(day));

    /// <inheritdoc />
    public async Task<DisbursementSubmitResult> SubmitAsync(DisbursementBatch batch, IReadOnlyList<Disbursement> disbursements, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(disbursements);

        var credentials = await _credentialsProvider.GetAsync(cancellationToken);

        if (credentials is null)
        {
            return DisbursementSubmitResult.Failed(S["Plaid isn't set up on this site. Enter the client ID and secret in 'Settings' > 'Plaid'."]);
        }

        if (!string.Equals(batch.Currency, "USD", StringComparison.OrdinalIgnoreCase))
        {
            return DisbursementSubmitResult.Failed(S["Plaid Transfer pays United States dollars only."]);
        }

        var settings = await _siteService.GetSettingsAsync<PlaidTransferSettings>();
        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

        if (batch.EffectiveDate < today)
        {
            return DisbursementSubmitResult.Failed(S["The arrival date of the batch is in the past. Cancel the batch and batch its disbursements again with a later date."]);
        }

        var earliest = batch.EffectiveDate.AddDays(-Math.Max(0, settings.MaxDaysEarly));

        if (today < earliest)
        {
            return DisbursementSubmitResult.Failed(S["Plaid sends the money as soon as the batch is released, so releasing it now would pay before {0}. Release it on {1} or later.", batch.EffectiveDate.ToString("d", System.Globalization.CultureInfo.CurrentCulture), earliest.ToString("d", System.Globalization.CultureInfo.CurrentCulture)]);
        }

        // Every payee account is resolved first, so a batch that can't all go sends nothing.
        var reason = S["Sent by Plaid Transfer in batch {0}", batch.ItemId].Value;
        var targets = new Dictionary<string, (string AccessToken, string AccountId)>(StringComparer.Ordinal);
        var accounts = new Dictionary<string, BankAccount>(StringComparer.Ordinal);
        var errors = new List<string>();

        foreach (var disbursement in disbursements)
        {
            if (disbursement.IsPrenote)
            {
                errors.Add(S["The test entry (prenote) for {0} can't go through Plaid Transfer, which sends money only. Send test entries in a bank file.", disbursement.PayeeName]);

                continue;
            }

            if (!accounts.TryGetValue(disbursement.DestinationBankAccountId ?? string.Empty, out var destination))
            {
                destination = string.IsNullOrEmpty(disbursement.DestinationBankAccountId) ? null : await _bankAccounts.FindByIdAsync(disbursement.DestinationBankAccountId, cancellationToken);

                if (destination is not null)
                {
                    accounts[destination.ItemId] = destination;
                }
            }

            if (destination is null || !BankAccountNumbers.HasNumbers(destination))
            {
                errors.Add(S["The bank account of {0} no longer exists or has no numbers.", disbursement.PayeeName]);

                continue;
            }

            if (!BankAccountKinds.IsDeposit(destination.Kind))
            {
                errors.Add(S["The bank account of {0} is not a checking or savings account, which Plaid Transfer pays into.", disbursement.PayeeName]);

                continue;
            }

            if (!destination.CanReceivePayments())
            {
                errors.Add(S["The bank account of {0} is no longer verified.", disbursement.PayeeName]);

                continue;
            }

            var (target, error) = await ResolveAsync(credentials, settings, destination, disbursement.PayeeName, reason, cancellationToken);

            if (error is not null)
            {
                errors.Add(error);

                continue;
            }

            targets[disbursement.ItemId] = target;
        }

        if (errors.Count > 0)
        {
            return DisbursementSubmitResult.Failed([.. errors.Distinct(StringComparer.Ordinal)]);
        }

        // As on a bank file: the batch's entry description, else the source account's, such as PAYROLL.
        var source = string.IsNullOrEmpty(batch.SourceBankAccountId) ? null : await _bankAccounts.FindByIdAsync(batch.SourceBankAccountId, cancellationToken);
        var accountDescription = await FindAccountDescriptionAsync(source, cancellationToken);
        var description = !string.IsNullOrWhiteSpace(batch.EntryDescription)
            ? batch.EntryDescription.Trim()
            : !string.IsNullOrWhiteSpace(accountDescription) ? accountDescription.Trim() : "PAYMENT";
        var result = new DisbursementSubmitResult { Succeeded = true };
        var sent = 0;

        foreach (var disbursement in disbursements)
        {
            var (accessToken, accountId) = targets[disbursement.ItemId];

            try
            {
                var authorization = (await _client.AuthorizeTransferAsync(credentials, new PlaidTransferAuthorizationRequest
                {
                    AccessToken = accessToken,
                    AccountId = accountId,
                    Type = "credit",
                    Network = settings.SameDayAch ? "same-day-ach" : "ach",
                    Amount = disbursement.Amount,
                    AchClass = disbursement.IsBusinessPayee ? "ccd" : "ppd",
                    LegalName = disbursement.PayeeName,
                    IdempotencyKey = disbursement.ItemId,
                    LedgerId = settings.LedgerId,
                    IsoCurrencyCode = "USD",
                }, cancellationToken)).Authorization;

                if (authorization is null || !authorization.IsApproved)
                {
                    result.Statuses[disbursement.ItemId] = DisbursementStatus.Failed;
                    result.FailureReasons[disbursement.ItemId] = S["Plaid declined the transfer: {0}", authorization?.DecisionRationale?.Description ?? authorization?.DecisionRationale?.Code ?? authorization?.Decision ?? S["no reason given"].Value].Value;

                    continue;
                }

                var transfer = (await _client.CreateTransferAsync(credentials, new PlaidTransferCreateRequest
                {
                    AccessToken = accessToken,
                    AccountId = accountId,
                    AuthorizationId = authorization.Id,
                    Description = description,
                    Metadata = new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["disbursement_id"] = disbursement.ItemId,
                        ["batch_id"] = batch.ItemId,
                    },
                }, cancellationToken)).Transfer;

                if (string.IsNullOrEmpty(transfer?.Id))
                {
                    // Plaid may have made a transfer it didn't name, so the batch must not look sent or unsent: it stays
                    // Releasing until someone checks the Plaid dashboard.
                    throw new InvalidOperationException($"Plaid answered /transfer/create for disbursement {disbursement.ItemId} without a transfer id.");
                }

                sent++;
                result.TraceNumbers[disbursement.ItemId] = transfer.Id;

                if (transfer.Status is "failed" or "cancelled" or "returned")
                {
                    result.Statuses[disbursement.ItemId] = DisbursementStatus.Failed;
                    result.FailureReasons[disbursement.ItemId] = transfer.FailureReason?.Description ?? S["Plaid did not send the transfer."].Value;
                }
                else
                {
                    result.Statuses[disbursement.ItemId] = DisbursementStatus.Submitted;
                }
            }
            catch (PlaidApiException exception) when (sent > 0 || _accountErrorTypes.Contains(exception.Error?.ErrorType ?? string.Empty))
            {
                // One payee's refusal fails that disbursement; the others still go.
                result.Statuses[disbursement.ItemId] = DisbursementStatus.Failed;
                result.FailureReasons[disbursement.ItemId] = S["Plaid refused the transfer: {0}", Describe(exception)].Value;
            }
            catch (PlaidApiException exception)
            {
                // Nothing was sent yet and the refusal isn't about one account (keys, limits, a product that is off), so
                // the batch stays unsent and can be released again once it is fixed.
                return DisbursementSubmitResult.Failed(S["Plaid refused the batch before anything was sent: {0}", Describe(exception)]);
            }
        }

        result.ProviderReference = sent > 0 ? S["{0} Plaid transfers", sent].Value : null;

        return result;
    }

    private async Task<((string AccessToken, string AccountId) Target, string Error)> ResolveAsync(
        PlaidCredentials credentials,
        PlaidTransferSettings settings,
        BankAccount destination,
        string payeeName,
        string reason,
        CancellationToken cancellationToken)
    {
        var kept = (await _items.ListByBankAccountAsync(destination.ItemId, cancellationToken))
            .Where(item => item.Environment == credentials.Environment && !string.IsNullOrEmpty(item.PlaidAccountId))
            .OrderByDescending(item => item.ForTransfer)
            .ThenByDescending(item => item.CreatedUtc);

        foreach (var item in kept)
        {
            if (_protector.TryUnprotect(PlaidConstants.AccessTokenPurpose, item.AccessToken, out var token) && !string.IsNullOrEmpty(token))
            {
                return ((token, item.PlaidAccountId), null);
            }
        }

        if (!settings.SendToAccountsEnteredByNumber)
        {
            return (default, S["The bank account of {0} wasn't linked through Plaid. Ask them to link it with Plaid, or turn on sending to accounts entered by number in 'Settings' > 'Plaid'.", payeeName]);
        }

        var number = await _bankAccountService.RevealAccountNumberAsync(destination, reason, cancellationToken);

        if (string.IsNullOrWhiteSpace(number) || string.IsNullOrWhiteSpace(destination.RoutingNumber))
        {
            return (default, S["The account number of {0} can't be read on this site.", payeeName]);
        }

        PlaidMigrateAccountResponse migrated;

        try
        {
            migrated = await _client.MigrateAccountAsync(credentials, number, destination.RoutingNumber, destination.Kind == BankAccountKind.Savings, cancellationToken);
        }
        catch (PlaidApiException exception)
        {
            return (default, S["Plaid couldn't set up the bank account of {0} for transfers: {1}", payeeName, Describe(exception)]);
        }

        if (string.IsNullOrEmpty(migrated?.AccessToken) || string.IsNullOrEmpty(migrated.AccountId))
        {
            return (default, S["Plaid couldn't set up the bank account of {0} for transfers.", payeeName]);
        }

        // Kept for the next batch, so the number is read and the item made once; typing other numbers over the account
        // lets it go (PlaidBankAccountObserver).
        await _items.SaveAsync(new PlaidItem
        {
            ItemId = "transfer:" + migrated.AccountId,
            PlaidAccountId = migrated.AccountId,
            BankAccountId = destination.ItemId,
            AccessToken = _protector.Protect(PlaidConstants.AccessTokenPurpose, migrated.AccessToken, visibleCharacters: 0),
            Environment = credentials.Environment,
            CreatedUtc = _clock.UtcNow,
            ForTransfer = true,
        }, cancellationToken);

        return ((migrated.AccessToken, migrated.AccountId), null);
    }

    private static string Describe(PlaidApiException exception)
        => exception.Error?.DisplayMessage
            ?? exception.Error?.ErrorMessage
            ?? exception.ErrorCode
            ?? exception.StatusCode.ToString();

    // From the account's ACH originator, or, where ACH Origination is off, from the settings the account still carries.
    private async Task<string> FindAccountDescriptionAsync(BankAccount source, CancellationToken cancellationToken)
    {
        if (source is null)
        {
            return null;
        }

        return _originators.FirstOrDefault() is { } originators
            ? await originators.FindEntryDescriptionAsync(source, cancellationToken)
            : source.TryGet<NachaOriginSettings>(out var settings) ? settings.CompanyEntryDescription : null;
    }
}
