using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>Uses the contact editor's background rebuild after checking access to AI memory and the specific contact.</summary>
internal sealed class RebuildContactAIMemoryTool : AIFunction
{
    public const string TheName = "rebuildContactAIMemory";

    public override string Name => TheName;

    public override string Description => "Queues replacement of a contact's AI memory from past conversations. This can overwrite manual edits and uses one model call per conversation.";

    public override JsonElement JsonSchema { get; } = JsonElement.Parse("""
        {"type":"object","properties":{"contactId":{"type":"string"}},"required":["contactId"],"additionalProperties":false}
        """);

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;
        var caller = AIModuleTools.GetCaller(services);
        var authorization = services.GetRequiredService<IAuthorizationService>();

        if (caller is null || !await authorization.AuthorizeAsync(caller, AIPermissions.ManageAIProfiles))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!arguments.TryGetFirstString("contactId", out var id) || string.IsNullOrWhiteSpace(id))
        {
            return "Nothing was queued. Give the contact id.";
        }

        var contact = await services.GetRequiredService<IContentManager>().GetAsync(id, VersionOptions.Latest);

        if (contact is null || !contact.Has<OmnichannelContactPart>() || !await authorization.AuthorizeAsync(caller, CommonPermissions.EditContent, contact))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        cancellationToken.ThrowIfCancellationRequested();
        DeferredWork.Add("omnichannel_contact_memory_rebuild", scope => OmnichannelContactMemoryRebuild.RunAsync(scope.ServiceProvider, id));

        return "The contact memory rebuild was queued. Check the note again after processing finishes.";
    }
}
