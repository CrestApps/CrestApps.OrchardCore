using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Signatures.Navigation;

/// <summary>
/// Adds <b>Signature requests</b> to the Content menu and <b>Signatures</b> to the Settings menu.
/// </summary>
internal sealed class SignaturesAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _settingsRouteValues = new()
    {
        { "area", "OrchardCore.Settings" },
        { "groupId", SignaturesConstants.SettingsGroupId },
    };

    internal readonly IStringLocalizer S;

    public SignaturesAdminMenu(IStringLocalizer<SignaturesAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        // Signature requests are shared records every module that asks for a signature makes, so they sit under Content,
        // like Waivers and Agreements. The id and position are Orchard's Contents menu's, so the items merge with it.
        builder.Add(S["Content"], NavigationConstants.AdminMenuContentPosition, content => content
            .AddClass("content")
            .Id("content")
            .Add(S["Signature requests"], S["Signature requests"].PrefixPosition(), requests => requests
                .Id("signatureRequests")
                .Action("Index", "SignatureRequests", SignaturesConstants.Features.Signatures)
                .Permission(SignaturesPermissions.ViewSignatureRequests)
                .LocalNav()));

        builder.Add(S["Settings"], settings => settings
            .Add(S["Signatures"], S["Signatures"].PrefixPosition(), signatures => signatures
                .Id("signaturesSettings")
                .Action("Index", "Admin", _settingsRouteValues)
                .Permission(SignaturesPermissions.ManageSignatureRequests)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
