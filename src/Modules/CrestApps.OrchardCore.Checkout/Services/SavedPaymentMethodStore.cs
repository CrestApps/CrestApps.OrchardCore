using System.Linq.Expressions;
using CrestApps.OrchardCore.Checkout.Indexes;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Parties.Models;
using OrchardCore;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// The default YesSql-backed <see cref="ISavedPaymentMethodStore"/>: one <see cref="CustomerPaymentMethod"/> document
/// per owner and kept payment method. An owner is a party of any kind; a row kept before owners had a kind belongs to a
/// user, so a user's lookups also match a row with no kind until the backfill gives it one.
/// </summary>
internal sealed class SavedPaymentMethodStore : ISavedPaymentMethodStore
{
    // An owner keeps a handful of payment methods; this bounds a list read so a runaway owner can't load an unbounded set.
    internal const int MaxPerOwner = 100;

    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly IEnumerable<ICheckoutGatewayModeProvider> _modeProviders;

    public SavedPaymentMethodStore(
        ISession session,
        IClock clock,
        IEnumerable<ICheckoutGatewayModeProvider> modeProviders)
    {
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

        return [.. methods
            .OrderByDescending(method => method.IsDefault)
            .ThenByDescending(method => method.CreatedUtc)];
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
        // skipped because charging it can only fail.
        return methods.FirstOrDefault(method => method.PaymentMethod is not null && !method.PaymentMethod.IsExpired(now) && method.PaymentMethod.IsOfCurrentMode(_modeProviders));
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

        var now = _clock.UtcNow;
        var providerKey = paymentMethod.ProviderKey;
        var reference = paymentMethod.PaymentMethodReference;

        var existing = await _session
            .Query<CustomerPaymentMethod, CustomerPaymentMethodIndex>(OwnedBy(owner))
            .Where(index => index.ProviderKey == providerKey && index.PaymentMethodReference == reference)
            .FirstOrDefaultAsync(cancellationToken);

        if (existing is not null)
        {
            // Kept again, for example by a second checkout with the same card: the provider's description is the newer
            // one (a renewed card has a new expiry), and the record is not duplicated.
            existing.PaymentMethod = paymentMethod;
            existing.Owner = owner;
            existing.UpdatedUtc = now;

            await _session.SaveAsync(existing, cancellationToken: cancellationToken);

            return existing;
        }

        // The first one is the default, and so is the first one of the provider's current mode: a test card must not stay the
        // default of a site that went live.
        var defaults = (await ListAsync(owner, cancellationToken)).Where(other => other.IsDefault).ToArray();
        var isDefault = !defaults.Any(other => other.PaymentMethod.IsOfCurrentMode(_modeProviders));

        if (isDefault)
        {
            foreach (var other in defaults)
            {
                other.IsDefault = false;
                other.UpdatedUtc = now;

                await _session.SaveAsync(other, cancellationToken: cancellationToken);
            }
        }

        var method = new CustomerPaymentMethod
        {
            ItemId = IdGenerator.GenerateId(),
            Owner = owner,
            PaymentMethod = paymentMethod,
            IsDefault = isDefault,
            SourceSessionId = sourceSessionId,
            AddedById = addedById,
            CreatedUtc = now,
            UpdatedUtc = now,
        };

        await _session.SaveAsync(method, cancellationToken: cancellationToken);

        return method;
    }

    /// <inheritdoc/>
    public async Task<bool> SetDefaultAsync(PartyRef owner, string id, CancellationToken cancellationToken = default)
    {
        var methods = await ListAsync(owner, cancellationToken);
        var chosen = methods.FirstOrDefault(method => string.Equals(method.ItemId, id, StringComparison.Ordinal));

        if (chosen is null || !chosen.PaymentMethod.IsOfCurrentMode(_modeProviders))
        {
            return false;
        }

        var now = _clock.UtcNow;

        foreach (var method in methods)
        {
            var isDefault = ReferenceEquals(method, chosen);

            if (method.IsDefault == isDefault)
            {
                continue;
            }

            method.IsDefault = isDefault;
            method.UpdatedUtc = now;

            await _session.SaveAsync(method, cancellationToken: cancellationToken);
        }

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

        method.LastChargedUtc = chargedUtc;

        await _session.SaveAsync(method, cancellationToken: cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> RemoveAsync(PartyRef owner, string id, CancellationToken cancellationToken = default)
    {
        var methods = await ListAsync(owner, cancellationToken);
        var removed = methods.FirstOrDefault(method => string.Equals(method.ItemId, id, StringComparison.Ordinal));

        if (removed is null)
        {
            return false;
        }

        _session.Delete(removed);

        if (removed.IsDefault && methods.FirstOrDefault(method => !ReferenceEquals(method, removed) && method.PaymentMethod.IsOfCurrentMode(_modeProviders)) is { } next)
        {
            next.IsDefault = true;
            next.UpdatedUtc = _clock.UtcNow;

            await _session.SaveAsync(next, cancellationToken: cancellationToken);
        }

        return true;
    }

    /// <inheritdoc/>
    public async Task<int> RemoveAllAsync(PartyRef owner, CancellationToken cancellationToken = default)
    {
        var methods = await ListAsync(owner, cancellationToken);

        foreach (var method in methods)
        {
            _session.Delete(method);
        }

        return methods.Count;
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
