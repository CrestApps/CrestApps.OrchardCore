using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Stamps filings; a filed filing never changes again except to be marked amended.
/// </summary>
public sealed class PayrollFilingHandler : CatalogEntryHandlerBase<PayrollFiling>
{
    private readonly IClock _clock;

    /// <summary>Initializes a new instance of the <see cref="PayrollFilingHandler"/> class.</summary>
    /// <param name="clock">The clock.</param>
    public PayrollFilingHandler(IClock clock)
    {
        _clock = clock;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<PayrollFiling> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task InitializedAsync(InitializedContext<PayrollFiling> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<PayrollFiling> context, CancellationToken cancellationToken = default)
    {
        List<PayrollFilingPerson> people = [.. context.Model.People ?? []];

        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        KeepTaxIdHashes(context.Model.People, people);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    // An export never has the hash of a tax id, so importing it again keeps the one the same person's statement had.
    private static void KeepTaxIdHashes(IEnumerable<PayrollFilingPerson> people, List<PayrollFilingPerson> before)
    {
        foreach (var person in (people ?? []).Where(person => person is not null && string.IsNullOrEmpty(person.TaxIdHash)))
        {
            person.TaxIdHash = before.Find(earlier => string.Equals(earlier?.ProfileId, person.ProfileId, StringComparison.Ordinal)
                && string.Equals(earlier.StaffMemberId, person.StaffMemberId, StringComparison.Ordinal)
                && string.Equals(earlier.TaxIdHint, person.TaxIdHint, StringComparison.Ordinal))?.TaxIdHash;
        }
    }
}
