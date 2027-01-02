using System.Globalization;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using Json.Schema;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>
/// Sets a person's contract on their capacity profile: hours a day or a week, making a profile when they have none.
/// </summary>
public sealed class SetCapacityContractTask : ResourcePlanningTaskActivity<SetCapacityContractTask>
{
    private readonly CapacityProfileStore _profiles;
    private readonly ICatalogManager<CapacityProfile> _manager;

    /// <summary>
    /// Initializes a new instance of the <see cref="SetCapacityContractTask"/> class.
    /// </summary>
    public SetCapacityContractTask(CapacityProfileStore profiles, ICatalogManager<CapacityProfile> manager, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<SetCapacityContractTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _profiles = profiles;
        _manager = manager;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Set Capacity Contract"];

    /// <summary>Gets or sets the staff member, by id (Liquid).</summary>
    public string StaffMember
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the contracted hours (Liquid).</summary>
    public string Hours
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets whether the hours are a day's or a week's: Day or Week (Liquid).</summary>
    public string Per
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var staffMemberId = await EvaluateAsync(StaffMember, workflowContext);

        if (string.IsNullOrEmpty(staffMemberId)
            || !decimal.TryParse(await EvaluateAsync(Hours, workflowContext), NumberStyles.Number, CultureInfo.InvariantCulture, out var hours))
        {
            return Outcome("NotFound");
        }

        var weekly = string.Equals(await EvaluateAsync(Per, workflowContext), "Week", StringComparison.OrdinalIgnoreCase);
        var profile = await _profiles.FindByStaffMemberAsync(staffMemberId);
        var isNew = profile is null;

        if (isNew)
        {
            profile = await _manager.NewAsync();
            profile.StaffMemberId = staffMemberId;
            profile.WorkDays = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
        }

        var minutes = (int)Math.Round(hours * 60, MidpointRounding.AwayFromZero);

        profile.Source = CapacitySourceKind.Contract;
        profile.MinutesPerDay = weekly ? null : minutes;
        profile.WeeklyMinutes = weekly ? minutes : null;

        var validation = await _manager.ValidateAsync(profile);

        if (!validation.Succeeded)
        {
            return Outcome("Refused");
        }

        if (isNew)
        {
            await _manager.CreateAsync(profile);
        }
        else
        {
            await _manager.UpdateAsync(profile);
        }

        workflowContext.LastResult = profile.ItemId;

        return Outcome("Done");
    }
}
