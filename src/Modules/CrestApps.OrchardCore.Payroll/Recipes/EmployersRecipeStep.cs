using System.Text.Json.Nodes;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;

namespace CrestApps.OrchardCore.Payroll.Recipes;

/// <summary>
/// Imports employers, matched by id and then by name.
/// </summary>
internal sealed class EmployersRecipeStep : CatalogRecipeStep<Employer>
{
    public const string EntriesName = "Employers";

    private readonly EmployerStore _store;
    private readonly PayrollActivities _activities;

    public EmployersRecipeStep(IEmployerManager manager, EmployerStore store, PayrollActivities activities)
        : base(PayrollConstants.EmployersRecipeStepName, EntriesName, manager)
    {
        _store = store;
        _activities = activities;
    }

    // An exception keeps who recorded it on the site it comes from, so the import itself is recorded.
    protected override async ValueTask<ValidationResultDetails> ValidateAsync(Employer entry)
    {
        var result = await base.ValidateAsync(entry);

        if (result.Succeeded && entry.TaxExceptions is { Count: > 0 } exceptions)
        {
            await _activities.TellAsync(new PayrollActivity
            {
                Kind = PayrollActivityKind.TaxExceptionsImported,
                RecordId = entry.ItemId,
                EmployerId = entry.ItemId,
                Detail = string.Join("; ", exceptions.Select(exception => $"{exception.TaxCode ?? exception.Jurisdiction}, recorded by {exception.RecordedBy}")),
            });
        }

        return result;
    }

    protected override async ValueTask<Employer> FindExistingAsync(string id, JsonObject data)
    {
        if (await base.FindExistingAsync(id, data) is { } byId)
        {
            return byId;
        }

        var name = data["Name"]?.GetValue<string>();

        return string.IsNullOrWhiteSpace(name) ? null : await _store.FindByNameAsync(name);
    }
}
