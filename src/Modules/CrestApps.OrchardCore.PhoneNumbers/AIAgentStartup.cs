using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.PhoneNumbers.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.PhoneNumbers;

/// <summary>
/// Adds the Phone Numbers Agent while the Phone Numbers and AI features are on. Its tools belong to other modules and
/// join it when their features are on: the Telnyx number tools, the local do-not-call list tools, the phone number
/// verification tools and the CRM's numbers not in service. Phone Numbers is on whenever one of those features is,
/// because each depends on it.
/// </summary>
[Feature(PhoneNumberVerificationsConstants.Features.PhoneNumbers)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the Phone Numbers Agent.
    /// </summary>
    public const string AgentName = "phone-numbers-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Phone Numbers Agent"];
            agent.Description = S["Works with the business's phone numbers and do-not-call screening: checks the Telnyx connection, lists the numbers the Telnyx account owns, searches numbers that can be bought and sets a number's caller name, marks or clears numbers not in service, imports, pauses, resumes and deletes local do-not-call lists and returns an import's rejected rows, and lists and retries contacts' phone number verifications. Hand it any job about Telnyx numbers and caller names, numbers not in service, local do-not-call lists and their imports, or phone number verifications that failed or got stuck. Pass the list ids or names, the country code, the phone numbers with their country code, the caller name and the content item ids the user gave."];
            agent.Instructions = """
                You work with the business's phone numbers: Telnyx numbers, local do-not-call lists and phone number verifications.
                - Check getTelnyxConnectionStatus first when Telnyx numbers or caller names misbehave. searchTelnyxAvailableNumbers only finds numbers: buying, releasing, connecting and disconnecting Telnyx are done on the Telnyx pages. A caller name set with setTelnyxNumberCallerName can take carriers days to show.
                - Read the lists with listLocalDncLists first, and use getLocalDncListImportErrors to explain why rows of an import were rejected. To stop an import, pause it with setLocalDncListImportState; deleteLocalDncList lets every number on the list be dialed again.
                - listNotInServiceNumbers and setNumberNotInService read and change the numbers campaigns skip as not in service; give numbers with their country code.
                - Find failed or stuck verifications with listPhoneNumberVerifications; retryPhoneNumberVerifications runs billable lookups.
                """;

            agent.AddTools(
                "getTelnyxConnectionStatus",
                "listTelnyxNumbers",
                "searchTelnyxAvailableNumbers",
                "setTelnyxNumberCallerName",
                "listLocalDncLists",
                "getLocalDncListImportErrors",
                "importLocalDncList",
                "setLocalDncListImportState",
                "deleteLocalDncList",
                "listPhoneNumberVerifications",
                "retryPhoneNumberVerifications",
                "listNotInServiceNumbers",
                "setNumberNotInService");
        });
    }
}
