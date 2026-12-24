using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.ViewModels;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Entities;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Drivers;

/// <summary>
/// Display driver that adds omnichannel-specific import options to the import form
/// when the content type being imported has the <c>OmnichannelContactPart</c>.
/// </summary>
public sealed class OmnichannelContactImportOptionsDisplayDriver : DisplayDriver<ImportContent>
{
    private static readonly LocalizationSource _importOptionsSource = LocalizationSource.Create<OmnichannelContactImportOptionsDisplayDriver>("Import options");

    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly IPhoneNumberService _phoneNumberService;
    private readonly IOmnichannelContactTypeProvider _contactTypeProvider;
    private readonly INamedCatalog<LeadStatus> _leadStatuses;
    private readonly LeadSourceProvider _leadSources;
    private readonly bool _crmEnabled;
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OmnichannelContactImportOptionsDisplayDriver"/> class.
    /// </summary>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="phoneNumberService">The phone number service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="contactTypeProvider">Tells lead types from contact types.</param>
    /// <param name="leadStatuses">The lead status catalog.</param>
    /// <param name="leadSources">The lead sources.</param>
    /// <param name="crmOptions">Whether the CRM feature is enabled.</param>
    public OmnichannelContactImportOptionsDisplayDriver(
        IContentDefinitionManager contentDefinitionManager,
        IPhoneNumberService phoneNumberService,
        IStringLocalizer<OmnichannelContactImportOptionsDisplayDriver> stringLocalizer,
        IOmnichannelContactTypeProvider contactTypeProvider,
        INamedCatalog<LeadStatus> leadStatuses,
        LeadSourceProvider leadSources,
        IOptions<OmnichannelCrmOptions> crmOptions)
    {
        _contactTypeProvider = contactTypeProvider;
        _leadStatuses = leadStatuses;
        _leadSources = leadSources;
        _crmEnabled = crmOptions.Value.Enabled;
        _contentDefinitionManager = contentDefinitionManager;
        _phoneNumberService = phoneNumberService;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(ImportContent model, BuildEditorContext context)
    {
        if (!await IsOmnichannelContactAsync(model))
        {
            return null;
        }

        var options = model.GetOrCreate<OmnichannelContactImportOptionsPart>();
        var isLeadType = await IsLeadTypeAsync(model);

        return Initialize<OmnichannelContactImportOptionsViewModel>("OmnichannelContactImportOptions_Edit", async viewModel =>
        {
            viewModel.IgnoreDuplicateByPhoneNumber = options.IgnoreDuplicateByPhoneNumber;
            viewModel.SelectedCountryCode = PhoneCountryCodes.NormalizeRegionCode(options.SelectedCountryCode);
            viewModel.AvailableCountries = GetCountryOptions(viewModel.SelectedCountryCode);
            viewModel.CrmEnabled = _crmEnabled;
            viewModel.IsLeadType = isLeadType;
            viewModel.DuplicateScope = options.DuplicateScope;
            viewModel.SkipNumbersOfExistingContacts = options.SkipNumbersOfExistingContacts;
            viewModel.SkipNumbersOfOpenLeads = options.SkipNumbersOfOpenLeads;
            viewModel.LeadSourceId = options.LeadSourceId;
            viewModel.LeadListName = options.LeadListName;
            viewModel.LeadStatusId = options.LeadStatusId;
            viewModel.LeadOwnerId = options.LeadOwnerId;

            if (isLeadType)
            {
                viewModel.LeadStatuses = (await _leadStatuses.GetAllAsync())
                    .Where(status => !status.IsConverted)
                    .OrderBy(status => status.Order)
                    .Select(status => new SelectListItem(status.Name, status.ItemId, status.ItemId == options.LeadStatusId))
                    .ToList();
                viewModel.LeadSources = await _leadSources.GetOptionsAsync(options.LeadSourceId);
            }
        }).Location(l => l.Zone("Content", "5").Card(_importOptionsSource, "10"));
    }

    public override async Task<IDisplayResult> UpdateAsync(ImportContent model, UpdateEditorContext context)
    {
        if (!await IsOmnichannelContactAsync(model))
        {
            return null;
        }

        var viewModel = new OmnichannelContactImportOptionsViewModel();

        if (await context.Updater.TryUpdateModelAsync(viewModel, Prefix))
        {
            if (string.IsNullOrWhiteSpace(viewModel.SelectedCountryCode))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(viewModel.SelectedCountryCode), S["Lead country is required."]);
            }

            var options = model.GetOrCreate<OmnichannelContactImportOptionsPart>();
            options.IgnoreDuplicateByPhoneNumber = viewModel.IgnoreDuplicateByPhoneNumber;
            options.SelectedCountryCode = PhoneCountryCodes.NormalizeRegionCode(viewModel.SelectedCountryCode);
            options.DuplicateScope = viewModel.DuplicateScope;

            if (await IsLeadTypeAsync(model))
            {
                options.SkipNumbersOfExistingContacts = viewModel.SkipNumbersOfExistingContacts;
                options.SkipNumbersOfOpenLeads = viewModel.SkipNumbersOfOpenLeads;
                options.LeadSourceId = await _leadSources.FindIdAsync(viewModel.LeadSourceId);
                options.LeadListName = Trim(viewModel.LeadListName);
                options.LeadStatusId = Trim(viewModel.LeadStatusId);
                options.LeadOwnerId = Trim(viewModel.LeadOwnerId);
            }

            model.Put(options);
        }

        return await EditAsync(model, context);
    }

    private async Task<bool> IsOmnichannelContactAsync(ImportContent model)
    {
        if (string.IsNullOrEmpty(model.ContentTypeId))
        {
            return false;
        }

        var contentTypeDefinition = await _contentDefinitionManager.GetTypeDefinitionAsync(model.ContentTypeId);

        return contentTypeDefinition?.Parts?.Any(p =>
            p.PartDefinition.Name == OmnichannelConstants.ContentParts.OmnichannelContact) == true;
    }

    private async Task<bool> IsLeadTypeAsync(ImportContent model)
        => _crmEnabled &&
        !string.IsNullOrEmpty(model.ContentTypeId) &&
        (await _contactTypeProvider.GetLeadContentTypesAsync()).Contains(model.ContentTypeId);

    private static string Trim(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private List<SelectListItem> GetCountryOptions(string selectedCountryCode)
    {
        var countryOptions = new List<SelectListItem>
        {
            new()
            {
                Text = S["Select default country"],
                Value = string.Empty,
                Selected = string.IsNullOrEmpty(selectedCountryCode),
            },
        };

        foreach (var country in GetSupportedCountryOptions())
        {
            country.Selected = string.Equals(country.Value, selectedCountryCode, StringComparison.OrdinalIgnoreCase);
            countryOptions.Add(country);
        }

        return countryOptions;
    }

    private SelectListItem[] GetSupportedCountryOptions()
        =>
        [
            CreateCountryOption(S["United States"], "US"),
            CreateCountryOption(S["Canada"], "CA"),
            CreateCountryOption(S["United Kingdom"], "GB"),
            CreateCountryOption(S["Australia"], "AU"),
            CreateCountryOption(S["Germany"], "DE"),
            CreateCountryOption(S["France"], "FR"),
            CreateCountryOption(S["India"], "IN"),
            CreateCountryOption(S["Brazil"], "BR"),
            CreateCountryOption(S["Mexico"], "MX"),
            CreateCountryOption(S["Japan"], "JP"),
            CreateCountryOption(S["South Korea"], "KR"),
            CreateCountryOption(S["Italy"], "IT"),
            CreateCountryOption(S["Spain"], "ES"),
            CreateCountryOption(S["Netherlands"], "NL"),
            CreateCountryOption(S["Belgium"], "BE"),
            CreateCountryOption(S["Switzerland"], "CH"),
            CreateCountryOption(S["Sweden"], "SE"),
            CreateCountryOption(S["Norway"], "NO"),
            CreateCountryOption(S["Denmark"], "DK"),
            CreateCountryOption(S["Finland"], "FI"),
            CreateCountryOption(S["Ireland"], "IE"),
            CreateCountryOption(S["New Zealand"], "NZ"),
            CreateCountryOption(S["South Africa"], "ZA"),
            CreateCountryOption(S["Argentina"], "AR"),
            CreateCountryOption(S["Colombia"], "CO"),
            CreateCountryOption(S["Chile"], "CL"),
            CreateCountryOption(S["Poland"], "PL"),
            CreateCountryOption(S["Austria"], "AT"),
            CreateCountryOption(S["Portugal"], "PT"),
        ];

    private SelectListItem CreateCountryOption(LocalizedString displayName, string countryCode)
    {
        var callingCode = _phoneNumberService.GetCountryCode(countryCode);

        if (callingCode > 0)
        {
            return new SelectListItem
            {
                Text = S["{0} (+{1})", displayName, callingCode],
                Value = countryCode.ToUpperInvariant(),
            };
        }

        return new SelectListItem(displayName, countryCode.ToUpperInvariant());
    }
}
