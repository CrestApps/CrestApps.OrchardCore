using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.ProfessionalServices.Services;

/// <summary>
/// The company profile: the site's name and time zone, under Settings > General.
/// </summary>
internal sealed class CompanyProfileChecklistStep : IProfessionalServicesChecklistStep
{
    private readonly ISiteService _siteService;
    internal readonly IStringLocalizer S;

    public CompanyProfileChecklistStep(ISiteService siteService, IStringLocalizer<CompanyProfileChecklistStep> stringLocalizer)
    {
        _siteService = siteService;
        S = stringLocalizer;
    }

    public string Key => "company";

    public int Position => 10;

    public LocalizedString Title => S["Company profile"];

    public LocalizedString Hint => S["Your company's name and the time zone the site shows times in."];

    public string GetUrl(IUrlHelper url)
        => url.Action("Index", "Admin", new { area = "OrchardCore.Settings", groupId = "general" });

    public async Task<bool> IsDoneAsync(CancellationToken cancellationToken = default)
    {
        var site = await _siteService.GetSiteSettingsAsync();

        return !string.IsNullOrWhiteSpace(site.SiteName) && !string.IsNullOrWhiteSpace(site.TimeZoneId);
    }
}

/// <summary>
/// The e-mail addresses: the e-mail provider the site sends from, under Settings > Communication > Email.
/// </summary>
internal sealed class EmailChecklistStep : IProfessionalServicesChecklistStep
{
    // Read from the site's properties, so the Professional Services module needs no reference to the e-mail module for one setting.
    private const string EmailSettingsName = "EmailSettings";
    private const string DefaultProviderName = "DefaultProviderName";

    private readonly ISiteService _siteService;
    internal readonly IStringLocalizer S;

    public EmailChecklistStep(ISiteService siteService, IStringLocalizer<EmailChecklistStep> stringLocalizer)
    {
        _siteService = siteService;
        S = stringLocalizer;
    }

    public string Key => "email";

    public int Position => 20;

    public LocalizedString Title => S["E-mail addresses"];

    public LocalizedString Hint => S["The e-mail provider and address the site sends notices and ticket replies from."];

    public string GetUrl(IUrlHelper url)
        => url.Action("Index", "Admin", new { area = "OrchardCore.Settings", groupId = "email" });

    public async Task<bool> IsDoneAsync(CancellationToken cancellationToken = default)
    {
        var site = await _siteService.GetSiteSettingsAsync();

        return site.Properties[EmailSettingsName] is JsonObject settings &&
            settings[DefaultProviderName] is JsonValue value &&
            value.TryGetValue<string>(out var provider) &&
            !string.IsNullOrWhiteSpace(provider);
    }
}

/// <summary>
/// The business hours: a schedule in use.
/// </summary>
internal sealed class BusinessHoursChecklistStep : IProfessionalServicesChecklistStep
{
    private readonly ICatalog<BusinessHoursSchedule> _schedules;
    internal readonly IStringLocalizer S;

    public BusinessHoursChecklistStep(ICatalog<BusinessHoursSchedule> schedules, IStringLocalizer<BusinessHoursChecklistStep> stringLocalizer)
    {
        _schedules = schedules;
        S = stringLocalizer;
    }

    public string Key => "hours";

    public int Position => 30;

    public LocalizedString Title => S["Business hours"];

    public LocalizedString Hint => S["The hours the service desk works, which service level targets are counted in."];

    public string GetUrl(IUrlHelper url)
        => url.RouteUrl("BusinessHoursSchedulesIndex");

    public async Task<bool> IsDoneAsync(CancellationToken cancellationToken = default)
        => (await _schedules.GetAllAsync(cancellationToken)).Any(schedule => schedule.Enabled);
}

/// <summary>
/// The service level policies of tickets.
/// </summary>
internal sealed class ServiceLevelsChecklistStep : IProfessionalServicesChecklistStep
{
    private readonly IServiceLevelPolicyManager _policies;
    internal readonly IStringLocalizer S;

    public ServiceLevelsChecklistStep(IServiceLevelPolicyManager policies, IStringLocalizer<ServiceLevelsChecklistStep> stringLocalizer)
    {
        _policies = policies;
        S = stringLocalizer;
    }

    public string Key => "sla";

    public int Position => 40;

    public LocalizedString Title => S["SLA policies"];

    public LocalizedString Hint => S["How fast tickets get a response and a resolution, such as Gold, Silver and Bronze."];

    public string GetUrl(IUrlHelper url)
        => url.RouteUrl("ServiceLevelPoliciesIndex");

    public async Task<bool> IsDoneAsync(CancellationToken cancellationToken = default)
        => (await _policies.ListByScopeAsync(TicketsConstants.ServiceLevelScope, cancellationToken)).Count > 0;
}

/// <summary>
/// The Time Tracker stages and an active rate card.
/// </summary>
internal sealed class StagesAndRatesChecklistStep : IProfessionalServicesChecklistStep
{
    private readonly ITimeStageManager _stages;
    private readonly IRateCardManager _cards;
    internal readonly IStringLocalizer S;

    public StagesAndRatesChecklistStep(ITimeStageManager stages, IRateCardManager cards, IStringLocalizer<StagesAndRatesChecklistStep> stringLocalizer)
    {
        _stages = stages;
        _cards = cards;
        S = stringLocalizer;
    }

    public string Key => "rates";

    public int Position => 50;

    public LocalizedString Title => S["Stages and rates"];

    public LocalizedString Hint => S["The stages time is tracked in, and an active rate card that bills it."];

    public string GetUrl(IUrlHelper url)
        => url.RouteUrl("RateCardsIndex");

    public async Task<bool> IsDoneAsync(CancellationToken cancellationToken = default)
        => (await _stages.GetAllAsync(cancellationToken)).Any(stage => stage.Enabled) &&
            (await _cards.GetAllAsync(cancellationToken)).Any(card => card.Status == RateCardStatus.Active);
}

/// <summary>
/// The agreements accounts are on. Only when Agreements is enabled.
/// </summary>
internal sealed class AgreementsChecklistStep : IProfessionalServicesChecklistStep
{
    private readonly IAgreementManager _agreements;
    internal readonly IStringLocalizer S;

    public AgreementsChecklistStep(IAgreementManager agreements, IStringLocalizer<AgreementsChecklistStep> stringLocalizer)
    {
        _agreements = agreements;
        S = stringLocalizer;
    }

    public string Key => "agreements";

    public int Position => 60;

    public LocalizedString Title => S["Agreement types"];

    public LocalizedString Hint => S["The agreements your accounts are on, such as managed services or blocks of hours."];

    public string GetUrl(IUrlHelper url)
        => url.RouteUrl("AgreementsIndex");

    public async Task<bool> IsDoneAsync(CancellationToken cancellationToken = default)
        => (await _agreements.GetAllAsync(cancellationToken)).Any();
}

/// <summary>
/// The accounts and their contacts, imported or added.
/// </summary>
internal sealed class AccountsChecklistStep : IProfessionalServicesChecklistStep
{
    private readonly ISession _session;
    internal readonly IStringLocalizer S;

    public AccountsChecklistStep(ISession session, IStringLocalizer<AccountsChecklistStep> stringLocalizer)
    {
        _session = session;
        S = stringLocalizer;
    }

    public string Key => "accounts";

    public int Position => 70;

    public LocalizedString Title => S["Import accounts and contacts"];

    public LocalizedString Hint => S["The businesses you serve and the people at them, from a file or one by one."];

    public string GetUrl(IUrlHelper url)
        => url.Action("List", "Admin", new { area = "OrchardCore.Contents", contentTypeId = AccountsConstants.ContentTypes.Account });

    public async Task<bool> IsDoneAsync(CancellationToken cancellationToken = default)
        => await _session.QueryIndex<ContentItemIndex>(index => index.ContentType == AccountsConstants.ContentTypes.Account && index.Latest)
            .CountAsync(cancellationToken) > 0;
}

/// <summary>
/// The staff: at least one staff member.
/// </summary>
internal sealed class StaffChecklistStep : IProfessionalServicesChecklistStep
{
    private readonly IStaffMemberManager _staff;
    internal readonly IStringLocalizer S;

    public StaffChecklistStep(IStaffMemberManager staff, IStringLocalizer<StaffChecklistStep> stringLocalizer)
    {
        _staff = staff;
        S = stringLocalizer;
    }

    public string Key => "staff";

    public int Position => 80;

    public LocalizedString Title => S["Invite staff"];

    public LocalizedString Hint => S["The people who work tickets and track time, each with a user to sign in with."];

    public string GetUrl(IUrlHelper url)
        => url.RouteUrl("StaffIndex");

    public async Task<bool> IsDoneAsync(CancellationToken cancellationToken = default)
        => (await _staff.SearchAsync(new(), 0, 1, cancellationToken)).Count > 0;
}
