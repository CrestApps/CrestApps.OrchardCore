using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Localization;
using OrchardCore.Localization.Data;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.DataLocalization.Access;

/// <summary>
/// Checks the permission to manage the dynamic translations, or the one for the culture a call names.
/// </summary>
internal sealed class ManageCultureTranslationsPolicy : AIToolPermissionPolicy
{
    private readonly ILocalizationService _localizationService;

    /// <summary>
    /// Initializes a new instance of the <see cref="ManageCultureTranslationsPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="localizationService">The localization service.</param>
    public ManageCultureTranslationsPolicy(
        IAuthorizationService authorizationService,
        ILocalizationService localizationService)
        : base(authorizationService)
    {
        _localizationService = localizationService;
    }

    /// <inheritdoc/>
    public override Permission Permission => DataLocalizationPermissions.ManageTranslations;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        if (await AuthorizationService.AuthorizeAsync(user, Permission))
        {
            return true;
        }

        foreach (var culture in await _localizationService.GetSupportedCulturesAsync())
        {
            if (await IsAuthorizedAsync(user, culture))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // This permission also covers a culture the site does not have, so the tool can say which ones there are.
        if (await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Allow();
        }

        context.Arguments.TryGetFirstString("culture", out var given);

        var culture = DynamicTranslationToolSupport.FindCulture(await _localizationService.GetSupportedCulturesAsync(), given);

        return culture is not null && await IsAuthorizedAsync(context.User, culture)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse($"The current user may not change the translations of the culture '{given?.Trim()}'.");
    }

    private Task<bool> IsAuthorizedAsync(ClaimsPrincipal user, string culture)
    {
        return AuthorizationService.AuthorizeAsync(user, DataLocalizationPermissions.CreateCulturePermission(culture, DynamicTranslationToolSupport.GetDisplayName(culture)));
    }
}
