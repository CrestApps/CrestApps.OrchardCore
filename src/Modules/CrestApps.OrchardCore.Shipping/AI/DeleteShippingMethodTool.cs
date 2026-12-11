using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Shipping.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Shipping.AI;

/// <summary>
/// Removes a shipping method from its zone, as the method's Delete button does: buyers in the zone can no longer choose
/// it, and orders that used it keep their shipping. It needs <c>ManageShipping</c>. This is an exception to "no dedicated
/// CRUD for setup records": a method is a row of its zone, which the <c>shippingZone</c> record kind cannot post.
/// </summary>
internal sealed class DeleteShippingMethodTool : ShippingAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteShippingMethod";

    private static readonly JsonElement _jsonSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "zoneId": { "type": "string", "description": "The shipping zone's id, from listRecords with the kind shippingZone." },
            "methodId": { "type": "string", "description": "The method's id, from getRecord of the zone." }
          },
          "required": ["zoneId", "methodId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Removes a shipping method from its zone, so buyers in the zone can no longer choose it.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => ShippingPermissions.ManageShipping;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var manager = services.GetRequiredService<INamedCatalogManager<ShippingZone>>();
        var zoneId = ReadString(arguments, "zoneId");
        var zone = zoneId is null ? null : await manager.FindByIdAsync(zoneId, cancellationToken);

        if (zone is null)
        {
            return $"Nothing was deleted: no shipping zone has the id '{zoneId}'. Use listRecords with the kind shippingZone to find it.";
        }

        var methodId = ReadString(arguments, "methodId");

        if ((methodId is null ? null : zone.FindMethod(methodId)) is not { } method)
        {
            return $"Nothing was deleted: the zone '{zone.Name}' has no method with the id '{methodId}'. Use getRecord with the kind shippingZone for its methods.";
        }

        zone.Methods.Remove(method);
        await manager.UpdateAsync(zone, cancellationToken: cancellationToken);

        return Json(new
        {
            zoneId = zone.ItemId,
            zone = zone.Name,
            methodId = method.MethodId,
            deleted = true,
            message = $"The shipping method {method.Name} was deleted from the zone {zone.Name}. Orders that used it keep their shipping.",
            methodsLeft = zone.Methods.Count,
        });
    }
}
