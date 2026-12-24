using CrestApps.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.ViewModels;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using YesSql;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Drivers;

internal sealed class TryAgainSubjectActionDisplayDriver : DisplayDriver<SubjectAction>
{
    private static readonly LocalizationSource _actionSource = LocalizationSource.Create<TryAgainSubjectActionDisplayDriver>("Action");

    private readonly ISession _session;
    private readonly IDisplayNameProvider _displayNameProvider;

    internal readonly IStringLocalizer S;

    public TryAgainSubjectActionDisplayDriver(
        ISession session,
        IDisplayNameProvider displayNameProvider,
        IStringLocalizer<TryAgainSubjectActionDisplayDriver> stringLocalizer)
    {
        _session = session;
        _displayNameProvider = displayNameProvider;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(SubjectAction action, BuildEditorContext context)
    {
        if (!string.Equals(action.Source, OmnichannelConstants.ActionTypes.TryAgain, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return Initialize<TryAgainSubjectActionViewModel>("TryAgainSubjectActionFields_Edit", async model =>
        {
            if (action.TryGet<TryAgainActionMetadata>(out var metadata))
            {
                model.MaxAttempt = metadata.MaxAttempt;
                model.UrgencyLevel = metadata.UrgencyLevel;
                model.AssignmentType = SubjectActionOwnerAssignmentTypeResolver.Resolve(metadata.AssignmentType, metadata.NormalizedUserName);
                model.NormalizedUserName = metadata.NormalizedUserName;
                model.DefaultScheduleHours = metadata.DefaultScheduleHours;

                if (!string.IsNullOrWhiteSpace(metadata.NormalizedUserName))
                {
                    var selectedUser = await _session.Query<User, UserIndex>(x => x.NormalizedUserName == metadata.NormalizedUserName).FirstOrDefaultAsync();

                    if (selectedUser != null)
                    {
                        model.SelectedUsers =
                        [
                            new(await _displayNameProvider.GetAsync(selectedUser), metadata.NormalizedUserName),
                        ];
                    }
                    else
                    {
                        model.SelectedUsers =
                        [
                            new(S["(Unknown user)"], metadata.NormalizedUserName),
                        ];
                    }
                }
            }

            model.SelectedUsers ??= [];
        }).Location(l => l.Zone("Content", "5").Card(_actionSource, "20"));
    }

    public override async Task<IDisplayResult> UpdateAsync(SubjectAction action, UpdateEditorContext context)
    {
        if (!string.Equals(action.Source, OmnichannelConstants.ActionTypes.TryAgain, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var model = new TryAgainSubjectActionViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // Who owns the follow-up is edited in the action's follow-up section, which keeps it on this metadata.
        action.TryGet<TryAgainActionMetadata>(out var existing);

        action.Put(new TryAgainActionMetadata
        {
            MaxAttempt = model.MaxAttempt,
            UrgencyLevel = model.UrgencyLevel,
            AssignmentType = existing?.AssignmentType ?? SubjectActionOwnerAssignmentType.SameOwner,
            NormalizedUserName = existing?.NormalizedUserName,
            DefaultScheduleHours = model.DefaultScheduleHours,
        });

        return Edit(action, context);
    }
}
