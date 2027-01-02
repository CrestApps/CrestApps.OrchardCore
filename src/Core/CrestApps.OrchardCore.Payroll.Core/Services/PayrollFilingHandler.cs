using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Stamps filings; a filed filing never changes again except to be marked amended.
/// </summary>
public sealed class PayrollFilingHandler : CatalogEntryHandlerBase<PayrollFiling>
{
    /// <summary>
    /// The member of an exported filing that says that what is about one person was left out of its schedules and
    /// corrections.
    /// </summary>
    public const string PartialMember = "Partial";

    private readonly IClock _clock;

    // The filed filings an update would have changed: not applied, and refused when they are checked.
    private readonly HashSet<PayrollFiling> _refused = new(ReferenceEqualityComparer.Instance);

    internal readonly IStringLocalizer S;

    /// <summary>Initializes a new instance of the <see cref="PayrollFilingHandler"/> class.</summary>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PayrollFilingHandler(IClock clock, IStringLocalizer<PayrollFilingHandler> stringLocalizer)
    {
        _clock = clock;
        S = stringLocalizer;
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
        if (context.Data is JsonObject data)
        {
            if (context.Model.Status != PayrollFilingStatus.Draft && Changes(context.Model, data))
            {
                _refused.Add(context.Model);

                return Task.CompletedTask;
            }

            Apply(context.Model, data);
        }

        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task ValidatingAsync(ValidatingContext<PayrollFiling> context, CancellationToken cancellationToken = default)
    {
        if (_refused.Contains(context.Model))
        {
            context.Result.Fail(new ValidationResult(S["The filing {0} of {1} was filed, so it can't be changed: prepare an amendment.", context.Model.Form, context.Model.Period], [nameof(PayrollFiling.Status)]));
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Gets whether a schedule is about one person, which an export without sensitive data leaves out.
    /// </summary>
    /// <param name="schedule">The schedule.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsOfOnePerson(PayrollFilingSchedule schedule)
        => !string.IsNullOrEmpty(schedule?.ProfileId) || !string.IsNullOrEmpty(schedule?.StaffMemberId) || !string.IsNullOrEmpty(schedule?.Subject);

    /// <summary>
    /// Gets whether a typed amount is about one person, which an export without sensitive data leaves out.
    /// </summary>
    /// <param name="correction">The amount.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsOfOnePerson(PayrollFilingCorrection correction)
        => !string.IsNullOrEmpty(correction?.ProfileId);

    // Whether the JSON changes a filing that was filed, other than to say that a later one amends it.
    private static bool Changes(PayrollFiling filing, JsonObject data)
    {
        var before = CatalogDeploymentSerializer.Export(filing);
        var after = before.Deserialize<PayrollFiling>(CatalogDeploymentSerializer.Options);

        Apply(after, data);

        if (filing.Status == PayrollFilingStatus.Filed && after.Status == PayrollFilingStatus.Amended)
        {
            after.Status = filing.Status;
        }

        return !JsonNode.DeepEquals(before, CatalogDeploymentSerializer.Export(after));
    }

    private static void Apply(PayrollFiling filing, JsonObject data)
    {
        List<PayrollFilingPerson> people = [.. filing.People ?? []];
        List<PayrollFilingSchedule> schedules = [.. filing.Schedules ?? []];
        List<PayrollFilingCorrection> corrections = [.. filing.Corrections ?? []];

        CatalogDeploymentSerializer.Populate(filing, data);
        KeepTaxIdHashes(filing.People, people);

        if (data[PartialMember] is JsonValue marker && marker.TryGetValue<bool>(out var partial) && partial)
        {
            filing.Schedules = Merge(schedules, filing.Schedules, IsOfOnePerson);
            filing.Corrections = Merge(corrections, filing.Corrections, IsOfOnePerson);
        }
    }

    // What the filing had about one person stays where it was; the entries of the import take the places of the others.
    private static List<T> Merge<T>(List<T> before, IEnumerable<T> imported, Func<T, bool> isOfOnePerson)
    {
        var others = new Queue<T>((imported ?? []).Where(entry => !isOfOnePerson(entry)));
        var merged = new List<T>();

        foreach (var entry in before)
        {
            if (isOfOnePerson(entry))
            {
                merged.Add(entry);
            }
            else if (others.TryDequeue(out var other))
            {
                merged.Add(other);
            }
        }

        return [.. merged, .. others];
    }

    // An export never has the hash of a tax id, so importing it again keeps the one the same person's statement had. A
    // number of which only hidden digits changed looks the same here: prepare the filing again to take it from the profile.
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
