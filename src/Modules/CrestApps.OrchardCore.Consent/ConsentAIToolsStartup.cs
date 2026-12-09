using CrestApps.Core.AI;
using CrestApps.OrchardCore.Consent.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Consent;

/// <summary>
/// Registers the self-service e-mail preferences AI tools when the Orchard Core AI Agent feature is on: a signed-in
/// person reads and changes the preferences of their own confirmed account e-mail, as the e-mail preferences page lets
/// anyone with an unsubscribe link do. They take no address. They are direct tools of the assistant on any site, and the
/// store's my-account agent also carries them.
/// </summary>
[Feature(ConsentConstants.Features.Consent)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class ConsentAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConsentAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ConsentAIToolsStartup(IStringLocalizer<ConsentAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListMyEmailPreferencesTool>(ListMyEmailPreferencesTool.TheName)
            .WithTitle(S["List My E-mail Preferences"])
            .WithDescription(S["Shows the signed-in person's own e-mail preferences for their confirmed account e-mail: each newsletter or mailing list they get or may join, and whether all marketing e-mail to them is stopped."])
            .WithCategory(S["E-mail Preferences"])
            .Selectable();

        services.AddCoreAITool<UpdateMyEmailPreferencesTool>(UpdateMyEmailPreferencesTool.TheName)
            .WithTitle(S["Update My E-mail Preferences"])
            .WithDescription(S["Switches the signed-in person's own newsletters and mailing lists on or off, or stops all marketing e-mail to their confirmed account e-mail. Switching a list on may send a confirmation e-mail."])
            .WithCategory(S["E-mail Preferences"])
            .AsExternal()
            .Selectable();
    }
}
