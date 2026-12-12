using CrestApps.OrchardCore.Commerce;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Skills.Navigation;

/// <summary>
/// Adds My certificates to the storefront account menu, for people who may add their own certificates.
/// </summary>
internal sealed class SkillsAccountMenu : NamedNavigationProvider
{
    internal readonly IStringLocalizer S;

    public SkillsAccountMenu(IStringLocalizer<SkillsAccountMenu> stringLocalizer)
        : base(CommerceConstants.Account.MenuName)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["My certificates"], "30.5", certificates => certificates
            .Id("account-skills-certificates")
            .AddClass("fa-solid fa-id-card")
            .Url(SkillsConstants.MyCertificatesUrl)
            .Permission(SkillsPermissions.SubmitOwnCertificates));

        return ValueTask.CompletedTask;
    }
}
