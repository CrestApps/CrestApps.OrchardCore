using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Agreements.Invoicing.AI;
using CrestApps.OrchardCore.Agreements.Invoicing.AI.Access;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements.Invoicing;

/// <summary>
/// Adds the AI tools that show what agreements will be billed for and bill them, when the Orchard Core AI Agent feature is
/// on. The Billing agent of Invoicing carries them.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<PreviewAgreementBillingTool>(PreviewAgreementBillingTool.TheName)
            .WithTitle(S["Preview agreement billing"])
            .WithDescription(S["Shows what agreements will be invoiced for until a day, and what isn't billed and why, without billing anything."])
            .WithCategory(S["Agreements"])
            .AsRead()
            .RequirePolicy<PreviewAgreementBillingPolicy>()
            .Selectable();

        services.AddCoreAITool<BillAgreementsTool>(BillAgreementsTool.TheName)
            .WithTitle(S["Bill agreements"])
            .WithDescription(S["Makes the invoices of agreements that are due, for one agreement or for all, and issues, sends or charges them as each agreement says."])
            .WithCategory(S["Agreements"])
            .AsExternal()
            .RequirePolicy<BillAgreementsPolicy>()
            .Selectable();

        services.AddAIToolCallDescriber<AgreementBillingCallDescriber>(BillAgreementsTool.TheName);
    }
}
