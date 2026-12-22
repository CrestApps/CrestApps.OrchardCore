using CrestApps.OrchardCore.Checkout.Indexes;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using YesSql;

namespace CrestApps.OrchardCore.Checkout.Migrations;

/// <summary>
/// Gives every saved payment method kept before owners had a kind the user kind. Every method kept then belonged to a
/// user, so the owner is <c>PartyRef(User, OwnerId)</c>. It runs in the background, a batch a minute, until none is
/// left: a run cut short is followed by another, and only rows with no kind are read, so nothing is done twice and none is
/// missed. Until its turn comes the store reads such a row as a user's.
/// </summary>
internal sealed class CustomerPaymentMethodOwnerStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    internal const string StepName = "Checkout.PaymentMethodOwners";

    /// <summary>
    /// The most payment methods given a kind in one run.
    /// </summary>
    internal const int BatchSize = 500;

    private readonly ISession _session;

    public CustomerPaymentMethodOwnerStep(ISession session)
    {
        _session = session;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <inheritdoc/>
    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        var methods = (await _session
            .Query<CustomerPaymentMethod, CustomerPaymentMethodIndex>(index => index.OwnerKind == null)
            .OrderBy(index => index.Id)
            .Take(BatchSize)
            .ListAsync(cancellationToken)).ToArray();

        foreach (var method in methods)
        {
            method.OwnerKind = PartyKinds.User;

            // The whole document is written, so one its owner changed since it was read must not be put back: the batch then
            // fails, nothing of it is saved, and the next run reads it again.
            await _session.SaveAsync(method, checkConcurrency: true, cancellationToken: cancellationToken);
        }

        return methods.Length < BatchSize;
    }
}
