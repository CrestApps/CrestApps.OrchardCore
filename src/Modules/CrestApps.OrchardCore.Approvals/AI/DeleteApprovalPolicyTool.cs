using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Approvals.AI;

/// <summary>
/// Deletes an approval policy, as the Delete action of Approvals › Policies does, with
/// <see cref="ApprovalsPermissions.ManageApprovalPolicies"/>. This is an exception to "no dedicated CRUD tools for setup
/// records": the <c>approvalPolicy</c> record kind can't be written (see <see cref="SaveApprovalPolicyTool"/>), so its
/// delete goes with the save tool. The page refuses no policy, so neither does the tool: a request already made keeps
/// its own copy of the stages it was made with. The tool says how many requests under the policy are still waiting.
/// Deleting can't be undone, so the tool asks for approval.
/// </summary>
internal sealed class DeleteApprovalPolicyTool : ApprovalsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteApprovalPolicy";

    /// <summary>
    /// The answer to a caller who may not manage approval policies.
    /// </summary>
    public const string NotPermitted = "Nothing was deleted: the user may not manage approval policies.";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "id": { "type": "string", "description": "The ID or technical name of the policy, from listRecords with the kind approvalPolicy." }
      },
      "required": ["id"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes an approval policy, as Approvals › Policies does. New requests of its type are then decided under another policy that matches, and requests already made keep the stages they were made with. It can't be undone; to stop using a policy for a while, set enabled to false with saveApprovalPolicy instead.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!await IsAuthorizedAsync(services, caller, ApprovalsPermissions.ManageApprovalPolicies))
        {
            return NotPermitted;
        }

        if (ReadString(arguments, "id") is not { } key)
        {
            return "Nothing was deleted: give the policy's ID or name. Use listRecords with the kind approvalPolicy to find it.";
        }

        var manager = services.GetRequiredService<INamedCatalogManager<ApprovalPolicy>>();

        if ((await manager.FindByIdAsync(key, cancellationToken) ?? await manager.FindByNameAsync(key, cancellationToken)) is not { } policy)
        {
            return $"Nothing was deleted: no approval policy has the ID or name '{key}'. Use listRecords with the kind approvalPolicy to find it.";
        }

        var (waiting, _) = await services.GetRequiredService<IApprovalRequestStore>().ListPageAsync(
            new ApprovalRequestQuery { PolicyId = policy.ItemId, Status = ApprovalStatus.Pending },
            0,
            1,
            cancellationToken);

        if (!await manager.DeleteAsync(policy, cancellationToken))
        {
            return "Nothing was deleted: the policy could not be deleted. Read it again with getRecord and try again.";
        }

        return Json(new
        {
            deleted = true,
            id = policy.ItemId,
            name = policy.Name,
            title = policy.Title,
            waitingRequests = waiting,
            message = waiting > 0
                ? $"The approval policy has been removed. The {waiting} request(s) still waiting under it keep the stages they were made with."
                : "The approval policy has been removed.",
        });
    }
}
