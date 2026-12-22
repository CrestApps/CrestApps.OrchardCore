using System.ComponentModel.DataAnnotations;
using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// Checks the terms a module keeps on an agreement (in its <c>Properties</c>), such as Work Orders' visit schedules.
/// The agreement's own rules call every validator, so the editor and recipes check the same set whichever feature
/// carries the terms.
/// </summary>
public interface IAgreementTermsValidator
{
    /// <summary>
    /// Checks an agreement's terms.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What is wrong, or nothing.</returns>
    Task<IReadOnlyList<ValidationResult>> ValidateAsync(Agreement agreement, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks a change of an agreement in force that takes effect on a day someone gave, which may be over: what the terms
    /// come to since then changes too. Called with the changed agreement, before it is saved.
    /// </summary>
    /// <param name="agreement">The agreement, changed.</param>
    /// <param name="effectiveDate">The day the change takes effect, in the agreement's time zone.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What is wrong, or nothing, as by default.</returns>
    Task<IReadOnlyList<ValidationResult>> ValidateAmendmentAsync(Agreement agreement, DateOnly effectiveDate, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<ValidationResult>>([]);

    /// <summary>
    /// Gives the amounts of money in an agreement's terms, such as the price of a visit. An agreement with any needs a
    /// <see cref="Agreement.Currency"/>, and only someone who may view agreement prices changes it.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <returns>The amounts; none by default.</returns>
    IEnumerable<decimal> GetAmounts(Agreement agreement)
        => [];
}
