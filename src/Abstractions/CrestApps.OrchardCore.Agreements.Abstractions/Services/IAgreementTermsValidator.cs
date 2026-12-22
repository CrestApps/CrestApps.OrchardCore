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
    /// Checks a change of an agreement in force, or a renewal that is in force at once, by what it comes to: a change can
    /// make days that are over cost more. Called once everything else about the agreement is right, before it is saved.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What is wrong, or nothing, as by default.</returns>
    Task<IReadOnlyList<ValidationResult>> ValidateChangeAsync(AgreementChange change, CancellationToken cancellationToken = default)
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
