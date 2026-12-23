using System.Linq.Expressions;
using CrestApps.OrchardCore.Checkout.Indexes;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// The default YesSql-backed <see cref="ISavedPaymentMethodStore"/>: one <see cref="CustomerPaymentMethod"/> document
/// per owner and kept payment method. An owner is a party of any kind; a row kept before owners had a kind belongs to a
/// user, so a user's lookups also match a row with no kind until the backfill gives it one.
/// </summary>
/// <remarks>
/// Every change reads the owner's payment methods and may change more than one, so it runs under a lock on the owner that is
/// held until this unit of work is saved: two people changing the same owner's payment methods at once never leave two
/// defaults.
/// </remarks>
internal sealed class SavedPaymentMethodStore : ISavedPaymentMethodStore, IAsyncDisposable, IDisposable
{
    internal const string LockPrefix = "Checkout:PaymentMethods:";

    // A change waits this long for another one, then goes ahead: a payment method the owner added is never lost to a lock.
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    // An owner keeps a handful of payment methods; this bounds a list read so a runaway owner can't load an unbounded set.
    internal const int MaxPerOwner = 100;

    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly IEnumerable<ICheckoutGatewayModeProvider> _modeProviders;
    private readonly IDistributedLock _distributedLock;
    private readonly ILogger _logger;
    private readonly Dictionary<PartyRef, ILocker> _lockers = [];

    public SavedPaymentMethodStore(
        ISession session,
        IClock clock,
        IEnumerable<ICheckoutGatewayModeProvider> modeProviders,
        IDistributedLock distributedLock,
        ILogger<SavedPaymentMethodStore> logger)
    {
        _distributedLock = distributedLock;
        _logger = logger;
        _session = session;
        _clock = clock;
        _modeProviders = modeProviders;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<CustomerPaymentMethod>> ListAsync(PartyRef owner, CancellationToken cancellationToken = default)
    {
        if (owner.IsEmpty)
        {
            return [];
        }

        var methods = await _session
            .Query<CustomerPaymentMethod, CustomerPaymentMethodIndex>(OwnedBy(owner))
            .OrderByDescending(index => index.CreatedUtc)
            .Take(MaxPerOwner)
            .ListAsync(cancellationToken);

        return [.. InDefaultOrder(methods)];
    }

    /// <inheritdoc/>
    public async Task<CustomerPaymentMethod> FindByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        return await _session
            .Query<CustomerPaymentMethod, CustomerPaymentMethodIndex>(index => index.ItemId == id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<CustomerPaymentMethod> FindAsync(PartyRef owner, string id, CancellationToken cancellationToken = default)
    {
        if (owner.IsEmpty || string.IsNullOrEmpty(id))
        {
            return null;
        }

        return await _session
            .Query<CustomerPaymentMethod, CustomerPaymentMethodIndex>(OwnedBy(owner))
            .Where(index => index.ItemId == id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<CustomerPaymentMethod> GetDefaultAsync(PartyRef owner, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var methods = await ListAsync(owner, cancellationToken);

        // The list puts the default first, then the newest; an expired method, or one kept in the provider's other mode, is
        // skipped because charging it can only fail. A suspended one is not: a charge waits for it rather than taking the
        // money from another one.
        return methods.FirstOrDefault(method => method.PaymentMethod is not null && !method.PaymentMethod.IsExpired(now) && method.PaymentMethod.IsOfCurrentMode(_modeProviders));
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<CustomerPaymentMethod>> ListByProviderAsync(string providerKey, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(providerKey);
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        var methods = await _session
            .Query<CustomerPaymentMethod, CustomerPaymentMethodIndex>(index => index.ProviderKey == providerKey)
            .OrderBy(index => index.CreatedUtc)
            .ThenBy(index => index.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ListAsync(cancellationToken);

        return [.. methods];
    }

    /// <inheritdoc/>
    public async Task<CustomerPaymentMethod> SaveAsync(PartyRef owner, SavedPaymentMethod paymentMethod, string sourceSessionId = null, string addedById = null, CancellationToken cancellationToken = default)
    {
        if (owner.IsEmpty)
        {
            throw new ArgumentException("The owner must name a party.", nameof(owner));
        }

        ArgumentNullException.ThrowIfNull(paymentMethod);
        ArgumentException.ThrowIfNullOrEmpty(paymentMethod.ProviderKey);
        ArgumentException.ThrowIfNullOrEmpty(paymentMethod.PaymentMethodReference);

        await HoldLockAsync(owner, cancellationToken);

        var now = _clock.UtcNow;
        var providerKey = paymentMethod.ProviderKey;
        var reference = paymentMethod.PaymentMethodReference;

        var existing = await _session
            .Query<CustomerPaymentMethod, CustomerPaymentMethodIndex>(OwnedBy(owner))
            .Where(index => index.ProviderKey == providerKey && index.PaymentMethodReference == reference)
            .FirstOrDefaultAsync(cancellationToken);

        if (existing is not null)
        {
            var modeBecameKnown = existing.PaymentMethod?.GatewayMode is null && paymentMethod.GatewayMode is not null;

            // Kept again, for example by a second checkout with the same card: the provider's description is the newer
            // one (a renewed card has a new expiry), and the record is not duplicated.
            existing.PaymentMethod = paymentMethod;
            existing.Owner = owner;
            existing.UpdatedUtc = now;

            if (modeBecameKnown)
            {
                existing.IsDefault = BecomesDefault(existing, await ListAsync(owner, cancellationToken));
                existing.IsDefaultPicked &= existing.IsDefault;
            }

            await _session.SaveAsync(existing, cancellationToken: cancellationToken);

            return existing;
        }

        var method = new CustomerPaymentMethod
        {
            ItemId = IdGenerator.GenerateId(),
            Owner = owner,
            PaymentMethod = paymentMethod,
            SourceSessionId = sourceSessionId,
            AddedById = addedById,
            CreatedUtc = now,
            UpdatedUtc = now,
        };

        method.IsDefault = BecomesDefault(method, await ListAsync(owner, cancellationToken));

        await _session.SaveAsync(method, cancellationToken: cancellationToken);

        return method;
    }

    /// <inheritdoc/>
    public async Task<bool> SetDefaultAsync(PartyRef owner, string id, CancellationToken cancellationToken = default)
    {
        await HoldLockAsync(owner, cancellationToken);

        var methods = await ListAsync(owner, cancellationToken);
        var chosen = methods.FirstOrDefault(method => string.Equals(method.ItemId, id, StringComparison.Ordinal));

        if (chosen is null || !IsCurrent(chosen) || chosen.PaymentMethod?.IsSuspended == true)
        {
            return false;
        }

        var chosenHasMode = chosen.PaymentMethod?.GatewayMode is not null;

        foreach (var method in methods)
        {
            var isChosen = ReferenceEquals(method, chosen);

            if (!isChosen)
            {
                // The default of the provider's other mode stays, for when the site goes back to it. So does one with no mode,
                // which may be the default there: here it comes after the chosen one.
                if (!method.IsDefault || !IsCurrent(method) || (chosenHasMode && method.PaymentMethod?.GatewayMode is null))
                {
                    continue;
                }
            }
            else if (method.IsDefault && method.IsDefaultPicked)
            {
                continue;
            }

            method.IsDefault = isChosen;
            method.IsDefaultPicked = isChosen;

            await SaveChangedAsync(owner, method, cancellationToken);
        }

        return true;
    }

    /// <inheritdoc/>
    public Task LockAsync(PartyRef owner, CancellationToken cancellationToken = default)
        => HoldLockAsync(owner, cancellationToken);

    /// <inheritdoc/>
    public async Task<bool> RenewIdAsync(PartyRef owner, string id, CancellationToken cancellationToken = default)
    {
        await HoldLockAsync(owner, cancellationToken);

        if (await FindAsync(owner, id, cancellationToken) is not { } method)
        {
            return false;
        }

        method.ItemId = IdGenerator.GenerateId();
        method.RenewedUtc = _clock.UtcNow;

        await SaveChangedAsync(owner, method, cancellationToken);

        return true;
    }

    /// <inheritdoc/>
    public async Task MarkChargedAsync(string id, DateTime chargedUtc, CancellationToken cancellationToken = default)
    {
        var method = await FindByIdAsync(id, cancellationToken);

        if (method is null)
        {
            return;
        }

        // Read again under the lock: the charge took a while, and saving what was read before it would undo a default picked
        // meanwhile.
        if (await HoldLockAsync(method.Owner, cancellationToken))
        {
            method = await FindByIdAsync(id, cancellationToken);

            if (method is null)
            {
                return;
            }
        }

        method.LastChargedUtc = chargedUtc;

        // The whole document is written, so one kept before owners had a kind gets it here too. There is no version check: the
        // money was taken, and a record of when never fails that.
        method.OwnerKind = method.Owner.Kind;

        await _session.SaveAsync(method, cancellationToken: cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> RemoveAsync(PartyRef owner, string id, CancellationToken cancellationToken = default)
    {
        await HoldLockAsync(owner, cancellationToken);

        var methods = await ListAsync(owner, cancellationToken);
        var removed = methods.FirstOrDefault(method => string.Equals(method.ItemId, id, StringComparison.Ordinal));

        if (removed is null)
        {
            return false;
        }

        _session.Delete(removed);

        if (!removed.IsDefault)
        {
            return true;
        }

        // Another one that is charged in the same mode follows.
        var isCurrent = IsCurrent(removed);
        var left = methods.Where(method => !ReferenceEquals(method, removed) && IsCurrent(method) == isCurrent).ToArray();
        var next = left
            .OrderBy(HasUnknownMode)
            .ThenBy(method => method.PaymentMethod?.IsSuspended)
            .ThenByDescending(method => method.CreatedUtc)
            .FirstOrDefault();

        if (next is { IsDefault: false } && BecomesDefault(next, left))
        {
            next.IsDefault = true;

            await SaveChangedAsync(owner, next, cancellationToken);
        }

        return true;
    }

    /// <inheritdoc/>
    public async Task<int> RemoveAllAsync(PartyRef owner, CancellationToken cancellationToken = default)
    {
        await HoldLockAsync(owner, cancellationToken);

        var methods = await ListAsync(owner, cancellationToken);

        foreach (var method in methods)
        {
            _session.Delete(method);
        }

        return methods.Count;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
        => await ReleaseLocksAsync();

    /// <inheritdoc/>
    public void Dispose()
    {
        // A service scope ended without waiting, which a service that is only disposed asynchronously doesn't allow.
        foreach (var locker in _lockers.Values)
        {
            locker.Dispose();
        }

        _lockers.Clear();
    }

    // The one charged now first: the default of the provider's current mode, before one whose mode is not recorded, then the
    // newest. One of the provider's other mode comes last.
    private IOrderedEnumerable<CustomerPaymentMethod> InDefaultOrder(IEnumerable<CustomerPaymentMethod> methods)
        => methods
            .OrderByDescending(IsCurrent)
            .ThenByDescending(method => method.IsDefault)
            .ThenBy(method => method.IsDefault ? method.PaymentMethod?.GatewayMode is null : HasUnknownMode(method))
            .ThenByDescending(method => method.CreatedUtc);

    // The owner's first payment method becomes the default, and so does the first one of the provider's mode. A default whose
    // mode nobody recorded may be a card of the other mode, which can't be charged, so it gives way to one known to work,
    // unless someone picked it.
    private bool BecomesDefault(CustomerPaymentMethod method, IEnumerable<CustomerPaymentMethod> others)
    {
        var isCurrent = IsCurrent(method);
        var isKnown = method.PaymentMethod?.GatewayMode is not null;

        return !others.Any(other =>
            other.IsDefault &&
            !string.Equals(other.ItemId, method.ItemId, StringComparison.Ordinal) &&
            IsCurrent(other) == isCurrent &&
            (!isKnown || !HasUnknownMode(other) || other.IsDefaultPicked));
    }

    private bool IsCurrent(CustomerPaymentMethod method)
        => method.PaymentMethod.IsOfCurrentMode(_modeProviders);

    // Kept before modes were recorded, by a provider that has them. One of a provider without modes can always be charged.
    private bool HasUnknownMode(CustomerPaymentMethod method)
        => method.PaymentMethod is { GatewayMode: null } paymentMethod &&
            _modeProviders.Any(provider => string.Equals(provider.Key, paymentMethod.ProviderKey, StringComparison.OrdinalIgnoreCase));

    private Task SaveChangedAsync(PartyRef owner, CustomerPaymentMethod method, CancellationToken cancellationToken)
    {
        // The whole document is written, so one kept before owners had a kind gets it here too.
        method.Owner = owner;
        method.UpdatedUtc = _clock.UtcNow;

        // The version check also counts the document's version up, which is how the owner step, which holds no lock, notices
        // that the owner chose something after it read the document (CustomerPaymentMethodOwnerStep).
        return _session.SaveAsync(method, checkConcurrency: true, cancellationToken: cancellationToken);
    }

    // Takes the owner's lock, once, until this unit of work is saved. Returns true when it was taken now; what the session
    // read of the owner before is then forgotten, because someone else may have changed it since.
    private async Task<bool> HoldLockAsync(PartyRef owner, CancellationToken cancellationToken)
    {
        if (owner.IsEmpty || _lockers.ContainsKey(owner))
        {
            return false;
        }

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(LockPrefix + owner.Kind + ":" + owner.Id, _lockTimeout, _lockExpiration);

        if (locked)
        {
            _lockers[owner] = locker;

            // The scope's session is saved before its last callback. Outside a shell scope the lock is let go of when the
            // service scope that owns the session ends, as it is when the work fails.
            if (_lockers.Count == 1 && ShellScope.Current is not null)
            {
                ShellScope.RegisterBeforeDispose(_ => ReleaseLocksAsync(), last: true);
            }
        }
        else
        {
            _logger.LogWarning("The payment methods of a party were being changed by someone else for {Timeout}; the change goes ahead without waiting longer.", _lockTimeout);
        }

        var read = await _session
            .Query<CustomerPaymentMethod, CustomerPaymentMethodIndex>(OwnedBy(owner))
            .ListAsync(cancellationToken);

        _session.Detach(read);

        return true;
    }

    private async Task ReleaseLocksAsync()
    {
        foreach (var owner in _lockers.Keys.ToArray())
        {
            if (_lockers.Remove(owner, out var locker))
            {
                await locker.DisposeAsync();
            }
        }
    }

    // The rows of one owner. A user's rows include those kept before owners had a kind, which have none until the backfill
    // saves them again.
    internal static Expression<Func<CustomerPaymentMethodIndex, bool>> OwnedBy(PartyRef owner)
    {
        var kind = owner.Kind;
        var id = owner.Id;

        if (string.Equals(kind, PartyKinds.User, StringComparison.Ordinal))
        {
            return index => index.OwnerId == id && (index.OwnerKind == kind || index.OwnerKind == null);
        }

        return index => index.OwnerId == id && index.OwnerKind == kind;
    }
}
