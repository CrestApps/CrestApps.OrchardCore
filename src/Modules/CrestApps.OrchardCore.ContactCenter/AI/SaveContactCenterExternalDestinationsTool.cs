using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Drivers;
using CrestApps.OrchardCore.ContactCenter.ViewModels;
using CrestApps.OrchardCore.Telephony.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Entities;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.ContactCenter.AI;

internal sealed class SaveContactCenterExternalDestinationsTool : ContactCenterSetupToolBase
{
    public const string TheName = "saveContactCenterExternalDestinations";

    public override string Name => TheName;

    public override string Description => "Read with no arguments before changing external transfers. A supplied destinations array replaces the whole list. Keep existing ids used by phone menus. Only enable unlisted numbers when explicitly requested.";

    protected override Permission Permission => ContactCenterPermissions.ManageContactCenter;

    public override JsonElement JsonSchema { get; } = Schema("""
        {
          "type":"object",
          "properties":{
            "allowUnlistedNumbers":{"type":"boolean"},
            "destinations":{"type":"array","items":{"type":"object","properties":{
              "id":{"type":"string"},"displayName":{"type":"string"},"e164Address":{"type":"string"},"enabled":{"type":"boolean"}
            },"required":["displayName","e164Address","enabled"],"additionalProperties":false}}
          },
          "additionalProperties":false
        }
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var sites = services.GetRequiredService<ISiteService>();
        var site = await sites.LoadSiteSettingsAsync();
        var settings = site.GetOrCreate<ContactCenterExternalTransferSettings>();
        if (arguments.Count == 0)
        {
            return Json(settings);
        }

        var input = JsonSerializer.SerializeToElement(arguments);
        if (arguments.Keys.Any(k => k is not ("allowUnlistedNumbers" or "destinations")) ||
            input.TryGetProperty("allowUnlistedNumbers", out var allow) && allow.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return "Supply destinations or the allowUnlistedNumbers flag.";
        }

        var destinations = settings.Destinations;
        if (input.TryGetProperty("destinations", out var rows))
        {
            if (rows.ValueKind != JsonValueKind.Array)
            {
                return "Supply the complete destinations list.";
            }

            var model = new ContactCenterExternalTransferSettingsViewModel();
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Object ||
                    row.EnumerateObject().Any(p => p.Name is not ("id" or "displayName" or "e164Address" or "enabled")) ||
                    !row.TryGetProperty("displayName", out var name) || name.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(name.GetString()) ||
                    !row.TryGetProperty("e164Address", out var address) || address.ValueKind != JsonValueKind.String ||
                    !row.TryGetProperty("enabled", out var enabled) || enabled.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                    row.TryGetProperty("id", out var id) && (id.ValueKind != JsonValueKind.String ||
                        !settings.Destinations.Any(d => d.Id == id.GetString()) || !ids.Add(id.GetString())))
                {
                    return "Give a name, E.164 number and enabled flag for each destination. Use existing ids once each and omit id for new numbers.";
                }

                model.Destinations.Add(row.Deserialize<ContactCenterExternalDestinationViewModel>(JsonSerializerOptions.Web));
            }

            var errors = new List<string>();
            destinations = ContactCenterExternalTransferSettingsDisplayDriver.ReadDestinations(model,
                services.GetRequiredService<IDialDestinationPolicy>(),
                services.GetRequiredService<IStringLocalizer<ContactCenterExternalTransferSettingsDisplayDriver>>(),
                (_, message) => errors.Add(message.Value));
            if (errors.Count != 0)
            {
                return string.Join(" ", errors);
            }
        }

        settings.Destinations = destinations;
        if (allow.ValueKind != JsonValueKind.Undefined)
        {
            settings.AllowUnlistedNumbers = allow.GetBoolean();
        }

        site.Put(settings);
        await sites.UpdateSiteSettingsAsync(site);
        return Json(settings);
    }
}
