using CrestApps.OrchardCore.Checkout.Indexes;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Parties.Models;
using YesSql;

namespace CrestApps.OrchardCore.Checkout.Migrations;

/// <summary>
/// Gives every saved payment method kept before owners had a kind the user kind, a batch at a time. Every method kept
/// then belonged to a user, so the owner is <c>PartyRef(User, OwnerId)</c>. It only touches rows with no kind, so it can
/// run again at any time, and a run cut short is finished by the next one; until then the store reads such a row as a
/// user's.
/// </summary>
internal static class CustomerPaymentMethodOwnerBackfill
{
    /// <summary>
    /// The number of payment methods given a kind before the batch is committed.
    /// </summary>
    internal const int BatchSize = 200;

    /// <summary>
    /// Gives every payment method without an owner kind the user kind.
    /// </summary>
    /// <param name="session">The session to read and save the payment methods with. Each batch is committed.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The number of payment methods changed.</returns>
    internal static async Task<int> RunAsync(ISession session, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        var changed = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            var batch = await session
                .Query<CustomerPaymentMethod, CustomerPaymentMethodIndex>(index => index.OwnerKind == null)
                .OrderBy(index => index.Id)
                .Take(BatchSize)
                .ListAsync(cancellationToken);

            var methods = batch.ToArray();

            if (methods.Length == 0)
            {
                break;
            }

            foreach (var method in methods)
            {
                method.OwnerKind = PartyKinds.User;

                await session.SaveAsync(method, cancellationToken: cancellationToken);
            }

            await session.SaveChangesAsync(cancellationToken);

            changed += methods.Length;

            if (methods.Length < BatchSize)
            {
                break;
            }
        }

        return changed;
    }
}
