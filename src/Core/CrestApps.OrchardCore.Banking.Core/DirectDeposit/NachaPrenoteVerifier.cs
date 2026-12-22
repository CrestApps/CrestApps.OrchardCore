using System.Globalization;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Core;

namespace CrestApps.OrchardCore.Banking.DirectDeposit;

/// <summary>
/// Checks a payee's bank account with a zero-amount test entry (a prenote) in the next bank file sent from the
/// business's account set up for bank files. The account waits as Verification sent: it becomes Verified when the
/// batch settles without a return, and Failed when the bank returns the entry (<see cref="NachaPrenoteObserver"/>).
/// </summary>
public sealed class NachaPrenoteVerifier : IBankAccountVerifier
{
    /// <summary>
    /// The verifier's name.
    /// </summary>
    public const string VerifierName = "Prenote";

    private readonly IServiceProvider _serviceProvider;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="NachaPrenoteVerifier"/> class.
    /// </summary>
    /// <param name="serviceProvider">The services, which give the disbursement services when a check starts (the
    /// bank account service depends on the verifiers, so they can't be taken here).</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public NachaPrenoteVerifier(IServiceProvider serviceProvider, IStringLocalizer<NachaPrenoteVerifier> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name => VerifierName;

    /// <inheritdoc />
    public LocalizedString DisplayName => S["Test entry (prenote)"];

    /// <inheritdoc />
    public async Task<BankAccountVerificationResult> StartAsync(BankAccount account, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);

        if (account.Owner.IsEmpty)
        {
            return BankAccountVerificationResult.Refused(S["A test entry checks a payee's account, not one of the business's own."]);
        }

        var bankAccounts = _serviceProvider.GetRequiredService<IBankAccountManager>();
        var profiles = _serviceProvider.GetRequiredService<IAchOriginatorProfileService>();
        BankAccount origin = null;

        foreach (var candidate in (await bankAccounts.ListByOwnersAsync([default], cancellationToken))
            .Where(entry => entry.Status != BankAccountStatus.Closed)
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (await profiles.FindForAccountAsync(candidate, cancellationToken) is not null)
            {
                origin = candidate;

                break;
            }
        }

        if (origin is null)
        {
            return BankAccountVerificationResult.Refused(S["Add an ACH originator for one of the business's accounts first, under Banking."]);
        }

        // A new number gets a new test entry; asking again for the same number gives the same one.
        var version = (account.NumberChangedUtc ?? account.CreatedUtc).Ticks.ToString(CultureInfo.InvariantCulture);
        var disbursements = _serviceProvider.GetRequiredService<IDisbursementService>();
        var request = new DisbursementRequest
        {
            Payee = account.Owner,
            PayeeName = account.HolderName,
            Amount = 0,
            Currency = account.Currency,
            Method = DisbursementsConstants.Methods.Ach,
            SourceBankAccountId = origin.ItemId,
            DestinationBankAccountId = account.ItemId,
            SourceKind = DisbursementsConstants.PrenoteSourceKind,
            Memo = S["Test entry"],
            IsPrenote = true,
        };

        for (var attempt = 1; ; attempt++)
        {
            request.SourceId = attempt == 1 ? $"{account.ItemId}:{version}" : $"{account.ItemId}:{version}:{attempt}";

            var result = await disbursements.CreateAsync(request, cancellationToken);

            if (result.Succeeded)
            {
                return BankAccountVerificationResult.Started();
            }

            if (result.Disbursement is not { } earlier)
            {
                return BankAccountVerificationResult.Refused(string.Join(" ", result.Errors));
            }

            // A test entry that never reached the bank tested nothing, so the next one is a new attempt with its own key.
            if (NachaPrenoteObserver.NeverReachedTheBank(earlier))
            {
                continue;
            }

            return BankAccountVerificationResult.Refused(earlier.Status == DisbursementStatus.Returned
                ? S["The bank returned the test entry of these numbers ({0}). Correct the account's numbers first.", earlier.FailureCode]
                : string.Join(" ", result.Errors));
        }
    }
}

/// <summary>
/// Finishes a prenote check: a settled test entry verifies the account, one the bank returned fails it, and one that
/// never reached the bank takes the account back to unverified, so it can be checked again.
/// </summary>
public sealed class NachaPrenoteObserver : IDisbursementObserver
{
    private readonly IBankAccountManager _bankAccounts;
    private readonly IBankAccountService _bankAccountService;

    /// <summary>
    /// Initializes a new instance of the <see cref="NachaPrenoteObserver"/> class.
    /// </summary>
    /// <param name="bankAccounts">The bank accounts.</param>
    /// <param name="bankAccountService">The bank account rules.</param>
    public NachaPrenoteObserver(IBankAccountManager bankAccounts, IBankAccountService bankAccountService)
    {
        _bankAccounts = bankAccounts;
        _bankAccountService = bankAccountService;
    }

    /// <inheritdoc />
    public async Task OnChangedAsync(DisbursementChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        var disbursement = change.Disbursement;

        if (!disbursement.IsPrenote
            || change.Kind is not (DisbursementChangeKind.Settled or DisbursementChangeKind.Returned or DisbursementChangeKind.Failed or DisbursementChangeKind.Canceled)
            || string.IsNullOrEmpty(disbursement.DestinationBankAccountId))
        {
            return;
        }

        var account = await _bankAccounts.FindByIdAsync(disbursement.DestinationBankAccountId, cancellationToken);

        // The test entry checked the number it was sent to; a number changed since is checked again.
        if (account is null || account.NumberChangedUtc > disbursement.CreatedUtc)
        {
            return;
        }

        if (change.Kind == DisbursementChangeKind.Settled)
        {
            if (account.Status == BankAccountStatus.VerificationSent)
            {
                await _bankAccountService.ChangeStatusAsync(account, BankAccountStatus.Verified, null, NachaPrenoteVerifier.VerifierName, cancellationToken);
            }

            return;
        }

        // Also when it was taken as good before: the bank may return it, or say it never had the file, later than that.
        if (account.Status != BankAccountStatus.VerificationSent
            && !(account.Status == BankAccountStatus.Verified && account.VerificationMethod == NachaPrenoteVerifier.VerifierName))
        {
            return;
        }

        if (NeverReachedTheBank(disbursement))
        {
            await _bankAccountService.ChangeStatusAsync(account, BankAccountStatus.Unverified, disbursement.FailureReason, null, cancellationToken);
        }
        else
        {
            await _bankAccountService.ChangeStatusAsync(account, BankAccountStatus.Failed, disbursement.FailureCode ?? disbursement.FailureReason, NachaPrenoteVerifier.VerifierName, cancellationToken);
        }
    }

    // One whose file was rejected after it was taken as good is returned without a code of the bank.
    internal static bool NeverReachedTheBank(Disbursement disbursement)
        => disbursement.Status is DisbursementStatus.Failed or DisbursementStatus.Canceled
            || (disbursement.Status == DisbursementStatus.Returned && string.IsNullOrEmpty(disbursement.FailureCode));
}
