using CrestApps.OrchardCore.TimeTracker.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.TimeTracker.Drivers;

/// <summary>
/// The cards of the form that adds or changes a time entry.
/// </summary>
internal sealed class TimeEntryEditDisplayDriver : DisplayDriver<TimeEntryEditViewModel>
{
    private static readonly LocalizationSource _personAndStageSource = LocalizationSource.Create<TimeEntryEditDisplayDriver>("Person and stage");
    private static readonly LocalizationSource _whenSource = LocalizationSource.Create<TimeEntryEditDisplayDriver>("When");
    private static readonly LocalizationSource _reasonSource = LocalizationSource.Create<TimeEntryEditDisplayDriver>("Reason");

    internal readonly IStringLocalizer S;

    public TimeEntryEditDisplayDriver(IStringLocalizer<TimeEntryEditDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(TimeEntryEditViewModel model, BuildEditorContext context)
    {
        var results = new List<IDisplayResult>
        {
            Initialize<TimeEntryEditViewModel>("TimeEntryPerson_Edit", m => Populate(model, m))
                .Location(l => l.Zone("Content", "1").Card(_personAndStageSource, "10")),
            Initialize<TimeEntryEditViewModel>("TimeEntryWhen_Edit", m => Populate(model, m))
                .Location(l => l.Zone("Content", "2").Card(_whenSource, "20")),
        };

        // Time that another clock keeps is corrected there, so nothing here says why it changes.
        if (model.ExternalClock is null)
        {
            results.Add(Initialize<TimeEntryEditViewModel>("TimeEntryReason_Edit", m => Populate(model, m))
                .Location(l => l.Zone("Content", "3").Card(_reasonSource, "30")));
        }

        return Combine([.. results]);
    }

    public override async Task<IDisplayResult> UpdateAsync(TimeEntryEditViewModel model, UpdateEditorContext context)
    {
        await context.Updater.TryUpdateModelAsync(model, Prefix, m => m.UserId, m => m.StageId, m => m.WorkRoleId, m => m.Start, m => m.End, m => m.Note, m => m.Reason);

        return Edit(model, context);
    }

    // The fields keep the names the page posts, which the controller validates and the scripts of the page select.
    protected override void BuildPrefix(TimeEntryEditViewModel model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }

    private static void Populate(TimeEntryEditViewModel source, TimeEntryEditViewModel model)
    {
        model.Id = source.Id;
        model.UserId = source.UserId;
        model.UserName = source.UserName;
        model.StageId = source.StageId;
        model.Start = source.Start;
        model.End = source.End;
        model.Note = source.Note;
        model.Reason = source.Reason;
        model.IsOpen = source.IsOpen;
        model.ExternalClock = source.ExternalClock;
        model.Changes = source.Changes;
        model.StageOptions = source.StageOptions;
        model.WorkRoleId = source.WorkRoleId;
        model.WorkRoleOptions = source.WorkRoleOptions;
        model.ApprovalState = source.ApprovalState;
        model.TimeZoneId = source.TimeZoneId;
    }
}
