using System.Collections.Concurrent;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// Keeps what the site told its customers, instead of sending it.
/// </summary>
public sealed class CustomerMessageRecorder : ICustomerOwnerNotifier
{
    private readonly ConcurrentQueue<(string Kind, string TransactionId)> _messages = new();

    /// <inheritdoc />
    public Task<bool> NotifyAsync(CustomerOwner owner, ICustomerContact guestContact, CustomerOwnerMessage message, CancellationToken cancellationToken = default)
    {
        _messages.Enqueue((message.Kind, message.Models.TryGetValue(TransactionEmailKinds.TransactionModelName, out var model) && model is Transaction transaction ? transaction.ItemId : null));

        return Task.FromResult(true);
    }

    /// <summary>
    /// Gets the messages of one kind about one transaction.
    /// </summary>
    public IReadOnlyList<string> Of(string kind, string transactionId)
        => [.. _messages.Where(message => message.Kind == kind && message.TransactionId == transactionId).Select(message => message.Kind)];
}
