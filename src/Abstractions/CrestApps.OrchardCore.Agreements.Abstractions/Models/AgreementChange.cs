using System.Security.Claims;

namespace CrestApps.OrchardCore.Agreements.Models;

/// <summary>
/// A change of an agreement that is about to be saved, for the modules that check it.
/// </summary>
public sealed class AgreementChange
{
    private readonly Func<CancellationToken, Task<AgreementChangeOutcome>> _outcome;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementChange"/> class.
    /// </summary>
    /// <param name="before">The agreement as it is stored, or <see langword="null"/> for one that comes into force.</param>
    /// <param name="after">The agreement as it would be saved.</param>
    /// <param name="effectiveDate">The day someone said the change takes effect.</param>
    /// <param name="user">Who changes it; nobody signed in when it isn't known.</param>
    /// <param name="isBySite">Whether the site itself changes it.</param>
    /// <param name="outcome">Works out what the save would leave.</param>
    public AgreementChange(Agreement before, Agreement after, DateOnly? effectiveDate, ClaimsPrincipal user, bool isBySite, Func<CancellationToken, Task<AgreementChangeOutcome>> outcome)
    {
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(outcome);

        Before = before;
        After = after;
        EffectiveDate = effectiveDate;
        User = user;
        IsBySite = isBySite;
        _outcome = outcome;
    }

    /// <summary>
    /// Gets the agreement as it is stored; <see langword="null"/> for one that comes into force: a draft that is activated or
    /// signed, one that is added so, or a renewal (its <see cref="Agreement.ParentAgreementId"/>).
    /// </summary>
    public Agreement Before { get; }

    /// <summary>
    /// Gets the agreement as it would be saved.
    /// </summary>
    public Agreement After { get; }

    /// <summary>
    /// Gets the day someone said the change takes effect, in the agreement's time zone; <see langword="null"/> when nobody
    /// did, so that it is today.
    /// </summary>
    public DateOnly? EffectiveDate { get; }

    /// <summary>
    /// Gets who changes it: the user of the request, or whoever an import runs for. It is never <see langword="null"/>, and
    /// nobody signed in when no one is, as in a background task, which has a request of nobody.
    /// </summary>
    public ClaimsPrincipal User { get; }

    /// <summary>
    /// Gets a value indicating whether the site itself changes it, by what someone who may set it up agreed before: the hourly
    /// task that renews agreements, and a workflow or a recipe that runs with nobody signed in. It needs no permission. That
    /// nobody is signed in doesn't say so.
    /// </summary>
    public bool IsBySite { get; }

    /// <summary>
    /// Works out what the agreement would come to up to today with and without the change. Nothing is saved. It reads the
    /// usage of the agreement, so ask for it only when it matters.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Copies of the agreement.</returns>
    public Task<AgreementChangeOutcome> GetOutcomeAsync(CancellationToken cancellationToken = default)
        => _outcome(cancellationToken);
}

/// <summary>
/// An agreement with and without a change, as if both were looked at this evening: every period up to today is closed, the
/// running one with what was used of it so far.
/// </summary>
public sealed class AgreementChangeOutcome
{
    /// <summary>
    /// Gets or sets the agreement without the change; <see langword="null"/> when it wasn't in force.
    /// </summary>
    public Agreement Before { get; set; }

    /// <summary>
    /// Gets or sets the agreement with it.
    /// </summary>
    public Agreement After { get; set; }

    /// <summary>
    /// Gets or sets the amendment the save would leave; <see langword="null"/> when it would leave none.
    /// </summary>
    public AgreementAmendment Amendment { get; set; }
}
