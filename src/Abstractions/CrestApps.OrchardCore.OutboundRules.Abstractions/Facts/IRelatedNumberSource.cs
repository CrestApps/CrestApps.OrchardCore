using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// Says which other numbers a person has, so a cap counts the person and not the number. Register one with
/// <c>AddRelatedNumberSource&lt;T&gt;()</c>.
/// </summary>
public interface IRelatedNumberSource
{
    /// <summary>
    /// Returns the person's other numbers, or none.
    /// </summary>
    /// <param name="context">The contact that is decided about.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<IReadOnlyCollection<PhoneNumber>> GetNumbersAsync(OutboundFactContext context, CancellationToken cancellationToken = default);
}
