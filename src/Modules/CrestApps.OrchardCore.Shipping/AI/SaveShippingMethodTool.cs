using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using CrestApps.OrchardCore.Shipping.ViewModels;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Entities;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Shipping.AI;

/// <summary>
/// Adds a shipping method to a zone, or changes one, with the method editor's rules (<see cref="ShippingMethodRules"/>):
/// the fields every method has and the settings of its rate provider (flat rate, table rate, free shipping, local delivery
/// or carrier rates). Fields left out keep their current values; a new method starts from the editor's defaults. It needs
/// <c>ManageShipping</c>, as the method's page. This is an exception to "no dedicated CRUD for setup records": a method is a
/// row of its zone with provider settings, which the <c>shippingZone</c> record kind cannot post.
/// </summary>
internal sealed class SaveShippingMethodTool : ShippingAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveShippingMethod";

    private static readonly string[] _providerNames =
    [
        ShippingConstants.Providers.Flat,
        ShippingConstants.Providers.Table,
        ShippingConstants.Providers.Free,
        ShippingConstants.Providers.LocalDelivery,
        ShippingConstants.Providers.Carrier,
    ];

    private static readonly JsonElement _jsonSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "zoneId": { "type": "string", "description": "The shipping zone's id, from listRecords with the kind shippingZone." },
            "methodId": { "type": "string", "description": "The id of the method to change, from getRecord of the zone. Leave it out to add a method." },
            "provider": { "type": "string", "enum": ["Flat", "Table", "Free", "LocalDelivery", "Carrier"], "description": "The rate provider of a new method: Flat (an amount per order, plus per item), Table (by weight, subtotal or item count), Free, LocalDelivery (postal codes) or Carrier (live carrier rates). A method keeps its provider." },
            "name": { "type": "string", "description": "The name buyers see, such as Standard. Required for a new method." },
            "description": { "type": "string", "description": "The text buyers see under the name; empty clears it." },
            "enabled": { "type": "boolean", "description": "Whether buyers can choose the method." },
            "position": { "type": "integer", "description": "The method's place in the zone's list; lower comes first." },
            "currency": { "type": "string", "description": "The three-letter currency of the method's amounts; empty for the store's currency." },
            "taxCategoryCode": { "type": "string", "description": "The tax category the shipping charge is taxed as; empty for none." },
            "classSurcharges": { "type": "object", "additionalProperties": { "type": "number" }, "description": "The surcharge per shipping class, such as { \"Bulky\": 15 }. It replaces every surcharge; 0 removes one." },
            "flatRate": { "type": "object", "properties": { "amount": { "type": "number" }, "perItemAmount": { "type": "number" } }, "additionalProperties": false, "description": "For a Flat method: the amount per order and per item." },
            "tableRate": {
              "type": "object",
              "properties": {
                "basis": { "type": "string", "enum": ["Weight", "Subtotal", "Quantity"] },
                "maximum": { "type": ["number", "null"], "description": "Above this weight, subtotal or item count the method is not offered; null for no limit." },
                "rows": { "type": "array", "items": { "type": "object", "properties": { "from": { "type": "number" }, "amount": { "type": "number" } }, "required": ["from", "amount"], "additionalProperties": false }, "description": "Every row: from this value up, the amount. Replaces the rows." }
              },
              "additionalProperties": false,
              "description": "For a Table method."
            },
            "freeShipping": { "type": "object", "properties": { "minimumSubtotal": { "type": "number" } }, "additionalProperties": false, "description": "For a Free method: the subtotal from which it is offered (0 for always)." },
            "localDelivery": {
              "type": "object",
              "properties": {
                "postalCodes": { "type": "array", "items": { "type": "string" }, "description": "The postal codes delivered to; a trailing * covers every code starting with what's before it. Replaces the codes." },
                "amount": { "type": "number" },
                "freeFromSubtotal": { "type": ["number", "null"] },
                "minimumSubtotal": { "type": "number" }
              },
              "additionalProperties": false,
              "description": "For a LocalDelivery method."
            },
            "carrierRates": {
              "type": "object",
              "properties": {
                "carriers": { "type": "array", "items": { "type": "string" }, "description": "The carriers to ask, such as USPS; empty for every carrier of the account." },
                "maxRates": { "type": "integer" },
                "markupPercent": { "type": "number" },
                "markupAmount": { "type": "number" },
                "fallbackAmount": { "type": ["number", "null"], "description": "Charged when the carrier can't be reached; null to offer nothing then." }
              },
              "additionalProperties": false,
              "description": "For a Carrier method."
            }
          },
          "required": ["zoneId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Adds a shipping method to a zone or changes one: name, description, enabled, position, currency, tax category, class surcharges and the rate settings of its provider, with the method editor's checks.";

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
            return $"Nothing was saved: no shipping zone has the id '{zoneId}'. Use listRecords with the kind shippingZone to find it.";
        }

        var methodId = ReadString(arguments, "methodId");
        var existing = methodId is null ? null : zone.FindMethod(methodId);

        if (methodId is not null && existing is null)
        {
            return $"Nothing was saved: the zone '{zone.Name}' has no method with the id '{methodId}'. Use getRecord with the kind shippingZone for its methods, or leave methodId out to add one.";
        }

        var providers = services.GetServices<IShippingRateProvider>().ToList();
        string providerName;

        if (existing is not null)
        {
            if (ReadString(arguments, "provider") is { } asked && !string.Equals(asked, existing.ProviderName, StringComparison.OrdinalIgnoreCase))
            {
                return $"Nothing was saved: a method keeps its provider ({existing.ProviderName}). Delete it with deleteShippingMethod and add a new one to change it.";
            }

            providerName = existing.ProviderName;
        }
        else
        {
            var asked = ReadString(arguments, "provider");
            var provider = asked is null ? null : providers.FirstOrDefault(candidate => string.Equals(candidate.Name, asked, StringComparison.OrdinalIgnoreCase));

            if (provider is null || !_providerNames.Contains(provider.Name, StringComparer.OrdinalIgnoreCase))
            {
                return $"Nothing was saved: a new method needs a provider, one of {string.Join(", ", providers.Select(candidate => candidate.Name).Where(name => _providerNames.Contains(name, StringComparer.OrdinalIgnoreCase)))}.";
            }

            providerName = provider.Name;
        }

        // The method is changed on a copy, so a refused change leaves the stored zone as it was.
        var method = existing is null
            ? new ShippingMethod
            {
                MethodId = UniqueId.GenerateId(),
                ProviderName = providerName,
                Name = providers.FirstOrDefault(candidate => candidate.Name == providerName)?.DisplayName,
                Position = zone.Methods.Count == 0 ? 0 : zone.Methods.Max(item => item.Position) + 1,
            }
            : JsonSerializer.Deserialize<ShippingMethod>(JsonSerializer.Serialize(existing));

        var rules = services.GetRequiredService<ShippingMethodRules>();
        var (general, readError) = ReadGeneral(arguments, method);

        if (readError is not null)
        {
            return readError;
        }

        var errors = rules.ApplyGeneral(general, method).ToList();
        var settingsError = ApplySettings(arguments, rules, method, existing is null, errors);

        if (settingsError is not null)
        {
            return settingsError;
        }

        if (errors.Count > 0)
        {
            return $"Nothing was saved: {string.Join(" ", errors.Select(error => error.Message).Distinct())}";
        }

        if (existing is null)
        {
            zone.Methods.Add(method);
        }
        else
        {
            zone.Methods[zone.Methods.IndexOf(existing)] = method;
        }

        await manager.UpdateAsync(zone, cancellationToken: cancellationToken);

        return Json(new
        {
            zoneId = zone.ItemId,
            zone = zone.Name,
            methodId = method.MethodId,
            created = existing is null,
            method = Describe(method),
            message = existing is null ? $"The shipping method {method.Name} was added." : $"The shipping method {method.Name} was updated.",
        });
    }

    private static (ShippingMethodViewModel Model, string Error) ReadGeneral(AIFunctionArguments arguments, ShippingMethod method)
    {
        var model = new ShippingMethodViewModel
        {
            Name = arguments.ContainsKey("name") ? ReadString(arguments, "name") : method.Name,
            Description = arguments.ContainsKey("description") ? ReadString(arguments, "description") : method.Description,
            Enabled = ReadBool(arguments, "enabled") ?? method.Enabled,
            Currency = arguments.ContainsKey("currency") ? ReadString(arguments, "currency") : method.Currency,
            TaxCategoryCode = arguments.ContainsKey("taxCategoryCode") ? ReadString(arguments, "taxCategoryCode") : method.TaxCategoryCode,
            Position = method.Position,
        };

        if (ReadString(arguments, "position") is { } position)
        {
            if (!int.TryParse(position, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
            {
                return (null, "Nothing was saved: position must be a whole number.");
            }

            model.Position = number;
        }

        IEnumerable<KeyValuePair<string, decimal>> surcharges = method.ClassSurcharges ?? [];

        if (ReadJson(arguments, "classSurcharges") is { } given)
        {
            if (given.ValueKind != JsonValueKind.Object)
            {
                return (null, "Nothing was saved: classSurcharges must be an object of shipping classes and amounts.");
            }

            var read = new List<KeyValuePair<string, decimal>>();

            foreach (var property in given.EnumerateObject())
            {
                if (!TryNumber(property.Value, out var amount))
                {
                    return (null, $"Nothing was saved: the surcharge of '{property.Name}' must be a number.");
                }

                read.Add(new(property.Name, amount));
            }

            surcharges = read;
        }

        model.Surcharges = surcharges
            .Select(surcharge => new ShippingClassSurchargeViewModel { ShippingClass = surcharge.Key, Amount = surcharge.Value })
            .ToList();

        return (model, null);
    }

    // Builds the provider's settings from what is stored and what is given, with the rules of the provider's editor.
    private static string ApplySettings(AIFunctionArguments arguments, ShippingMethodRules rules, ShippingMethod method, bool isNew, List<(string Field, string Message)> errors)
    {
        var argumentName = method.ProviderName switch
        {
            ShippingConstants.Providers.Flat => "flatRate",
            ShippingConstants.Providers.Table => "tableRate",
            ShippingConstants.Providers.Free => "freeShipping",
            ShippingConstants.Providers.LocalDelivery => "localDelivery",
            ShippingConstants.Providers.Carrier => "carrierRates",
            _ => null,
        };

        foreach (var other in new[] { "flatRate", "tableRate", "freeShipping", "localDelivery", "carrierRates" }.Where(name => name != argumentName))
        {
            if (arguments.ContainsKey(other) && ReadJson(arguments, other) is not null)
            {
                return $"Nothing was saved: {other} is for another provider; this method's provider is {method.ProviderName}.";
            }
        }

        var given = argumentName is null ? null : ReadJson(arguments, argumentName);

        if (given is { ValueKind: not JsonValueKind.Object })
        {
            return $"Nothing was saved: {argumentName} must be an object.";
        }

        // A stored method keeps its settings unless they are given; a new one is checked as the editor checks its defaults.
        if (given is null && !isNew)
        {
            return null;
        }

        var values = given ?? JsonDocument.Parse("{}").RootElement;

        try
        {
            switch (method.ProviderName)
            {
                case ShippingConstants.Providers.Flat:
                    var flat = method.GetOrCreate<FlatRateSettings>();
                    method.Put(rules.BuildFlatRate(new FlatRateSettingsViewModel
                    {
                        Amount = Number(values, "amount") ?? flat.Amount,
                        PerItemAmount = Number(values, "perItemAmount") ?? flat.PerItemAmount,
                    }, errors));
                    break;

                case ShippingConstants.Providers.Table:
                    var table = method.GetOrCreate<TableRateSettings>();
                    var basis = table.Basis;

                    if (Text(values, "basis") is { } basisText && !Enum.TryParse(basisText, ignoreCase: true, out basis))
                    {
                        return "Nothing was saved: basis must be Weight, Subtotal or Quantity.";
                    }

                    var rows = values.TryGetProperty("rows", out var rowsElement) && rowsElement.ValueKind == JsonValueKind.Array
                        ? rowsElement.EnumerateArray().Select(row => new TableRateRowViewModel { From = Number(row, "from"), Amount = Number(row, "amount") }).ToList()
                        : table.Rows.Select(row => new TableRateRowViewModel { From = row.From, Amount = row.Amount }).ToList();

                    method.Put(rules.BuildTableRate(new TableRateSettingsViewModel
                    {
                        Basis = basis,
                        Maximum = values.TryGetProperty("maximum", out _) ? Number(values, "maximum") : table.Maximum,
                        Rows = rows,
                    }, errors));
                    break;

                case ShippingConstants.Providers.Free:
                    var free = method.GetOrCreate<FreeShippingSettings>();
                    method.Put(rules.BuildFreeShipping(new FreeShippingSettingsViewModel
                    {
                        MinimumSubtotal = Number(values, "minimumSubtotal") ?? free.MinimumSubtotal,
                    }, errors));
                    break;

                case ShippingConstants.Providers.LocalDelivery:
                    var local = method.GetOrCreate<LocalDeliverySettings>();
                    method.Put(rules.BuildLocalDelivery(new LocalDeliverySettingsViewModel
                    {
                        PostalCodes = values.TryGetProperty("postalCodes", out var codes) && codes.ValueKind == JsonValueKind.Array
                            ? string.Join(Environment.NewLine, codes.EnumerateArray().Select(code => code.ToString()))
                            : string.Join(Environment.NewLine, local.PostalCodes ?? []),
                        Amount = Number(values, "amount") ?? local.Amount,
                        FreeFromSubtotal = values.TryGetProperty("freeFromSubtotal", out _) ? Number(values, "freeFromSubtotal") : local.FreeFromSubtotal,
                        MinimumSubtotal = Number(values, "minimumSubtotal") ?? local.MinimumSubtotal,
                    }, errors));
                    break;

                case ShippingConstants.Providers.Carrier:
                    var carrier = method.GetOrCreate<CarrierRateSettings>();
                    method.Put(rules.BuildCarrierRate(new CarrierRateSettingsViewModel
                    {
                        Carriers = values.TryGetProperty("carriers", out var carriers) && carriers.ValueKind == JsonValueKind.Array
                            ? string.Join(", ", carriers.EnumerateArray().Select(item => item.ToString()))
                            : string.Join(", ", carrier.Carriers ?? []),
                        MaxRates = (int?)Number(values, "maxRates") ?? carrier.MaxRates,
                        MarkupPercent = Number(values, "markupPercent") ?? carrier.MarkupPercent,
                        MarkupAmount = Number(values, "markupAmount") ?? carrier.MarkupAmount,
                        FallbackAmount = values.TryGetProperty("fallbackAmount", out _) ? Number(values, "fallbackAmount") : carrier.FallbackAmount,
                    }, errors));
                    break;
            }
        }
        catch (FormatException ex)
        {
            return $"Nothing was saved: {ex.Message}";
        }

        return null;
    }

    private static object Describe(ShippingMethod method)
        => new
        {
            id = method.MethodId,
            name = method.Name,
            description = method.Description,
            provider = method.ProviderName,
            enabled = method.Enabled,
            position = method.Position,
            currency = method.Currency,
            taxCategoryCode = method.TaxCategoryCode,
            classSurcharges = method.ClassSurcharges is { Count: > 0 } surcharges ? surcharges : null,
            flatRate = method.TryGet<FlatRateSettings>(out var flat) ? new { amount = flat.Amount, perItemAmount = flat.PerItemAmount } : null,
            tableRate = method.TryGet<TableRateSettings>(out var table)
                ? new { basis = table.Basis.ToString(), maximum = table.Maximum, rows = table.Rows.Select(row => new { from = row.From, amount = row.Amount }) }
                : null,
            freeShipping = method.TryGet<FreeShippingSettings>(out var free) ? new { minimumSubtotal = free.MinimumSubtotal } : null,
            localDelivery = method.TryGet<LocalDeliverySettings>(out var local)
                ? new { postalCodes = local.PostalCodes, amount = local.Amount, freeFromSubtotal = local.FreeFromSubtotal, minimumSubtotal = local.MinimumSubtotal }
                : null,
            carrierRates = method.TryGet<CarrierRateSettings>(out var carrier)
                ? new { carriers = carrier.Carriers, maxRates = carrier.MaxRates, markupPercent = carrier.MarkupPercent, markupAmount = carrier.MarkupAmount, fallbackAmount = carrier.FallbackAmount }
                : null,
        };

    private static string Text(JsonElement values, string name)
        => values.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    // A number of the provider's settings; a value that is not a number stops the save.
    private static decimal? Number(JsonElement values, string name)
    {
        if (!values.TryGetProperty(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        return TryNumber(value, out var number)
            ? number
            : throw new FormatException($"{name} must be a number.");
    }

    private static bool TryNumber(JsonElement value, out decimal number)
    {
        number = 0;

        return (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out number)) ||
            (value.ValueKind == JsonValueKind.String && decimal.TryParse(value.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out number));
    }
}
