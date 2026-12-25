using CrestApps.OrchardCore.Psa.Portal.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Psa.Portal.Navigation;

/// <summary>
/// Puts the client portal in the account menu (<c>/account</c>), so the portal and the account lead to each other and to
/// the same pages: a Client Portal item, and each portal section that has an <see cref="PsaPortalSection.AccountMenuPosition"/>
/// (the sections whose page no other module adds to the menu), shown to the same people as on the portal.
/// </summary>
internal sealed class PsaPortalAccountMenu : NamedNavigationProvider
{
    /// <summary>
    /// The id of the Client Portal item.
    /// </summary>
    public const string PortalItemId = "account-portal";

    private readonly PsaPortalOptions _options;
    private readonly PsaPortalAccess _access;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IStringLocalizerFactory _localizerFactory;

    internal readonly IStringLocalizer S;

    public PsaPortalAccountMenu(
        IOptions<PsaPortalOptions> options,
        PsaPortalAccess access,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizerFactory localizerFactory,
        IStringLocalizer<PsaPortalAccountMenu> stringLocalizer)
        : base(UsersConstants.Account.MenuName)
    {
        _options = options.Value;
        _access = access;
        _httpContextAccessor = httpContextAccessor;
        _localizerFactory = localizerFactory;
        S = stringLocalizer;
    }

    protected override async ValueTask BuildAsync(NavigationBuilder builder)
    {
        var httpContext = _httpContextAccessor.HttpContext;

        if (httpContext?.User?.Identity?.IsAuthenticated != true)
        {
            return;
        }

        builder.Add(S["Client portal"], "1", portal => portal
            .Id(PortalItemId)
            .AddClass("fa-solid fa-building-user")
            .Url("~/portal"));

        var sections = _options.Sections.Values
            .Where(section => !string.IsNullOrEmpty(section.AccountMenuPosition))
            .OrderBy(section => section.Position)
            .ToList();

        if (sections.Count == 0)
        {
            return;
        }

        // Only an account's portal administrators see its administrators' sections, as on the portal page.
        var isAdministrator = sections.Any(section => section.AdministratorsOnly)
            && (await _access.GetViewerAsync(httpContext.User, httpContext.RequestAborted))?.IsAdministrator == true;

        foreach (var section in sections.Where(section => !section.AdministratorsOnly || isAdministrator))
        {
            builder.Add(_localizerFactory.Localize(section.Title), section.AccountMenuPosition, item => item
                .Id("account-portal-" + section.Name)
                .AddClass(section.Icon)
                .Url(section.Url));
        }
    }
}
