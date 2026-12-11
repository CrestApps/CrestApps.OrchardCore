using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.Memberships.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Memberships.AI;

/// <summary>
/// Lists the signed-in customer's own memberships, as their Memberships page does
/// (<see cref="MemberMembershipsExtensions.ListForMemberAsync"/>): what each is, the roles it puts them in, its status and
/// when it started and ends, in their time zone. It acts only for the caller and takes no user. Like that page, it needs
/// only a signed-in customer.
/// </summary>
internal sealed class ListMyMembershipsTool : MembershipsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listMyMemberships";

    private static readonly JsonElement _jsonSchema = Schema("""
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the signed-in customer's own memberships with their roles, status, start and end date.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var userId = caller.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            return NotAllowedMessage;
        }

        var memberships = await services.GetRequiredService<IMembershipStore>().ListForMemberAsync(userId, cancellationToken);
        var items = new List<object>();

        foreach (var membership in memberships)
        {
            items.Add(new
            {
                membership = membership.Title,
                roles = membership.RoleNames,
                status = membership.Status switch
                {
                    MembershipStatus.Active => "active",
                    MembershipStatus.Expired => "expired",
                    _ => "endedEarly",
                },
                startedAt = await LocalTimeAsync(services, membership.StartsUtc),
                endsAt = await LocalTimeAsync(services, membership.EndsUtc),
                endless = membership.Status == MembershipStatus.Active && membership.EndsUtc is null ? true : (bool?)null,
            });
        }

        return Json(new
        {
            items,
            total = items.Count,
            message = items.Count == 0 ? "You have no memberships." : null,
        });
    }
}
