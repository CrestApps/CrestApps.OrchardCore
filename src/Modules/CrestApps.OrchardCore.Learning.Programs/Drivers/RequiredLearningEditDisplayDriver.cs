using CrestApps.OrchardCore.Learning.Programs.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Programs.Drivers;

/// <summary>
/// The editor of a required learning rule: what is required, who is required, the due date and reminders, and whether
/// the rule is on.
/// </summary>
internal sealed class RequiredLearningEditDisplayDriver : DisplayDriver<RequiredLearningEditViewModel>
{
    private static readonly LocalizationSource _requirementSource = LocalizationSource.Create<RequiredLearningEditDisplayDriver>("Requirement");
    private static readonly LocalizationSource _whoIsRequiredSource = LocalizationSource.Create<RequiredLearningEditDisplayDriver>("Who is required");
    private static readonly LocalizationSource _dueDateAndRemindersSource = LocalizationSource.Create<RequiredLearningEditDisplayDriver>("Due date and reminders");
    private static readonly LocalizationSource _statusSource = LocalizationSource.Create<RequiredLearningEditDisplayDriver>("Status");

    internal readonly IStringLocalizer S;

    public RequiredLearningEditDisplayDriver(IStringLocalizer<RequiredLearningEditDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(RequiredLearningEditViewModel model, BuildEditorContext context)
    {
        return Combine(
            Initialize<RequiredLearningEditViewModel>("RequiredLearningRequirement_Edit", m => Populate(model, m))
                .Location(l => l.Zone("Content", "1").Card(_requirementSource, "10")),
            Initialize<RequiredLearningEditViewModel>("RequiredLearningAudience_Edit", m => Populate(model, m))
                .Location(l => l.Zone("Content", "2").Card(_whoIsRequiredSource, "20")),
            Initialize<RequiredLearningEditViewModel>("RequiredLearningDue_Edit", m => Populate(model, m))
                .Location(l => l.Zone("Content", "3").Card(_dueDateAndRemindersSource, "30")),
            Initialize<RequiredLearningEditViewModel>("RequiredLearningStatus_Edit", m => Populate(model, m))
                .Location(l => l.Zone("Content", "4").Card(_statusSource, "40")));
    }

    public override async Task<IDisplayResult> UpdateAsync(RequiredLearningEditViewModel model, UpdateEditorContext context)
    {
        await context.Updater.TryUpdateModelAsync(
            model,
            Prefix,
            m => m.Name,
            m => m.Enabled,
            m => m.TargetKind,
            m => m.TargetId,
            m => m.AudienceName,
            m => m.UserNames,
            m => m.DueRule,
            m => m.DueDate,
            m => m.DueDays,
            m => m.ReminderDays,
            m => m.EscalateAfterDays);

        return Edit(model, context);
    }

    // The fields keep the names the page posts, which the controller validates and the script of the page selects.
    protected override void BuildPrefix(RequiredLearningEditViewModel model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }

    private static void Populate(RequiredLearningEditViewModel source, RequiredLearningEditViewModel model)
    {
        model.Id = source.Id;
        model.Name = source.Name;
        model.Enabled = source.Enabled;
        model.TargetKind = source.TargetKind;
        model.TargetId = source.TargetId;
        model.AudienceName = source.AudienceName;
        model.UserNames = source.UserNames;
        model.DueRule = source.DueRule;
        model.DueDate = source.DueDate;
        model.DueDays = source.DueDays;
        model.ReminderDays = source.ReminderDays;
        model.EscalateAfterDays = source.EscalateAfterDays;
        model.Targets = source.Targets;
        model.Audiences = source.Audiences;
    }
}
