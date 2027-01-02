using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.Consent.Services;
using CrestApps.OrchardCore.Consent.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Consent.Drivers;

/// <summary>
/// The form that records a consent.
/// </summary>
internal sealed class ConsentGrantEditDisplayDriver : DisplayDriver<ConsentGrantEditViewModel>
{
    private static readonly LocalizationSource _personSource = LocalizationSource.Create<ConsentGrantEditDisplayDriver>("Who agreed to what");
    private static readonly LocalizationSource _proofSource = LocalizationSource.Create<ConsentGrantEditDisplayDriver>("Proof");
    private static readonly LocalizationSource _timeSource = LocalizationSource.Create<ConsentGrantEditDisplayDriver>("From when until when");

    // What a person can agree to. The other purposes, such as a security code, need no consent of their own.
    private static readonly string[] _purposes = [ConsentPurposes.Marketing, ConsentPurposes.Informational, ConsentPurposes.Transactional];

    private readonly ConsentGrantDescriptions _descriptions;

    public ConsentGrantEditDisplayDriver(ConsentGrantDescriptions descriptions)
    {
        _descriptions = descriptions;
    }

    public override IDisplayResult Edit(ConsentGrantEditViewModel model, BuildEditorContext context)
        => Combine(
            Initialize<ConsentGrantEditViewModel>("ConsentGrantScope_Edit", target => Copy(model, target))
                .Location(l => l.Zone("Content", "1").Card(_personSource, "10")),
            Initialize<ConsentGrantEditViewModel>("ConsentGrantProof_Edit", target => Copy(model, target))
                .Location(l => l.Zone("Content", "2").Card(_proofSource, "20")),
            Initialize<ConsentGrantEditViewModel>("ConsentGrantTime_Edit", target => Copy(model, target))
                .Location(l => l.Zone("Content", "3").Card(_timeSource, "30")));

    public override async Task<IDisplayResult> UpdateAsync(ConsentGrantEditViewModel model, UpdateEditorContext context)
    {
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        return Edit(model, context);
    }

    protected override void BuildPrefix(ConsentGrantEditViewModel model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }

    private void Copy(ConsentGrantEditViewModel from, ConsentGrantEditViewModel to)
    {
        to.Channel = from.Channel;
        to.Address = from.Address;
        to.ContactKind = from.ContactKind;
        to.ContactId = from.ContactId;
        to.Kind = from.Kind;
        to.Basis = from.Basis;
        to.Purposes = from.Purposes ?? [];
        to.Technologies = from.Technologies ?? [];
        to.Seller = from.Seller;
        to.Method = from.Method;
        to.Wording = from.Wording;
        to.Form = from.Form;
        to.EvidenceLocation = from.EvidenceLocation;
        to.Given = from.Given;
        to.Ends = from.Ends;
        to.ReturnUrl = from.ReturnUrl;
        to.ChannelOptions = [.. ConsentChannels.All.Select(channel => new SelectListItem(_descriptions.DescribeChannel(channel), channel))];
        to.KindOptions = [.. new[] { ConsentGrantKind.ExpressWritten, ConsentGrantKind.Express, ConsentGrantKind.Implied }.Select(kind => new SelectListItem(_descriptions.DescribeKind(kind), kind.ToString()))];
        to.BasisOptions = [.. ConsentBases.All.Select(basis => new SelectListItem(_descriptions.DescribeBasis(basis), basis))];
        to.MethodOptions = [.. ConsentGrantMethods.All.Where(method => method != ConsentGrantMethods.Implied).Select(method => new SelectListItem(_descriptions.DescribeMethod(method), method))];
        to.PurposeOptions = [.. _purposes.Select(purpose => new SelectListItem(_descriptions.DescribePurpose(purpose), purpose))];
        to.TechnologyOptions = [.. ConsentTechnologies.All.Select(technology => new SelectListItem(_descriptions.DescribeTechnology(technology), technology))];
    }
}
