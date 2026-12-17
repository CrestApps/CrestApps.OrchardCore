using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.Skills.ViewModels;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.Skills.Drivers;

/// <summary>
/// The cards of the required certification editor: what is required, who must hold it and when. Other modules add
/// their own cards with display drivers for <see cref="RequiredCertification"/>.
/// </summary>
internal sealed class RequiredCertificationDisplayDriver : DisplayDriver<RequiredCertification>
{
    private static readonly LocalizationSource _requiredCertificationSource = LocalizationSource.Create<RequiredCertificationDisplayDriver>("Required certification");
    private static readonly LocalizationSource _whoMustHoldItSource = LocalizationSource.Create<RequiredCertificationDisplayDriver>("Who must hold it");
    private static readonly LocalizationSource _whenItIsDueSource = LocalizationSource.Create<RequiredCertificationDisplayDriver>("When it is due");

    // Every signed-in person is Authenticated and nobody stays Anonymous, so neither names a group of people.
    private static readonly string[] _builtInRoles = ["Anonymous", "Authenticated"];

    private readonly ICertificationManager _certifications;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    public RequiredCertificationDisplayDriver(
        ICertificationManager certifications,
        IServiceProvider services,
        IStringLocalizer<RequiredCertificationDisplayDriver> stringLocalizer)
    {
        _certifications = certifications;
        _services = services;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(RequiredCertification requirement, BuildEditorContext context)
    {
        return Combine(
            Initialize<RequiredCertificationEditViewModel>("RequiredCertificationFields_Edit", model => FillAsync(model, requirement))
                .Location(l => l.Zone("Content", "1").Card(_requiredCertificationSource, "10")),
            Initialize<RequiredCertificationEditViewModel>("RequiredCertificationPeople_Edit", model => FillAsync(model, requirement))
                .Location(l => l.Zone("Content", "2").Card(_whoMustHoldItSource, "20")),
            Initialize<RequiredCertificationEditViewModel>("RequiredCertificationDue_Edit", model => FillAsync(model, requirement))
                .Location(l => l.Zone("Content", "3").Card(_whenItIsDueSource, "30")));
    }

    public override async Task<IDisplayResult> UpdateAsync(RequiredCertification requirement, UpdateEditorContext context)
    {
        var model = new RequiredCertificationEditViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        requirement.Name = model.Name;
        requirement.Description = model.Description;
        requirement.CertificationId = model.CertificationId;
        requirement.Roles = model.Roles?.ToList() ?? [];
        requirement.AudienceName = model.AudienceName;
        requirement.DueRule = model.DueRule;
        requirement.DueDate = model.DueDate;
        requirement.DueDays = model.DueDays;
        requirement.ExpiringDays = model.ExpiringDays;
        requirement.Enabled = model.Enabled;

        return Edit(requirement, context);
    }

    private async ValueTask FillAsync(RequiredCertificationEditViewModel model, RequiredCertification requirement)
    {
        model.Name = requirement.Name;
        model.Description = requirement.Description;
        model.CertificationId = requirement.CertificationId;
        model.Roles = [.. requirement.Roles];
        model.AudienceName = requirement.AudienceName;
        model.DueRule = requirement.DueRule;
        model.DueDate = requirement.DueDate;
        model.DueDays = requirement.DueDays;
        model.ExpiringDays = requirement.ExpiringDays;
        model.Enabled = requirement.Enabled;

        var certifications = (await _certifications.GetEnabledAsync()).ToList();

        // A disabled certification a requirement still names stays in the list, so saving does not drop it.
        if (!string.IsNullOrEmpty(requirement.CertificationId)
            && certifications.All(certification => certification.ItemId != requirement.CertificationId)
            && await _certifications.FindByIdAsync(requirement.CertificationId) is { } current)
        {
            certifications.Add(current);
        }

        model.CertificationOptions = certifications
            .OrderBy(certification => certification.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(certification => new SelectListItem(certification.Name, certification.ItemId, certification.ItemId == requirement.CertificationId))
            .ToList();

        var roles = _services.GetService<IRoleService>() is { } roleService
            ? (await roleService.GetRoleNamesAsync()).Where(role => !_builtInRoles.Contains(role, StringComparer.OrdinalIgnoreCase)).ToList()
            : [];

        roles.AddRange(requirement.Roles.Where(role => !roles.Contains(role, StringComparer.OrdinalIgnoreCase)));

        model.RoleOptions = roles
            .Order(StringComparer.CurrentCultureIgnoreCase)
            .Select(role => new SelectListItem(role, role, requirement.Roles.Contains(role, StringComparer.OrdinalIgnoreCase)))
            .ToList();

        if (_services.GetService<IUserAudienceService>() is { } audiences)
        {
            model.AudiencesEnabled = true;
            model.AudienceOptions = (await audiences.ListAsync())
                .OrderBy(audience => audience.DisplayName ?? audience.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(audience => new SelectListItem(audience.DisplayName ?? audience.Name, audience.Name, string.Equals(audience.Name, requirement.AudienceName, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }
    }
}
