using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.Memberships.Services;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.Memberships.AI;

/// <summary>
/// Sets the roles a membership product puts its buyers in and how many days one unit lasts, as the product's Membership
/// card does, with its rules (<see cref="MembershipPartRules"/>): at least one role, only roles the site has, never
/// Anonymous, Authenticated or Administrator, and from 0 (it doesn't end) to 3650 days. Where the card silently drops a
/// role it can't use, the tool refuses it. Members who already bought keep the roles and end date they got. Fields left out
/// keep their values. It needs <c>EditContent</c> on the product, as the product editor, and publishes the change unless asked to save a draft (<see cref="ProductChangeService"/>).
/// </summary>
internal sealed class SetProductMembershipTool : MembershipsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setProductMembership";

    private static readonly JsonElement _jsonSchema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "contentItemId": { "type": "string", "description": "The membership product's content item id, from listProducts." },
            "roleNames": {
              "type": "array",
              "items": { "type": "string" },
              "description": "Every role a buyer is put in, replacing the current list; at least one. Anonymous, Authenticated and Administrator can't be given. Left out keeps the roles."
            },
            "durationDays": { "type": "integer", "description": "How many days one unit lasts, from 0 (the membership doesn't end) to 3650; buying more units, or buying again while a member, adds their days. Left out keeps it." },
            "publish": { "type": "boolean", "description": "{{ProductChangeService.PublishDescription}}" }
          },
          "required": ["contentItemId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets the roles a membership product puts its buyers in and how many days one unit lasts. Fields left out keep their values.";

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

        if (!ProductChangeService.HasPart(type, nameof(MembershipPart)))
        {
            return $"Nothing was changed: the product type '{latest.ContentType}' has no Membership part, so its products give no roles. Add the part to the content type first.";
        }

        var current = latest.TryGet<MembershipPart>(out var currentPart) ? currentPart : new MembershipPart();
        var roleNames = current.RoleNames ?? [];
        var durationDays = current.DurationDays;

        if (arguments.ContainsKey("roleNames"))
        {
            var (roles, roleError) = await ReadRolesAsync(arguments, services.GetRequiredService<IRoleService>());

            if (roles is null)
            {
                return roleError;
            }

            roleNames = roles;
        }

        if (arguments.ContainsKey("durationDays"))
        {
            if (!TryReadInt(arguments, "durationDays", out var days) || days is null || !MembershipPartRules.IsDuration(days.Value))
            {
                return $"Nothing was changed: enter a number of days from 0 (the membership doesn't end) to {MembershipPartRules.MaxDurationDays}.";
            }

            durationDays = days.Value;
        }

        if (roleNames.Length == 0)
        {
            return "Nothing was changed: choose at least one role for members.";
        }

        var (item, published, saveError) = await products.SaveAsync(caller, latest, ReadBool(arguments, "publish") != false, version =>
            version.Alter<MembershipPart>(part =>
            {
                part.RoleNames = roleNames;
                part.DurationDays = durationDays;
            }));

        if (item is null)
        {
            return saveError;
        }

        var saved = item.TryGet<MembershipPart>(out var savedPart) ? savedPart : new MembershipPart();

        return Json(new
        {
            contentItemId = item.ContentItemId,
            product = item.DisplayText,
            roleNames = saved.RoleNames,
            durationDays = saved.DurationDays,
            endless = saved.DurationDays == 0 ? true : (bool?)null,
            published,
            message = (published ? "The membership was saved and published." : "The membership was saved in a draft; the shop uses it once the product is published.")
                + " Later purchases get these roles and this length; members who already bought keep what they got.",
        });
    }

    // Reads the roles: each one the site has and a membership may give, written as the site writes it.
    private static async Task<(string[] Roles, string Error)> ReadRolesAsync(AIFunctionArguments arguments, IRoleService roleService)
    {
        if (ReadJson(arguments, "roleNames") is not { } element || element.ValueKind != JsonValueKind.Array)
        {
            return (null, "Nothing was changed: roleNames must be a list of role names.");
        }

        var available = await MembershipPartRules.GetRolesAsync(roleService);
        var roles = new List<string>();

        foreach (var entry in element.EnumerateArray())
        {
            var name = entry.ValueKind == JsonValueKind.String ? entry.GetString()?.Trim() : null;

            if (string.IsNullOrEmpty(name))
            {
                return (null, "Nothing was changed: each role must be a role's name.");
            }

            if (MembershipPartRules.IsExcluded(name))
            {
                return (null, $"Nothing was changed: a membership can't give the role '{name}'. Everyone is in Anonymous and Authenticated already, and no purchase may make anyone an Administrator.");
            }

            var match = available.FirstOrDefault(role => string.Equals(role, name, StringComparison.OrdinalIgnoreCase));

            if (match is null)
            {
                return (null, $"Nothing was changed: the site has no role '{name}'. The roles a membership can give are: {string.Join(", ", available)}.");
            }

            if (!roles.Contains(match, StringComparer.OrdinalIgnoreCase))
            {
                roles.Add(match);
            }
        }

        return ([.. roles], null);
    }
}
