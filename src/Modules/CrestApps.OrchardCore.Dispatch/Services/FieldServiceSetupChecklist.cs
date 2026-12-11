using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Dispatch.Services;
using CrestApps.OrchardCore.Geo;
using CrestApps.OrchardCore.Geo.Core.Services;
using CrestApps.OrchardCore.Geo.Models;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.WorkOrders;
using CrestApps.OrchardCore.WorkOrders.Core.Services;
using CrestApps.OrchardCore.WorkOrders.Models;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Shell;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Dispatch.Services;

/// <summary>
/// Builds the field service Get Started checklist: each part of the setup in order, with what is there now and whether it
/// is done. The Get Started page and the <c>getFieldServiceSetupStatus</c> AI tool show the same checklist.
/// </summary>
public sealed class FieldServiceSetupChecklist
{
    /// <summary>
    /// The area of the Dispatch module's pages.
    /// </summary>
    public const string DispatchArea = "CrestApps.OrchardCore.Dispatch";

    private readonly IServiceProvider _services;
    private readonly IShellFeaturesManager _featuresManager;
    private readonly ISiteService _siteService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="FieldServiceSetupChecklist"/> class.
    /// </summary>
    /// <param name="services">The request's services, for the stores of the features that may be off.</param>
    /// <param name="featuresManager">The features manager.</param>
    /// <param name="siteService">The site service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public FieldServiceSetupChecklist(
        IServiceProvider services,
        IShellFeaturesManager featuresManager,
        ISiteService siteService,
        IStringLocalizer<FieldServiceSetupChecklist> stringLocalizer)
    {
        _services = services;
        _featuresManager = featuresManager;
        _siteService = siteService;
        S = stringLocalizer;
    }

    /// <summary>
    /// Builds the checklist.
    /// </summary>
    /// <param name="actionUrl">Builds the address of an admin page from its action, controller and route values (with the area), or <see langword="null"/> to leave the addresses out.</param>
    /// <param name="contentUrl">Builds the address of a path such as <c>~/Admin/Features</c>, or <see langword="null"/> to leave the addresses out.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The steps, in order.</returns>
    public async Task<WorkforceSetupViewModel> BuildAsync(Func<string, string, object, string> actionUrl, Func<string, string> contentUrl, CancellationToken cancellationToken = default)
    {
        string PageUrl(string action, string controller, object values) => actionUrl?.Invoke(action, controller, values);
        string PathUrl(string path) => contentUrl?.Invoke(path);

        var features = (await _featuresManager.GetEnabledFeaturesAsync()).Select(feature => feature.Id).ToHashSet(StringComparer.Ordinal);
        var geo = (await _siteService.GetSiteSettingsAsync()).GetOrCreate<GeoSettings>();
        var dispatch = await _services.GetRequiredService<IDispatchSettingsProvider>().GetAsync();
        var territories = await _services.GetRequiredService<ServiceTerritoryManager>().GetAllAsync(cancellationToken);
        var workerManager = _services.GetRequiredService<IStaffMemberManager>();
        var (workers, _) = await workerManager.SearchAsync(new StaffQuery { Capability = DispatchConstants.TechnicianCapability }, 0, 1, cancellationToken);
        var (linked, _) = await workerManager.SearchAsync(new StaffQuery { Capability = DispatchConstants.TechnicianCapability, HasUser = true }, 0, 1, cancellationToken);
        var types = await _services.GetRequiredService<WorkOrderSettingManager<WorkOrderType>>().GetAllAsync(cancellationToken);
        var checklists = await _services.GetRequiredService<WorkOrderSettingManager<ChecklistTemplate>>().GetAllAsync(cancellationToken);
        var levels = await _services.GetRequiredService<IServiceLevelPolicyManager>().ListByScopeAsync(WorkOrdersConstants.ServiceLevelScope, cancellationToken);
        var model = new WorkforceSetupViewModel { HasRecipes = features.Contains("OrchardCore.Recipes") };

        model.Steps.Add(new WorkforceSetupStep
        {
            Title = S["Choose maps and geocoding"],
            Description = S["The provider that finds addresses on the map, and the one that works out travel times. Without one, travel is estimated in a straight line."],
            Status = string.IsNullOrEmpty(geo.GeocodingProvider)
                ? S["No geocoding provider yet."]
                : S["Geocoding: {0} · Travel times: {1}", geo.GeocodingProvider, string.IsNullOrEmpty(geo.TravelTimeProvider) ? S["the built-in estimate"] : geo.TravelTimeProvider],
            Done = !string.IsNullOrEmpty(geo.GeocodingProvider),
            Action = S["Maps and Geocoding"],
            Url = PageUrl("Index", "Admin", new { area = "OrchardCore.Settings", groupId = GeoConstants.SettingsGroupId }),
        });
        model.Steps.Add(new WorkforceSetupStep
        {
            Title = S["Draw service territories"],
            Description = S["The areas you serve, by shape or postal code, each with the technicians and teams who serve it."],
            Status = S["Territories: {0}", territories.Count()],
            Done = territories.Any(),
            Action = S["Territories"],
            Url = PageUrl("Index", "Territories", new { area = "CrestApps.OrchardCore.Geo" }),
        });
        model.Steps.Add(new WorkforceSetupStep
        {
            Title = S["Add the technicians"],
            Description = S["Staff members with the Technician capability (tick it on the Capabilities card of their editor) are the ones dispatch sends, with their skills, certifications and home base. Link each to a user account so they can use the Field page."],
            Status = S["Technicians: {0} · Linked to a user: {1}", workers, linked],
            Done = workers > 0,
            Action = S["Technicians"],
            Url = PageUrl("Index", "Staff", new { area = StaffConstants.Features.Staff, capability = DispatchConstants.TechnicianCapability }),
        });

        await AddAsync(model, features, WorkforceConstants.Features.ShiftPlanning, S["Publish their shifts"], S["Technicians are offered visits only on a published shift, less their breaks and time off."], PathUrl, () =>
            Task.FromResult((S["Under Calendars > Shift Schedules."].Value, false, S["Shift Schedules"].Value, PageUrl("Index", "Schedules", new { area = WorkforceConstants.Features.Workforce }))));

        model.Steps.Add(new WorkforceSetupStep
        {
            Title = S["Describe the jobs"],
            Description = S["Work order types with their length, crew, skills, checklists and billing; checklists with the questions asked on site; and service levels with the response and resolution times."],
            Status = S["Types: {0} · Checklists: {1} · Service levels: {2}", types.Count(), checklists.Count(), levels.Count],
            Done = types.Any(),
            Action = S["Work Order Types"],
            Url = PageUrl("Index", "WorkOrderSettings", new { area = "CrestApps.OrchardCore.WorkOrders", kind = "types" }),
        });

        await AddAsync(model, features, "CrestApps.OrchardCore.Assets", S["Record the assets"], S["The equipment you service at customers' sites, and with Fleet, the vans and tools you book for visits, each van with its own stock."], PathUrl, async () =>
        {
            var assets = await _services.GetRequiredService<AssetManager>().GetAllAsync(cancellationToken);

            return (S["Assets: {0}", assets.Count()].Value, assets.Any(), S["Assets"].Value, PageUrl("Index", "Assets", new { area = "CrestApps.OrchardCore.Assets" }));
        });

        model.Steps.Add(new WorkforceSetupStep
        {
            Title = S["Tell customers"],
            Description = S["Texts or emails when a visit is scheduled, the day before, when the technician is on the way (with a tracking link) and when it is done. Turn on SMS or Email first."],
            Status = dispatch.NoticesEnabled ? S["Customer notices are on."] : S["Customer notices are off."],
            Done = dispatch.NoticesEnabled,
            Action = S["Dispatch Settings"],
            Url = PageUrl("Index", "Admin", new { area = "OrchardCore.Settings", groupId = DispatchConstants.SettingsGroupId }),
        });

        await AddAsync(model, features, DispatchConstants.Features.Mobile, S["Give technicians the Field page"], S["Their visits on the phone, offline, with checklists, parts, photos and the customer's signature, and their position while they work, if they agree."], PathUrl, () =>
            Task.FromResult((S["Workers linked to a user: {0}", linked].Value, linked > 0, S["Open the Field page"].Value, PathUrl("~/Admin/my-work/field"))));

        model.Steps.Add(new WorkforceSetupStep
        {
            Title = S["Dispatch the first visits"],
            Description = S["Each new work order gets a visit. Drag it onto a technician on the board, or let the optimizer propose the day."],
            Status = S["The board shows each technician's day, the visits waiting and a map."],
            Action = S["Dispatch Board"],
            Url = PageUrl("Index", "DispatchBoard", new { area = DispatchArea }),
        });

        return model;
    }

    private async Task AddAsync(WorkforceSetupViewModel model, HashSet<string> features, string feature, string title, string description, Func<string, string> content, Func<Task<(string Status, bool Done, string Action, string Url)>> check)
    {
        if (!features.Contains(feature))
        {
            model.Steps.Add(new WorkforceSetupStep { Title = title, Description = description, FeatureOff = true, Action = S["Features"], Url = content("~/Admin/Features") });

            return;
        }

        var (status, done, action, url) = await check();

        model.Steps.Add(new WorkforceSetupStep { Title = title, Description = description, Status = status, Done = done, Action = action, Url = url });
    }
}
