using CrestApps.Core.Services;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Proposals.ViewModels;
using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Proposals.Drivers;

/// <summary>
/// The proposal settings.
/// </summary>
public sealed class ProposalSettingsDisplayDriver : SiteDisplayDriver<ProposalSettings>
{
    private static readonly LocalizationSource _signingSource = LocalizationSource.Create<ProposalSettingsDisplayDriver>("Signing");
    private static readonly LocalizationSource _renewalsSource = LocalizationSource.Create<ProposalSettingsDisplayDriver>("Renewals");

    private readonly ICatalog<WaiverDocument> _documents;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProposalSettingsDisplayDriver"/> class.
    /// </summary>
    public ProposalSettingsDisplayDriver(
        ICatalog<WaiverDocument> documents,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<ProposalSettingsDisplayDriver> stringLocalizer)
    {
        _documents = documents;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId
        => ProposalsConstants.SettingsGroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, ProposalSettings settings, BuildEditorContext context)
        => Combine(
            CardShape("ProposalSettingsSigning_Edit", settings, "1", _signingSource, "10"),
            CardShape("ProposalSettingsRenewals_Edit", settings, "2", _renewalsSource, "20"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, ProposalSettings settings, UpdateEditorContext context)
    {
        if (!await MayManageAsync())
        {
            return null;
        }

        var model = new ProposalSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (!string.IsNullOrWhiteSpace(model.MasterAgreementDocumentId)
            && !string.Equals(model.MasterAgreementDocumentId, settings.MasterAgreementDocumentId, StringComparison.Ordinal)
            && (await _documents.FindByIdAsync(model.MasterAgreementDocumentId))?.CanBeSigned() != true)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.MasterAgreementDocumentId), S["This document can't be signed. Choose a published one."]);
        }

        settings.MasterAgreementDocumentId = string.IsNullOrWhiteSpace(model.MasterAgreementDocumentId) ? null : model.MasterAgreementDocumentId;
        settings.SendRenewalProposals = model.SendRenewalProposals;

        return Edit(site, settings, context);
    }

    private ShapeResult CardShape(string shapeType, ProposalSettings settings, string position, LocalizationSource card, string cardPosition)
        => Initialize<ProposalSettingsViewModel>(shapeType, async model =>
        {
            model.MasterAgreementDocumentId = settings.MasterAgreementDocumentId;
            model.SendRenewalProposals = settings.SendRenewalProposals;
            // The chosen one stays in the list when it was withdrawn since, so saving doesn't lose it unseen.
            model.Documents = [.. (await _documents.GetAllAsync())
                .Where(document => document.CanBeSigned() || string.Equals(document.ItemId, settings.MasterAgreementDocumentId, StringComparison.Ordinal))
                .OrderBy(document => document.Name, StringComparer.CurrentCulture)
                .Select(document => new SelectListItem(document.Name, document.ItemId))];
        }).Location(l => l.Zone("Content", position).Card(card, cardPosition))
        .RenderWhen(MayManageAsync)
        .OnGroup(SettingsGroupId);

    private Task<bool> MayManageAsync()
        => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ProposalsPermissions.ManageProposalSettings);
}
