using CrestApps.Core;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Banking.EftOrigination.Services;
using CrestApps.OrchardCore.Banking.EftOrigination.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Drivers;

/// <summary>
/// What the Canadian format (CPA 005) needs of an originator: the values its bank gave, and where that bank differs from
/// the standard.
/// </summary>
internal sealed class Cpa005OriginatorDisplayDriver : DisplayDriver<EftOriginatorProfile>
{
    private static readonly LocalizationSource _bankSource = LocalizationSource.Create<Cpa005OriginatorDisplayDriver>("What your bank gave you (Canada, CPA 005)");
    private static readonly LocalizationSource _rulesSource = LocalizationSource.Create<Cpa005OriginatorDisplayDriver>("Your bank's own rules (Canada, CPA 005)");

    private readonly IEftFileService _files;

    public Cpa005OriginatorDisplayDriver(IEftFileService files)
    {
        _files = files;
    }

    public override IDisplayResult Edit(EftOriginatorProfile profile, BuildEditorContext context)
        => IsOfFormat(profile)
            ? Combine(
                Initialize<Cpa005OriginatorViewModel>("Cpa005OriginatorBank_Edit", model => Populate(model, profile))
                    .Location(l => l.Zone("Content", "2").Card(_bankSource, "20")),
                Initialize<Cpa005OriginatorViewModel>("Cpa005OriginatorRules_Edit", model => Populate(model, profile))
                    .Location(l => l.Zone("Content", "4").Card(_rulesSource, "40")))
            : null;

    public override async Task<IDisplayResult> UpdateAsync(EftOriginatorProfile profile, UpdateEditorContext context)
    {
        if (!IsOfFormat(profile))
        {
            return null;
        }

        var model = new Cpa005OriginatorViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        profile.Put(new Cpa005OriginatorSettings
        {
            OriginatorId = Clean(model.OriginatorId),
            DestinationDataCentre = Clean(model.DestinationDataCentre),
            ShortName = Clean(model.ShortName),
            LongName = Clean(model.LongName),
            DirectClearerUserId = Clean(model.DirectClearerUserId),
            TransactionCode = Clean(model.TransactionCode),
            FirstFileCreationNumber = model.FirstFileCreationNumber,
            FirstLine = Clean(model.FirstLine),
            TestFileNumber = Clean(model.TestFileNumber),
            MaxDaysAhead = model.MaxDaysAhead,
            IsOneDirection = model.IsOneDirection,
        });

        return Edit(profile, context);
    }

    // A new originator has no format until one is chosen; with one format on the site, it is that one.
    private bool IsOfFormat(EftOriginatorProfile profile)
        => string.IsNullOrEmpty(profile.Format)
            ? _files.Formats is [{ Name: EftOriginationConstants.Formats.Cpa005 }]
            : profile.Format == EftOriginationConstants.Formats.Cpa005;

    private static void Populate(Cpa005OriginatorViewModel model, EftOriginatorProfile profile)
    {
        var settings = profile.TryGet<Cpa005OriginatorSettings>(out var stored) && stored is not null ? stored : new Cpa005OriginatorSettings();

        model.OriginatorId = settings.OriginatorId;
        model.DestinationDataCentre = settings.DestinationDataCentre;
        model.ShortName = settings.ShortName;
        model.LongName = settings.LongName;
        model.DirectClearerUserId = settings.DirectClearerUserId;
        model.TransactionCode = settings.TransactionCode;
        model.FirstFileCreationNumber = settings.FirstFileCreationNumber;
        model.FirstLine = settings.FirstLine;
        model.TestFileNumber = settings.TestFileNumber;
        model.MaxDaysAhead = settings.MaxDaysAhead;
        model.IsOneDirection = settings.IsOneDirection;
    }

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
