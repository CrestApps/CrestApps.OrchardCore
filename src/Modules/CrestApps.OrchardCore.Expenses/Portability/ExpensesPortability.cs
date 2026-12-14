using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Expenses.Core.Services;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Expenses.Portability;

/// <summary>
/// The entry names of the Expenses recipe steps.
/// </summary>
internal static class ExpensesRecipeEntries
{
    public const string Categories = "Categories";

    public const string Policies = "Policies";

    public const string MileageRates = "MileageRates";

    public const string Reports = "Reports";

    public static string Text(JsonObject data, string name)
        => data[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    public static JsonSchemaBuilder Entries(string description, params (string Name, JsonSchemaBuilder Schema)[] properties)
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Array)
            .Items(new JsonSchemaBuilder()
                .Type(SchemaValueType.Object)
                .Properties([("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The id; omit it to match by name or create one.")), .. properties])
                .AdditionalProperties(true))
            .Description(description);

    public static JsonSchemaBuilder String(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description(description);

    public static JsonSchemaBuilder Number(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Number | SchemaValueType.Null).Description(description);

    public static JsonSchemaBuilder Boolean(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description(description);
}

/// <summary>
/// Creates or updates expense categories, matched by <c>ItemId</c>, else by <c>Name</c>.
/// </summary>
internal sealed class ExpenseCategoriesRecipeStep : CatalogRecipeStep<ExpenseCategory>
{
    private readonly ExpenseCategoryStore _store;

    public ExpenseCategoriesRecipeStep(ICatalogManager<ExpenseCategory> manager, ExpenseCategoryStore store)
        : base(ExpensesConstants.RecipeSteps.Categories, ExpensesRecipeEntries.Categories, manager)
    {
        _store = store;
    }

    protected override async ValueTask<ExpenseCategory> FindExistingAsync(string id, JsonObject data)
        => !string.IsNullOrEmpty(id) && await Manager.FindByIdAsync(id) is { } category
            ? category
            : await _store.FindByNameAsync(ExpensesRecipeEntries.Text(data, nameof(ExpenseCategory.Name)));
}

/// <summary>
/// Creates or updates expense policies, matched by <c>ItemId</c>.
/// </summary>
internal sealed class ExpensePoliciesRecipeStep : CatalogRecipeStep<ExpensePolicy>
{
    public ExpensePoliciesRecipeStep(ICatalogManager<ExpensePolicy> manager)
        : base(ExpensesConstants.RecipeSteps.Policies, ExpensesRecipeEntries.Policies, manager)
    {
    }
}

/// <summary>
/// Creates or updates mileage rates, matched by <c>ItemId</c>.
/// </summary>
internal sealed class MileageRatesRecipeStep : CatalogRecipeStep<MileageRate>
{
    public MileageRatesRecipeStep(ICatalogManager<MileageRate> manager)
        : base(ExpensesConstants.RecipeSteps.MileageRates, ExpensesRecipeEntries.MileageRates, manager)
    {
    }
}

/// <summary>
/// Creates or updates expense reports with their items, matched by <c>ItemId</c>.
/// </summary>
internal sealed class ExpenseReportsRecipeStep : CatalogRecipeStep<ExpenseReport>
{
    public ExpenseReportsRecipeStep(ICatalogManager<ExpenseReport> manager)
        : base(ExpensesConstants.RecipeSteps.Reports, ExpensesRecipeEntries.Reports, manager)
    {
    }
}

/// <summary>The schema of the <c>ExpenseCategories</c> recipe step.</summary>
internal sealed class ExpenseCategoriesRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => ExpensesConstants.RecipeSteps.Categories;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (ExpensesRecipeEntries.Categories, ExpensesRecipeEntries.Entries(
                    "The expense categories to create or update by id or name.",
                    ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name, such as Travel.")),
                    ("Description", ExpensesRecipeEntries.String("What the category is for.")),
                    ("Kind", new JsonSchemaBuilder().Enum("Standard", "Mileage", "PerDiem").Description("Standard (an amount), Mileage (a distance at the mileage rate) or PerDiem (days at the daily allowance).")),
                    ("GlCode", ExpensesRecipeEntries.String("The ledger account the category posts to.")),
                    ("TaxCategoryCode", ExpensesRecipeEntries.String("The tax category, for tax reporting.")),
                    ("BillableByDefault", ExpensesRecipeEntries.Boolean("Whether new expenses of the category are billable.")),
                    ("ReceiptRequiredAbove", ExpensesRecipeEntries.Number("The amount above which a receipt is needed.")),
                    ("DailyAllowance", ExpensesRecipeEntries.Number("The amount per day of a per diem category.")),
                    ("MarkupPercent", ExpensesRecipeEntries.Number("The percent added to the cost when the expense is billed to a customer.")),
                    ("Enabled", ExpensesRecipeEntries.Boolean("Whether people can choose it.")))),
            ],
            [ExpensesRecipeEntries.Categories]);
}

/// <summary>The schema of the <c>ExpensePolicies</c> recipe step.</summary>
internal sealed class ExpensePoliciesRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => ExpensesConstants.RecipeSteps.Policies;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (ExpensesRecipeEntries.Policies, ExpensesRecipeEntries.Entries(
                    "The expense policies to create or update by id.",
                    ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name.")),
                    ("Description", ExpensesRecipeEntries.String("What the policy is for.")),
                    ("CategoryId", ExpensesRecipeEntries.String("The category it applies to; empty for every category.")),
                    ("RoleNames", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The roles it applies to; empty for everyone.")),
                    ("LimitPerItem", ExpensesRecipeEntries.Number("The most one expense may be, in the base currency.")),
                    ("LimitPerDay", ExpensesRecipeEntries.Number("The most a day's expenses of the category may come to.")),
                    ("ReceiptRequiredAbove", ExpensesRecipeEntries.Number("The amount above which a receipt is needed.")),
                    ("AllowedCurrencies", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The currencies allowed; empty for any.")),
                    ("Enabled", ExpensesRecipeEntries.Boolean("Whether the policy applies.")))),
            ],
            [ExpensesRecipeEntries.Policies]);
}

/// <summary>The schema of the <c>MileageRates</c> recipe step.</summary>
internal sealed class MileageRatesRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => ExpensesConstants.RecipeSteps.MileageRates;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (ExpensesRecipeEntries.MileageRates, ExpensesRecipeEntries.Entries(
                    "The mileage rates to create or update by id.",
                    ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name.")),
                    ("EffectiveFrom", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.Date).Description("The first day it applies, yyyy-MM-dd.")),
                    ("RatePerUnit", new JsonSchemaBuilder().Type(SchemaValueType.Number).Description("The amount per unit of distance.")),
                    ("Unit", ExpensesRecipeEntries.String("The unit of distance, such as km or mi.")),
                    ("Currency", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(3).MaxLength(3).Description("The currency of the rate.")))),
            ],
            [ExpensesRecipeEntries.MileageRates]);
}

/// <summary>The schema of the <c>ExpenseReports</c> recipe step.</summary>
internal sealed class ExpenseReportsRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => ExpensesConstants.RecipeSteps.Reports;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (ExpensesRecipeEntries.Reports, ExpensesRecipeEntries.Entries(
                    "The expense reports to create or update by id, with their items.",
                    ("Number", ExpensesRecipeEntries.String("The number, such as EXP-00042.")),
                    ("Title", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The title.")),
                    ("UserId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The user who spent the money.")),
                    ("UserName", ExpensesRecipeEntries.String("The user's name.")),
                    ("Status", new JsonSchemaBuilder().Enum("Draft", "Submitted", "Approved", "Rejected", "Reimbursed").Description("Where the report stands.")),
                    ("Currency", ExpensesRecipeEntries.String("The currency its items are converted to.")),
                    ("Items", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.Object).AdditionalProperties(true)).Description("The expenses: Id, Date, CategoryId, Description, Merchant, Quantity, Amount, Currency, ExchangeRate, ConvertedAmount, PaymentMethod, AccountId, AgreementId, ProjectId, Billable, Justification and Status.")))),
            ],
            [ExpensesRecipeEntries.Reports]);
}

/// <summary>Exports every expense category.</summary>
public sealed class ExpenseCategoriesDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ExpenseCategoriesDeploymentStep>("Expenses");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ExpenseCategoriesDeploymentStep>("Expense categories");

    /// <inheritdoc/>
    public override string Name => ExpensesConstants.RecipeSteps.Categories;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>Exports every expense policy.</summary>
public sealed class ExpensePoliciesDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ExpensePoliciesDeploymentStep>("Expenses");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ExpensePoliciesDeploymentStep>("Expense policies");

    /// <inheritdoc/>
    public override string Name => ExpensesConstants.RecipeSteps.Policies;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>Exports every mileage rate.</summary>
public sealed class MileageRatesDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<MileageRatesDeploymentStep>("Expenses");
    private static readonly LocalizationSource _title = LocalizationSource.Create<MileageRatesDeploymentStep>("Mileage rates");

    /// <inheritdoc/>
    public override string Name => ExpensesConstants.RecipeSteps.MileageRates;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>Exports every expense report with its items.</summary>
public sealed class ExpenseReportsDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ExpenseReportsDeploymentStep>("Expenses");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ExpenseReportsDeploymentStep>("Expense reports");

    /// <inheritdoc/>
    public override string Name => ExpensesConstants.RecipeSteps.Reports;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

internal sealed class ExpenseCategoriesDeploymentSource : CatalogDeploymentSource<ExpenseCategoriesDeploymentStep, ExpenseCategory>
{
    public ExpenseCategoriesDeploymentSource(ICatalogManager<ExpenseCategory> manager)
        : base(ExpensesRecipeEntries.Categories, manager)
    {
    }
}

internal sealed class ExpensePoliciesDeploymentSource : CatalogDeploymentSource<ExpensePoliciesDeploymentStep, ExpensePolicy>
{
    public ExpensePoliciesDeploymentSource(ICatalogManager<ExpensePolicy> manager)
        : base(ExpensesRecipeEntries.Policies, manager)
    {
    }
}

internal sealed class MileageRatesDeploymentSource : CatalogDeploymentSource<MileageRatesDeploymentStep, MileageRate>
{
    public MileageRatesDeploymentSource(ICatalogManager<MileageRate> manager)
        : base(ExpensesRecipeEntries.MileageRates, manager)
    {
    }
}

internal sealed class ExpenseReportsDeploymentSource : CatalogDeploymentSource<ExpenseReportsDeploymentStep, ExpenseReport>
{
    public ExpenseReportsDeploymentSource(ICatalogManager<ExpenseReport> manager)
        : base(ExpensesRecipeEntries.Reports, manager)
    {
    }
}

internal sealed class ExpenseCategoriesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(ExpenseCategoriesDeploymentStep);

    protected override string DisplayText => "Expense categories";

    protected override string Description => "Exports every expense category.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}

internal sealed class ExpensePoliciesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(ExpensePoliciesDeploymentStep);

    protected override string DisplayText => "Expense policies";

    protected override string Description => "Exports every expense policy.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}

internal sealed class MileageRatesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(MileageRatesDeploymentStep);

    protected override string DisplayText => "Mileage rates";

    protected override string Description => "Exports every mileage rate.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}

internal sealed class ExpenseReportsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(ExpenseReportsDeploymentStep);

    protected override string DisplayText => "Expense reports";

    protected override string Description => "Exports every expense report with its items.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
