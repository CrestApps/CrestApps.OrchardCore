using CrestApps.Core.AI;
using CrestApps.OrchardCore.Agreements.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements;

/// <summary>
/// Registers the AI tools that change agreements whenever the Agreements and AI features are on: saving an agreement's
/// own fields and hours, copying one as a new Draft, and deleting a Draft. They need <c>ManageAgreements</c>, as the
/// Agreements page does; deleting asks for approval. The agreement record kind stays read-only, because with Work Orders
/// on the editor posts visit schedules the editor replay can't post.
/// </summary>
[Feature(AgreementsConstants.Features.Agreements)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AgreementToolsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementToolsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AgreementToolsAIToolsStartup(IStringLocalizer<AgreementToolsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SaveAgreementTool>(SaveAgreementTool.TheName)
            .WithTitle(S["Save Agreement"])
            .WithDescription(S["Creates an agreement with an account or changes one: name, status, account, period, time zone, the hours it covers and their rounding, the notice days before its end, and notes. Only the fields given change; a new agreement gets its number when saved. Field-service terms (visits, schedules, pricing) are changed with saveServiceAgreement."])
            .WithCategory(S["Agreements"])
            .Selectable();

        services.AddCoreAITool<CloneAgreementTool>(CloneAgreementTool.TheName)
            .WithTitle(S["Clone Agreement"])
            .WithDescription(S["Copies an agreement as a new Draft with its own number, such as for a renewal, with the same account, hours and other features' terms; a new name and period can be given. Activate it with saveAgreement when it should start."])
            .WithCategory(S["Agreements"])
            .Selectable();

        services.AddCoreAITool<DeleteAgreementTool>(DeleteAgreementTool.TheName)
            .WithTitle(S["Delete Agreement"])
            .WithDescription(S["Deletes an agreement whose status is Draft. An agreement in any other status can't be deleted; cancel it with saveAgreement (status Canceled) instead. It can't be undone."])
            .WithCategory(S["Agreements"])
            .AsDestructive()
            .Selectable();
    }
}
