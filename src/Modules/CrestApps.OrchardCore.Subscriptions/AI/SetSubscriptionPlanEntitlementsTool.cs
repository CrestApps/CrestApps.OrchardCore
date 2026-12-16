using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.Subscriptions.AI;

/// <summary>
/// Sets the roles a subscription plan grants its subscribers while their subscription is current, as the plan's
/// Subscription Entitlement card does, with its rule (<see cref="SubscriptionEntitlementRules"/>): roles the site has,
/// each once. Where the card would drop a role the site doesn't have, the tool refuses it. The roles are copied onto a
/// subscription when it starts, so existing subscribers keep what they were sold. It needs <c>EditContent</c> on the
/// plan, as the product editor, and publishes the change unless asked to save a draft (<see cref="ProductChangeService"/>).
/// </summary>
internal sealed class SetSubscriptionPlanEntitlementsTool : SubscriptionsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setSubscriptionPlanEntitlements";

    private static readonly JsonElement _jsonSchema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "contentItemId": { "type": "string", "description": "The subscription plan's content item id, from listProducts." },
            "roleNames": {
              "type": "array",
              "items": { "type": "string" },
              "description": "Every role a subscriber holds while their subscription is current, replacing the current list; an empty list grants no role. Never Anonymous, Authenticated or Administrator."
            },
            "publish": { "type": "boolean", "description": "{{ProductChangeService.PublishDescription}}" }
          },
          "required": ["contentItemId", "roleNames"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets the roles a subscription plan grants its subscribers while their subscription is current. Existing subscribers keep the roles they were sold.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var products = ProductChangeService.From(services);
        var (latest, type, error) = await products.LoadAsync(ReadString(arguments, "contentItemId"));

        if (latest is null)
        {
            return error;
        }

        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(caller, CommonPermissions.EditContent, latest))
        {
            return NotAllowedMessage;
        }

        if (!ProductChangeService.HasPart(type, nameof(SubscriptionEntitlementPart)))
        {
            return $"Nothing was changed: the product type '{latest.ContentType}' has no Subscription Entitlement part, so its plans grant no roles. Add the part to the content type first.";
        }

        if (ReadJson(arguments, "roleNames") is not { ValueKind: JsonValueKind.Array } list ||
            list.EnumerateArray().Any(entry => entry.ValueKind != JsonValueKind.String))
        {
            return "Nothing was changed: roleNames must be a list of role names; an empty list grants no role.";
        }

        var roleService = services.GetRequiredService<IRoleService>();
        var available = (await roleService.GetRoleNamesAsync()).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        var roleNames = SubscriptionEntitlementRules.Normalize(list.EnumerateArray().Select(entry => entry.GetString()), available, out var unknown);

        if (unknown.Count > 0)
        {
            return $"Nothing was changed: the site has no role named {string.Join(", ", unknown.Select(name => $"'{name}'"))}. Its roles are: {string.Join(", ", available)}.";
        }

        // As a membership product: nobody buys their way into the site's own roles.
        foreach (var roleName in roleNames)
        {
            if (await roleService.IsSystemRoleAsync(roleName))
            {
                return $"Nothing was changed: a plan can't give the role '{roleName}'. Everyone is in Anonymous and Authenticated already, and Administrator may do everything.";
            }
        }

        var (item, published, saveError) = await products.SaveAsync(caller, latest, ReadBool(arguments, "publish") != false, version =>
            version.Alter<SubscriptionEntitlementPart>(part => part.RoleNames = roleNames));

        if (item is null)
        {
            return saveError;
        }

        return Json(new
        {
            contentItemId = item.ContentItemId,
            plan = item.DisplayText,
            roleNames = item.TryGet<SubscriptionEntitlementPart>(out var saved) ? saved.RoleNames ?? [] : [],
            published,
            message = (published ? "The plan's roles were saved and published." : "The plan's roles were saved in a draft; new subscriptions get them once the plan is published.")
                + " Subscriptions that already started keep the roles they were sold.",
        });
    }
}
