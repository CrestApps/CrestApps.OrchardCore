using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Payroll.Deployments;

/// <summary>
/// Exports the tax deposits and filings of the employers the user may export.
/// </summary>
public sealed class PayrollFilingsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<PayrollFilingsDeploymentStep>("Payroll");
    private static readonly LocalizationSource _title = LocalizationSource.Create<PayrollFilingsDeploymentStep>("Tax deposits and filings");

    /// <inheritdoc />
    public static string Name => PayrollConstants.FilingsRecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;

    /// <summary>
    /// Gets or sets whether each filing's people (names, addresses and wage statements) are written; only for a user
    /// who may see full tax ids.
    /// </summary>
    public bool IncludeSensitiveData { get; set; }
}

/// <summary>
/// The editor of the tax deposits and filings step.
/// </summary>
public class PayrollFilingsDeploymentStepViewModel
{
    public bool IncludeSensitiveData { get; set; }
}

internal sealed class PayrollFilingsDeploymentSource : DeploymentSourceBase<PayrollFilingsDeploymentStep>
{
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web) { PropertyNamingPolicy = null, Converters = { new JsonStringEnumConverter() } };

    private readonly ITaxDepositManager _deposits;
    private readonly IPayrollFilingManager _filings;
    private readonly IEmployerManager _employers;
    private readonly IPayrollScopeService _scope;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    public PayrollFilingsDeploymentSource(
        ITaxDepositManager deposits,
        IPayrollFilingManager filings,
        IEmployerManager employers,
        IPayrollScopeService scope,
        IHttpContextAccessor httpContextAccessor,
        INotifier notifier,
        IHtmlLocalizer<PayrollFilingsDeploymentSource> htmlLocalizer)
    {
        _deposits = deposits;
        _filings = filings;
        _employers = employers;
        _scope = scope;
        _httpContextAccessor = httpContextAccessor;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    protected override async Task ProcessAsync(PayrollFilingsDeploymentStep step, DeploymentPlanResult result)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        // Rule B: payroll records leave only for a user who may export them; without a user, nothing is written.
        if (user?.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var scope = await _scope.GetScopeAsync(user, PayrollPermissions.ExportPayrollData);

        if (scope.IsEmpty)
        {
            await _notifier.WarningAsync(H["The tax deposits and filings were left out of the plan: you may not export payroll data."]);

            return;
        }

        var deposits = new JsonArray();

        foreach (var employer in await _employers.GetAllAsync())
        {
            if (!scope.All && !scope.EmployerIds.Contains(employer.ItemId))
            {
                continue;
            }

            foreach (var deposit in await _deposits.ListAsync(employer.ItemId, DateOnly.MinValue, DateOnly.MaxValue))
            {
                deposits.Add(JsonSerializer.SerializeToNode(deposit, _options));
            }
        }

        var filings = new JsonArray();

        foreach (var filing in await _filings.ListByEmployersAsync(scope.All ? null : [.. scope.EmployerIds]))
        {

            // What is about one person is personal data: only with Include sensitive data, by one who may see tax ids.
            filings.Add(Export(filing, step.IncludeSensitiveData && await _scope.AuthorizeAsync(user, PayrollPermissions.ViewTaxIds, filing.EmployerId)));
        }

        result.Steps.Add(new JsonObject
        {
            ["name"] = PayrollConstants.TaxDepositsRecipeStepName,
            [TaxDepositsRecipeStep.EntriesName] = deposits,
        });
        result.Steps.Add(new JsonObject
        {
            ["name"] = PayrollConstants.FilingsRecipeStepName,
            [PayrollFilingsRecipeStep.EntriesName] = filings,
        });
    }

    // A filing as it is exported. The hash of a tax id never is: another site has another key.
    private static JsonObject Export(PayrollFiling filing, bool withPeople)
    {
        var node = JsonSerializer.SerializeToNode(filing, _options)!.AsObject();

        node.Remove(nameof(PayrollFiling.Period));

        if (withPeople)
        {
            foreach (var person in node[nameof(PayrollFiling.People)]?.AsArray() ?? [])
            {
                person?.AsObject().Remove(nameof(PayrollFilingPerson.TaxIdHash));
            }

            return node;
        }

        // Corrected slips and typed amounts are people's too, and the notes name them. The filing says that it is partial, so
        // importing it over the same one keeps what was left out.
        node.Remove(nameof(PayrollFiling.People));
        node.Remove(nameof(PayrollFiling.Notes));
        node[nameof(PayrollFiling.Schedules)] = JsonSerializer.SerializeToNode((filing.Schedules ?? []).Where(schedule => !PayrollFilingHandler.IsOfOnePerson(schedule)), _options);
        node[nameof(PayrollFiling.Corrections)] = JsonSerializer.SerializeToNode((filing.Corrections ?? []).Where(correction => !PayrollFilingHandler.IsOfOnePerson(correction)), _options);
        node[PayrollFilingHandler.PartialMember] = true;

        return node;
    }
}

internal sealed class PayrollFilingsDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, PayrollFilingsDeploymentStep>
{
    private static readonly LocalizationSource _taxDepositsAndFilingsSource = LocalizationSource.Create<PayrollFilingsDeploymentStepDisplayDriver>("Tax deposits and filings");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    public PayrollFilingsDeploymentStepDisplayDriver(IHttpContextAccessor httpContextAccessor, IAuthorizationService authorizationService, IStringLocalizer<PayrollFilingsDeploymentStepDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(PayrollFilingsDeploymentStep step, BuildDisplayContext context)
        => CombineAsync(
            View("PayrollFilingsDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("PayrollFilingsDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));

    public override IDisplayResult Edit(PayrollFilingsDeploymentStep step, BuildEditorContext context)
        => Initialize<PayrollFilingsDeploymentStepViewModel>("PayrollFilingsDeploymentStep_Fields_Edit", model => model.IncludeSensitiveData = step.IncludeSensitiveData).Location(l => l.Zone("Content", "1").Card(_taxDepositsAndFilingsSource, "10"));

    public override async Task<IDisplayResult> UpdateAsync(PayrollFilingsDeploymentStep step, UpdateEditorContext context)
    {
        var model = new PayrollFilingsDeploymentStepViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var user = _httpContextAccessor.HttpContext?.User;

        if (!await _authorizationService.AuthorizeAsync(user, PayrollPermissions.ExportPayrollData))
        {
            context.Updater.ModelState.AddModelError(Prefix, S["Only a user who may export payroll data for every employer can add this step."]);
        }
        else if (model.IncludeSensitiveData && !await _authorizationService.AuthorizeAsync(user, PayrollPermissions.ViewTaxIds))
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.IncludeSensitiveData), S["Only a user who may see full tax ids can export people's wage statements."]);
        }
        else
        {
            step.IncludeSensitiveData = model.IncludeSensitiveData;
        }

        return Edit(step, context);
    }
}

internal sealed class PayrollFilingsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(PayrollFilingsDeploymentStep);

    protected override string DisplayText => "Tax deposits and filings";

    protected override string Description => "Exports the tax deposits and filings of the employers the user may export. People's wage statements only with IncludeSensitiveData.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [("IncludeSensitiveData", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether each filing's people (names, addresses and wage statements) are written."))];
}

/// <summary>
/// Imports tax deposits, matched by id. A deposit of an employer the site doesn't have is refused.
/// </summary>
internal sealed class TaxDepositsRecipeStep : CatalogRecipeStep<TaxDeposit>
{
    public const string EntriesName = "Deposits";

    private readonly IEmployerManager _employers;

    internal readonly IStringLocalizer S;

    public TaxDepositsRecipeStep(ITaxDepositManager manager, IEmployerManager employers, IStringLocalizer<TaxDepositsRecipeStep> stringLocalizer)
        : base(PayrollConstants.TaxDepositsRecipeStepName, EntriesName, manager)
    {
        _employers = employers;
        S = stringLocalizer;
    }

    protected override async ValueTask<ValidationResultDetails> ValidateAsync(TaxDeposit entry)
    {
        var result = await base.ValidateAsync(entry);

        if (!string.IsNullOrEmpty(entry.EmployerId) && await _employers.FindByIdAsync(entry.EmployerId) is null)
        {
            result.Fail(new ValidationResult(S["The tax deposit {0} is of an employer this site doesn't have ({1}): import the employers first.", entry.ItemId, entry.EmployerId], [nameof(TaxDeposit.EmployerId)]));
        }

        return result;
    }
}

/// <summary>
/// Imports filings, matched by id, or by employer, form and period without one. A second filing of a form and period is
/// refused, unless one of the two amends the other, and so is one of an employer the site doesn't have.
/// </summary>
internal sealed class PayrollFilingsRecipeStep : CatalogRecipeStep<PayrollFiling>
{
    public const string EntriesName = "Filings";

    private readonly IPayrollFilingManager _filings;
    private readonly IEmployerManager _employers;

    internal readonly IStringLocalizer S;

    public PayrollFilingsRecipeStep(IPayrollFilingManager manager, IEmployerManager employers, IStringLocalizer<PayrollFilingsRecipeStep> stringLocalizer)
        : base(PayrollConstants.FilingsRecipeStepName, EntriesName, manager)
    {
        _filings = manager;
        _employers = employers;
        S = stringLocalizer;
    }

    protected override async ValueTask<PayrollFiling> FindExistingAsync(string id, JsonObject data)
    {
        if (!string.IsNullOrEmpty(id))
        {
            return await base.FindExistingAsync(id, data);
        }

        var described = data.Deserialize<PayrollFiling>(CatalogDeploymentSerializer.Options);

        return described.Status != PayrollFilingStatus.Amended && await FindCurrentAsync(described) is { } current && string.Equals(current.AmendsId ?? string.Empty, described.AmendsId ?? string.Empty, StringComparison.Ordinal)
            ? current
            : null;
    }

    protected override async ValueTask<ValidationResultDetails> ValidateAsync(PayrollFiling entry)
    {
        var result = await base.ValidateAsync(entry);

        if (!string.IsNullOrEmpty(entry.EmployerId) && await _employers.FindByIdAsync(entry.EmployerId) is null)
        {
            result.Fail(new ValidationResult(S["The filing {0} of {1} is of an employer this site doesn't have ({2}): import the employers first.", entry.Form, entry.Period, entry.EmployerId], [nameof(PayrollFiling.EmployerId)]));
        }

        if (await IsSecondAsync(entry))
        {
            result.Fail(new ValidationResult(S["The employer already has a filing {0} of {1} under another id.", entry.Form, entry.Period], [nameof(PayrollFiling.Form)]));
        }

        return result;
    }

    // Whether the import adds a filing to a period that has one, or moves one there. One the site already has where it is
    // stays, and so do several amendments of one filing, which the site lets a user start.
    private async ValueTask<bool> IsSecondAsync(PayrollFiling entry)
    {
        if (entry.Status == PayrollFilingStatus.Amended || string.IsNullOrEmpty(entry.EmployerId) || string.IsNullOrEmpty(entry.Form))
        {
            return false;
        }

        if (await _filings.FindByIdAsync(entry.ItemId) is { } stored
            && stored.Status != PayrollFilingStatus.Amended
            && PayrollFilingAmendments.MayAmend(entry, stored)
            && string.Equals(stored.AmendsId ?? string.Empty, entry.AmendsId ?? string.Empty, StringComparison.Ordinal))
        {
            return false;
        }

        if (await _filings.FindAmendedAsync(entry) is not null)
        {
            return false;
        }

        return (await _filings.ListByEmployersAsync([entry.EmployerId])).Any(other => other.Status != PayrollFilingStatus.Amended
            && other.ItemId != entry.ItemId
            && PayrollFilingAmendments.MayAmend(entry, other)
            && other.AmendsId != entry.ItemId
            && (string.IsNullOrEmpty(entry.AmendsId) || other.AmendsId != entry.AmendsId));
    }

    private async ValueTask<PayrollFiling> FindCurrentAsync(PayrollFiling filing)
        => string.IsNullOrEmpty(filing.EmployerId) || string.IsNullOrEmpty(filing.Form) ? null : await _filings.FindCurrentAsync(filing.EmployerId, filing.Form, filing.Year, filing.Quarter);
}

/// <summary>
/// Describes the "PayrollTaxDeposits" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class TaxDepositsRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => PayrollConstants.TaxDepositsRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        static JsonSchemaBuilder Text(string description)
            => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description(description);

        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(PayrollConstants.TaxDepositsRecipeStepName).Description("Recipe step discriminator. Must be 'PayrollTaxDeposits'.")),
                (TaxDepositsRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Description("The tax deposits to create, or update by id.")
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", Text("The deposit's 26-character id.")),
                            ("EmployerId", Text("The employer.")),
                            ("Jurisdiction", Text("The jurisdiction deposited to, such as US.")),
                            ("Group", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Withholding", "FarmWithholding", "Unemployment", "NonPayrollWithholding")),
                            ("Agency", Text("The code of the agency when its taxes are a liability of their own, such as US-CO-FAMLI.")),
                            ("PeriodStart", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.Date).Description("The first day of the period paid.")),
                            ("PeriodEnd", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.Date).Description("The last day of the period paid.")),
                            ("Amount", new JsonSchemaBuilder().Type(SchemaValueType.Number).Description("The amount deposited.")),
                            ("PaidOn", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.Date).Description("The day it was deposited.")),
                            ("Reference", Text("The agency's confirmation number.")))
                        .Required("EmployerId", "Jurisdiction", "PeriodStart", "PeriodEnd", "Amount", "PaidOn")
                        .AdditionalProperties(true))))
            .Required("name", TaxDepositsRecipeStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }
}

/// <summary>
/// Describes the "PayrollFilings" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class PayrollFilingsRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => PayrollConstants.FilingsRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        static JsonSchemaBuilder Text(string description)
            => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description(description);

        var boxes = new JsonSchemaBuilder().Type(SchemaValueType.Object).AdditionalProperties(new JsonSchemaBuilder().Type(SchemaValueType.Number));

        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(PayrollConstants.FilingsRecipeStepName).Description("Recipe step discriminator. Must be 'PayrollFilings'.")),
                (PayrollFilingsRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Description("The filings to create, or update by id.")
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", Text("The filing's 26-character id. Without one, the employer's current filing of the form and period is updated.")),
                            ("EmployerId", Text("The employer.")),
                            ("Form", Text("The form, such as US-941 or US-W2.")),
                            ("Year", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("The year the filing is for.")),
                            ("Quarter", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("1 to 4 for a quarterly form, 0 for a year.")),
                            ("Status", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Draft", "Filed", "Amended").Description("Draft (prepared and open to preparing again), Filed (never changed again) or Amended (corrected by a later filing). Defaults to Draft.")),
                            ("Boxes", boxes.Description("The form's boxes, by number.")),
                            ("People", new JsonSchemaBuilder().Type(SchemaValueType.Array).Description("Each person's statement of a form that has one per person, such as a wage statement.").Items(new JsonSchemaBuilder().Type(SchemaValueType.Object).Properties(
                                ("StaffMemberId", Text("The staff member.")),
                                ("ProfileId", Text("The pay profile.")),
                                ("Name", Text("The name as printed.")),
                                ("Address", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The address lines as printed.")),
                                ("TaxIdHint", Text("The last characters of the tax id.")),
                                ("Jurisdiction", Text("The jurisdiction the statement is for, when a person has one statement per jurisdiction, such as a T4 slip per province.")),
                                ("Boxes", boxes),
                                ("JurisdictionAmounts", new JsonSchemaBuilder().Type(SchemaValueType.Array).Description("The wages and income tax of each jurisdiction below the country on the statement, such as a W-2's state and local boxes (15 to 20).").Items(new JsonSchemaBuilder().Type(SchemaValueType.Object).Properties(
                                    ("Jurisdiction", Text("The jurisdiction, such as US-MI or US-MI-DETROIT.")),
                                    ("LocalCode", Text("The code of the place within a jurisdiction that has many, such as 0203 for an Ohio school district.")),
                                    ("Name", Text("The jurisdiction's name as printed.")),
                                    ("AccountId", Text("The employer's account id with the jurisdiction.")),
                                    ("Wages", new JsonSchemaBuilder().Type(SchemaValueType.Number).Description("The wages taxed by the jurisdiction.")),
                                    ("Tax", new JsonSchemaBuilder().Type(SchemaValueType.Number).Description("The income tax withheld for the jurisdiction.")),
                                    ("Taxes", new JsonSchemaBuilder().Type(SchemaValueType.Array | SchemaValueType.Null).Description("Each tax the person paid the state, for a state's file that asks for more than the income tax.").Items(new JsonSchemaBuilder().Type(SchemaValueType.Object).Properties(
                                        ("TaxCode", Text("The tax's code, such as US-OR-STT.")),
                                        ("Wages", new JsonSchemaBuilder().Type(SchemaValueType.Number).Description("The wages the tax is on.")),
                                        ("Tax", new JsonSchemaBuilder().Type(SchemaValueType.Number).Description("The tax.")))
                                        .AdditionalProperties(true))))
                                    .AdditionalProperties(true)))))),
                            ("FiledOn", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.Date).Description("The day it was filed.")),
                            ("Reference", Text("The agency's confirmation number.")),
                            ("AmendsId", Text("The filing this one corrects.")),
                            (PayrollFilingHandler.PartialMember, new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("True when what is about one person was left out of Schedules and Corrections: an update keeps those the filing has.")))
                        .Required("EmployerId", "Form", "Year")
                        .AdditionalProperties(true))))
            .Required("name", PayrollFilingsRecipeStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }
}
