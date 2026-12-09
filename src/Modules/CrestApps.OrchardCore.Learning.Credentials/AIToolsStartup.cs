using CrestApps.Core.AI;
using CrestApps.OrchardCore.Learning.Credentials.AITools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Credentials;

/// <summary>
/// Registers the digital credential AI tools when the Digital Credentials and Orchard Core AI Agent features are on:
/// find, read, award, revoke and verify credentials, set up a credential's definition, and the learner's own credentials.
/// They sit on learning-credentials-agent and my-learning-records-agent; verifyCredential works for visitors too.
/// </summary>
[Feature(CredentialsConstants.Features.DigitalCredentials)]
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
        services.AddCoreAITool<ListCredentialAwardsTool>(ListCredentialAwardsTool.TheName)
            .WithTitle(S["List Credential Awards"])
            .WithDescription(S["Lists digital credential awards filtered by recipient, credential, status (active, expired, revoked) and days of issue."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<GetCredentialAwardTool>(GetCredentialAwardTool.TheName)
            .WithTitle(S["Get Credential Award"])
            .WithDescription(S["Reads one credential award: recipient, credential, the rule that gave it, dates, status and the verification link."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<AwardCredentialTool>(AwardCredentialTool.TheName)
            .WithTitle(S["Award Credential"])
            .WithDescription(S["Awards a digital credential by hand to a person, with a reason. It is signed, verifiable in public, and the learner is notified."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite()
            .RequireApproval();

        services.AddCoreAITool<RevokeCredentialAwardTool>(RevokeCredentialAwardTool.TheName)
            .WithTitle(S["Revoke Credential Award"])
            .WithDescription(S["Revokes a credential award with a reason, or the credential a completed enrollment under review earned. The public status list shows it and the learner is notified."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsDestructive();

        services.AddCoreAITool<VerifyCredentialTool>(VerifyCredentialTool.TheName)
            .WithTitle(S["Verify Credential"])
            .WithDescription(S["Verifies a digital credential from its public code or link, as its public verification page does. Works for visitors too."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<SaveCredentialDefinitionTool>(SaveCredentialDefinitionTool.TheName)
            .WithTitle(S["Save Credential Definition"])
            .WithDescription(S["Creates or changes a digital credential's definition and publishes it: what it states, its criteria, type, validity, tags, the rules that award it and its alignments."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<ListMyCredentialsTool>(ListMyCredentialsTool.TheName)
            .WithTitle(S["My Credentials"])
            .WithDescription(S["Lists the signed-in learner's digital credentials with status and the public verification link."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<SetMyCredentialNameVisibilityTool>(SetMyCredentialNameVisibilityTool.TheName)
            .WithTitle(S["Set My Credential Name Visibility"])
            .WithDescription(S["Shows or hides the signed-in learner's name on a credential's public verification page."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite()
            .RequireApproval();
    }
}
