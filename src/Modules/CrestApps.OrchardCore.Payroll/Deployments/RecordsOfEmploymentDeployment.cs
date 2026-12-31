using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Payroll.Deployments;

/// <summary>
/// Exports the records of employment of the employers the user may export.
/// </summary>
public sealed class RecordsOfEmploymentDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<RecordsOfEmploymentDeploymentStep>("Payroll");
    private static readonly LocalizationSource _title = LocalizationSource.Create<RecordsOfEmploymentDeploymentStep>("Records of employment");

    /// <inheritdoc />
    public static string Name => PayrollConstants.RecordsOfEmploymentRecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}

internal sealed class RecordsOfEmploymentDeploymentSource : DeploymentSourceBase<RecordsOfEmploymentDeploymentStep>
{
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web) { PropertyNamingPolicy = null, Converters = { new JsonStringEnumConverter() } };

    private readonly IRecordOfEmploymentManager _records;
    private readonly IPayrollScopeService _scope;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    public RecordsOfEmploymentDeploymentSource(
        IRecordOfEmploymentManager records,
        IPayrollScopeService scope,
        IHttpContextAccessor httpContextAccessor,
        INotifier notifier,
        IHtmlLocalizer<RecordsOfEmploymentDeploymentSource> htmlLocalizer)
    {
        _records = records;
        _scope = scope;
        _httpContextAccessor = httpContextAccessor;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    protected override async Task ProcessAsync(RecordsOfEmploymentDeploymentStep step, DeploymentPlanResult result)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        // Payroll records leave only for a user who may export them; without a user, nothing is written.
        if (user?.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var scope = await _scope.GetScopeAsync(user, PayrollPermissions.ExportPayrollData);

        if (scope.IsEmpty)
        {
            await _notifier.WarningAsync(H["The records of employment were left out of the plan: you may not export payroll data."]);

            return;
        }

        var records = new JsonArray();

        foreach (var record in await _records.ListByEmployersAsync(scope.All ? null : [.. scope.EmployerIds]))
        {
            var node = JsonSerializer.SerializeToNode(record, _options)!.AsObject();

            node.Remove(nameof(RecordOfEmployment.TotalHours));
            node.Remove(nameof(RecordOfEmployment.TotalEarnings));
            records.Add(node);
        }

        result.Steps.Add(new JsonObject
        {
            ["name"] = PayrollConstants.RecordsOfEmploymentRecipeStepName,
            [RecordsOfEmploymentRecipeStep.EntriesName] = records,
        });
    }
}

/// <summary>
/// Imports records of employment, matched by id.
/// </summary>
internal sealed class RecordsOfEmploymentRecipeStep : CatalogRecipeStep<RecordOfEmployment>
{
    public const string EntriesName = "Records";

    private readonly PayrollActivities _activities;

    public RecordsOfEmploymentRecipeStep(IRecordOfEmploymentManager manager, PayrollActivities activities)
        : base(PayrollConstants.RecordsOfEmploymentRecipeStepName, EntriesName, manager)
    {
        _activities = activities;
    }

    // A record keeps who prepared it and when it was issued on the site it comes from, so the import itself is recorded.
    protected override async ValueTask<ValidationResultDetails> ValidateAsync(RecordOfEmployment entry)
    {
        var result = await base.ValidateAsync(entry);

        if (result.Succeeded)
        {
            await _activities.TellAsync(new PayrollActivity
            {
                Kind = PayrollActivityKind.RecordOfEmploymentImported,
                RecordId = entry.ItemId,
                EmployerId = entry.EmployerId,
                StaffMemberId = entry.StaffMemberId,
                Detail = $"{entry.Status}, prepared by {entry.PreparedBy}",
                Reason = entry.SerialNumber,
            });
        }

        return result;
    }
}

internal sealed class RecordsOfEmploymentDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(RecordsOfEmploymentDeploymentStep);

    protected override string DisplayText => "Records of employment";

    protected override string Description => "Exports the Canadian records of employment of the employers the user may export.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}

/// <summary>
/// Describes the "PayrollRecordsOfEmployment" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class RecordsOfEmploymentRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => PayrollConstants.RecordsOfEmploymentRecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        static JsonSchemaBuilder Text(string description)
            => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description(description);
        static JsonSchemaBuilder Day(string description)
            => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.Date).Description(description);
        static JsonSchemaBuilder Number(string description)
            => new JsonSchemaBuilder().Type(SchemaValueType.Number).Description(description);
        static JsonSchemaBuilder Count(string description)
            => new JsonSchemaBuilder().Type(SchemaValueType.Integer | SchemaValueType.Null).Description(description);

        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(PayrollConstants.RecordsOfEmploymentRecipeStepName).Description("Recipe step discriminator. Must be 'PayrollRecordsOfEmployment'.")),
                (RecordsOfEmploymentRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Description("The records of employment to create, or update by id.")
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", Text("The record's 26-character id.")),
                            ("EmployerId", Text("The employer.")),
                            ("ProfileId", Text("The pay profile.")),
                            ("StaffMemberId", Text("The staff member.")),
                            ("Status", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(Enum.GetNames<RecordOfEmploymentStatus>()).Description("Draft, or Issued (kept as it was sent). Defaults to Draft.")),
                            ("SerialNumber", Text("The serial number Service Canada gave the record.")),
                            ("AmendsSerialNumber", Text("The serial number of the record this one amends.")),
                            ("Frequency", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(Enum.GetNames<PayFrequency>()).Description("How often the person is paid.")),
                            ("FirstDayWorked", Day("The first day worked (block 10).")),
                            ("LastDayPaid", Day("The last day the person was paid for (block 11).")),
                            ("FinalPeriodEnd", Day("The last day of the final pay period (block 12).")),
                            ("Occupation", Text("The occupation (block 13).")),
                            ("Recall", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(Enum.GetNames<RecordOfEmploymentRecall>()).Description("Whether the person is expected back (block 14).")),
                            ("RecallDate", Day("The day the person is expected back.")),
                            ("HoursPeriods", Count("How many of the latest pay periods the total hours count (block 15A), or null for the number in Service Canada's guide.")),
                            ("EarningsPeriods", Count("How many of the latest pay periods the total earnings count (block 15B), or null for the number in Service Canada's guide.")),
                            ("Periods", new JsonSchemaBuilder().Type(SchemaValueType.Array).Description("The pay periods, the last one first (block 15C).").Items(new JsonSchemaBuilder().Type(SchemaValueType.Object).Properties(
                                ("Start", Day("The first day.")),
                                ("End", Day("The last day.")),
                                ("Hours", Number("The insurable hours.")),
                                ("Earnings", Number("The insurable earnings."))))),
                            ("ReasonCode", Text("The reason for issuing the record (block 16).")),
                            ("VacationPay", Number("Vacation pay paid because the person left (block 17A).")),
                            ("OtherMoney", Number("Other money paid because the person left (block 17C).")),
                            ("Comments", Text("The comments (block 18).")),
                            ("French", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the record is in French (block 20).")),
                            ("IssuedOn", Day("The day it was issued.")))
                        .Required("EmployerId", "ProfileId", "FirstDayWorked", "LastDayPaid")
                        .AdditionalProperties(true))))
            .Required("name", RecordsOfEmploymentRecipeStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }
}
