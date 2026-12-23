using System.Globalization;
using System.Security.Cryptography;
using CrestApps.Core;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.SensitiveData;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// Checks an account by two small deposits whose amounts only its holder can see.
/// </summary>
public sealed class SmallDepositsVerifier : IBankAccountVerifier
{
    /// <summary>
    /// How long the checks of an account number count together.
    /// </summary>
    internal static readonly TimeSpan CountedFor = TimeSpan.FromDays(30);

    private const int Deposits = 2;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(5);

    // The account service asks for its verifiers, and the disbursement service asks for the account service, so the services
    // are asked for when a check starts rather than in the constructor.
    private readonly IServiceProvider _serviceProvider;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SmallDepositsVerifier"/> class.
    /// </summary>
    /// <param name="serviceProvider">The service provider.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SmallDepositsVerifier(IServiceProvider serviceProvider, IStringLocalizer<SmallDepositsVerifier> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name => BankDebitsConstants.SmallDepositsVerifier;

    /// <inheritdoc />
    public LocalizedString DisplayName => S["Two small deposits"];

    /// <inheritdoc />
    public async Task<BankAccountVerificationResult> StartAsync(BankAccount account, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);

        if (account.Owner.IsEmpty)
        {
            return BankAccountVerificationResult.Refused(S["Small deposits check a payer's account, not one of the business's own."]);
        }

        if (!BankAccountKinds.IsDeposit(account.Kind) || !string.Equals(account.Currency, BankDebitsConstants.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return BankAccountVerificationResult.Refused(S["Only a checking or savings account in US dollars can be checked with small deposits."]);
        }

        var origin = await AccountCheckOrigins.FindAsync(
            _serviceProvider.GetRequiredService<IBankAccountManager>(),
            _serviceProvider.GetRequiredService<IAchOriginatorProfileService>(),
            cancellationToken);

        if (origin is null)
        {
            return BankAccountVerificationResult.Refused(S["Accounts can't be checked with small deposits yet. The business has to add an ACH originator first."]);
        }

        var (locker, locked) = await _serviceProvider.GetRequiredService<IDistributedLock>().TryAcquireLockAsync(BankDebitLockKeys.Check(account.ItemId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return BankAccountVerificationResult.Refused(S["The account is being checked. Try again in a moment."]);
        }

        await using (locker)
        {
            return await StartAsync(account, origin, cancellationToken);
        }
    }

    private async Task<BankAccountVerificationResult> StartAsync(BankAccount account, BankAccount origin, CancellationToken cancellationToken)
    {
        var checks = _serviceProvider.GetRequiredService<IBankAccountCheckStore>();
        var session = _serviceProvider.GetRequiredService<ISession>();
        var now = _serviceProvider.GetRequiredService<IClock>().UtcNow;
        var version = BankAccountCheckService.VersionOf(account);
        var check = await checks.FindLastAsync(account.ItemId, cancellationToken);

        if (check is null || !BankAccountCheckService.IsFor(check, account) || !BankAccountCheckService.IsUnderWay(check, now))
        {
            var settings = (await _serviceProvider.GetRequiredService<ISiteService>().GetSettingsAsync<BankDebitSettings>()).Normalized();
            var accountKey = $"{account.RoutingNumber}:{BankAccountNumbers.LastDigits(account)}";

            // Counted by the number and not by the record, so adding the same account again gives no new tries.
            if (await checks.CountAsync(accountKey, now - CountedFor, cancellationToken) >= settings.MaxChecksPerAccount)
            {
                return BankAccountVerificationResult.Refused(S["This account was checked too often lately. Contact us to verify it another way."]);
            }

            if (check?.Status is BankAccountCheckStatus.Sending or BankAccountCheckStatus.Sent)
            {
                await EndAsync(check, now, cancellationToken);
            }

            var protector = _serviceProvider.GetRequiredService<ISensitiveValueProtector>();

            check = new BankAccountCheck
            {
                ItemId = UniqueId.GenerateId(),
                BankAccountId = account.ItemId,
                NumberVersion = version,
                AccountKey = accountKey,
                Status = BankAccountCheckStatus.Sending,
                MaxTries = settings.CheckTries,
                CreatedUtc = now,

                // Deposits that are never sent end the check too. The time starts again when they go out.
                ExpiresUtc = now.AddDays(settings.CheckDays),
            };

            for (var index = 0; index < Deposits; index++)
            {
                check.Amounts.Add(protector.Protect(BankDebitsConstants.CheckAmountPurpose, RandomNumberGenerator.GetInt32(1, 100).ToString(CultureInfo.InvariantCulture), visibleCharacters: 0));
            }

            await checks.CreateAsync(check, cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }

        // Also continues a check that stopped half way: a deposit that was made already is found by its key.
        return await SendAsync(check, account, origin, cancellationToken);
    }

    // Its deposits that have not gone out would arrive between the new ones, and nobody could tell them apart.
    private async Task EndAsync(BankAccountCheck check, DateTime now, CancellationToken cancellationToken)
    {
        BankAccountCheckService.Close(check, BankAccountCheckStatus.Expired, now);
        await _serviceProvider.GetRequiredService<IBankAccountCheckStore>().UpdateAsync(check, cancellationToken);
        await SmallDeposits.CancelAsync(_serviceProvider, check, S["The account is checked with new deposits."], cancellationToken);
        await _serviceProvider.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);
    }

    private async Task<BankAccountVerificationResult> SendAsync(BankAccountCheck check, BankAccount account, BankAccount origin, CancellationToken cancellationToken)
    {
        var disbursements = _serviceProvider.GetRequiredService<IDisbursementService>();
        var protector = _serviceProvider.GetRequiredService<ISensitiveValueProtector>();
        var isBusiness = await BankAccountHolders.IsBusinessAsync(_serviceProvider, account, cancellationToken);
        var ids = new List<string>();

        for (var index = 0; index < check.Amounts.Count; index++)
        {
            var result = await disbursements.CreateAsync(new DisbursementRequest
            {
                Payee = account.Owner,
                PayeeName = account.HolderName,
                IsBusinessPayee = isBusiness,
                Amount = BankAccountCheckService.CentsOf(protector, check.Amounts[index]) / 100m,
                Currency = BankDebitsConstants.Currency,
                Method = DisbursementsConstants.Methods.Ach,
                SourceBankAccountId = origin.ItemId,
                DestinationBankAccountId = account.ItemId,
                SourceKind = DisbursementsConstants.AccountCheckSourceKind,
                SourceId = BankAccountCheckService.SourceIdOf(check, index),
                Memo = S["Account check"],
            }, cancellationToken);

            if (!result.Succeeded)
            {
                return BankAccountVerificationResult.Refused(string.Join(" ", result.Errors));
            }

            ids.Add(result.Disbursement.ItemId);
        }

        // Making the deposits saved the unit of work, so the check is read again.
        var checks = _serviceProvider.GetRequiredService<IBankAccountCheckStore>();

        if (await checks.FindLastAsync(account.ItemId, cancellationToken) is { } saved && saved.ItemId == check.ItemId && saved.DisbursementIds.Count == 0)
        {
            saved.DisbursementIds = ids;
            await checks.UpdateAsync(saved, cancellationToken);
        }

        return BankAccountVerificationResult.Started();
    }
}
