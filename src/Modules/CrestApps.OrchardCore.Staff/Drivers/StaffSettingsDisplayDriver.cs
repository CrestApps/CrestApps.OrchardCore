using CrestApps.OrchardCore.Staff.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Staff.Drivers;

/// <summary>
/// The Staff site settings page.
/// </summary>
public sealed class StaffSettingsDisplayDriver : SiteDisplayDriver<StaffSettings>
{
    private static readonly LocalizationSource _peoplePickersSource = LocalizationSource.Create<StaffSettingsDisplayDriver>("People pickers");
    private static readonly LocalizationSource _staffEditorSource = LocalizationSource.Create<StaffSettingsDisplayDriver>("Staff editor");

    /// <summary>
    /// The settings group.
    /// </summary>
    public const string GroupId = "staff";

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly StaffEditorOptions _editorOptions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="StaffSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="editorOptions">The staff editor parts modules turned on.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public StaffSettingsDisplayDriver(IHttpContextAccessor httpContextAccessor, IAuthorizationService authorizationService, IOptions<StaffEditorOptions> editorOptions, IStringLocalizer<StaffSettingsDisplayDriver> stringLocalizer)
    {
        _editorOptions = editorOptions.Value;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    protected override string SettingsGroupId => GroupId;

    /// <inheritdoc />
    public override IDisplayResult Edit(ISite site, StaffSettings settings, BuildEditorContext context)
    {
        void Populate(StaffSettingsViewModel model)
        {
            model.LimitPickersToStaff = settings.LimitPickersToStaff;
            model.ShowPlaceOfWork = settings.ShowPlaceOfWork;
            model.PlaceOfWorkRequired = _editorOptions.ShowPlaceOfWork;
        }

        return Combine(
            Initialize<StaffSettingsViewModel>("StaffSettings_Edit", Populate)
                .Location(l => l.Zone("Content", "1").Card(_peoplePickersSource, "10"))
                .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, StaffPermissions.ManageStaff))
                .OnGroup(SettingsGroupId),
            Initialize<StaffSettingsViewModel>("StaffSettingsEditor_Edit", Populate)
                .Location(l => l.Zone("Content", "2").Card(_staffEditorSource, "20"))
                .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, StaffPermissions.ManageStaff))
                .OnGroup(SettingsGroupId));
    }

    /// <inheritdoc />
    public override async Task<IDisplayResult> UpdateAsync(ISite site, StaffSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, StaffPermissions.ManageStaff))
        {
            return null;
        }

        var model = new StaffSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);
        settings.LimitPickersToStaff = model.LimitPickersToStaff;
        settings.ShowPlaceOfWork = model.ShowPlaceOfWork;

        return Edit(site, settings, context);
    }
}

/// <summary>
/// The values of the Staff settings page.
/// </summary>
public class StaffSettingsViewModel
{
    /// <summary>
    /// Gets or sets whether people pickers offer only staff.
    /// </summary>
    public bool LimitPickersToStaff { get; set; }

    /// <summary>
    /// Gets or sets whether the staff editor shows the Place of Work card.
    /// </summary>
    public bool ShowPlaceOfWork { get; set; }

    /// <summary>
    /// Gets or sets whether a module needs the Place of Work card, so it shows whatever the setting says.
    /// </summary>
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public bool PlaceOfWorkRequired { get; set; }
}
