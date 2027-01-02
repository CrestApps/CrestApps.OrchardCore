using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Expenses.Workflows;

internal sealed class AddMileageRateTaskSchema : ExpensesTaskSchema
{
    public override string Name => nameof(AddMileageRateTask);

    protected override string DisplayText => "Add Mileage Rate";

    protected override string Description => "Adds a mileage rate that takes effect on a day.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        =>
        [
            ("RateName", Text("The rate's name.")),
            ("Rate", Text("The amount per unit of distance.")),
            ("Currency", Text("The currency, such as USD.")),
            ("EffectiveFrom", Text("The first day, yyyy-MM-dd.")),
        ];
}
