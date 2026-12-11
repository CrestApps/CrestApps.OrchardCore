using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.PointOfSale.Models;
using CrestApps.OrchardCore.PointOfSale.Services;
using CrestApps.OrchardCore.PointOfSale.ViewModels;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.PointOfSale.AI;

/// <summary>
/// Adds a register or changes one, as Commerce › Point of Sale › Registers saves it: its name, the store location it sells
/// from, its currency, whether it is on, the store address that taxes its sales, the roles whose members may sell at it and
/// its department keys, checked by the register editor's rules (<see cref="RegisterEditorRules"/>), which the page shares.
/// A value that is left out keeps its value; <c>roles</c> and <c>keys</c>, when given, replace the whole list.
/// </summary>
/// <remarks>
/// An exception to "no dedicated CRUD for setup records": a register's department keys are a list of rows, each a
/// department, a label and a preset amount, which its kind (<c>posRegister</c>) can't take through <c>saveRecord</c>, so
/// the kind is read-only and names this tool (<c>ReadOnly(saveWith)</c>). Registers are never deleted here, as on the page,
/// which only turns them off.
/// </remarks>
internal sealed class SaveRegisterTool : PointOfSaleAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveRegister";

    private const string Refused = "Nothing was saved";

    private const string NoCurrency = "none";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "registerId": {
          "type": "string",
          "description": "The register to change, from listRecords with kind posRegister. Leave it out to add a register."
        },
        "name": {
          "type": "string",
          "description": "What staff see when they pick the register, such as Downtown till 1."
        },
        "locationId": {
          "type": "string",
          "description": "The id of the inventory location (store) its sales take stock from."
        },
        "currency": {
          "type": "string",
          "description": "The three-letter currency its drawer holds, such as USD; none sells in the products' own currency."
        },
        "isEnabled": {
          "type": "boolean",
          "description": "Whether staff can sell at it. A new register is on."
        },
        "address": {
          "type": "object",
          "description": "The store's address, which taxes its sales: a street line, a city and a two-letter country are needed.",
          "properties": {
            "line1": { "type": "string" },
            "line2": { "type": "string" },
            "city": { "type": "string" },
            "region": { "type": "string" },
            "postalCode": { "type": "string" },
            "country": { "type": "string", "description": "The two-letter country code, such as US." }
          },
          "additionalProperties": false
        },
        "roles": {
          "type": "array",
          "items": { "type": "string" },
          "description": "The roles whose members may sell at it; an empty list lets everyone who may sell at registers. Replaces the whole list."
        },
        "keys": {
          "type": "array",
          "description": "The department keys it shows, in order; an empty list shows a key for every department that's on. Replaces the whole list.",
          "items": {
            "type": "object",
            "properties": {
              "departmentId": { "type": "string", "description": "The department, from listRecords with kind posDepartment." },
              "label": { "type": "string", "description": "What the key reads; defaults to the department's name." },
              "presetAmount": { "type": "number", "description": "What it rings up with nothing keyed in, or leave it out." }
            },
            "required": ["departmentId"],
            "additionalProperties": false
          }
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Adds a point of sale register or changes one: name, store location, currency, on or off, the store address that taxes its sales, the roles that may sell at it and its department keys. Values left out keep their value; roles and keys replace the whole list.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => PosPermissions.ManageRegisters;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var registers = services.GetRequiredService<IRegisterStore>();
        var clock = services.GetRequiredService<IClock>();
        var registerId = ReadString(arguments, "registerId");
        Register register;

        if (registerId is null)
        {
            register = new Register { ItemId = IdGenerator.GenerateId(), CreatedUtc = clock.UtcNow };
        }
        else if (await registers.FindByIdAsync(registerId, cancellationToken) is { } found)
        {
            register = found;
        }
        else
        {
            return $"{Refused}: no register has the id '{registerId}'. Use listRecords with kind posRegister to find it, or leave registerId out to add one.";
        }

        var model = RegisterEditorRules.ToModel(register);

        model.Name = ReadString(arguments, "name") ?? model.Name;
        model.LocationId = ReadString(arguments, "locationId") ?? model.LocationId;
        model.IsEnabled = ReadBool(arguments, "isEnabled") ?? model.IsEnabled;

        if (ReadString(arguments, "currency") is { } currency)
        {
            model.Currency = string.Equals(currency, NoCurrency, StringComparison.OrdinalIgnoreCase) ? null : currency;
        }

        if (ReadJson(arguments, "address") is { } address)
        {
            if (address.ValueKind != JsonValueKind.Object)
            {
                return $"{Refused}: give the address as an object with line1, line2, city, region, postalCode and country.";
            }

            model.AddressLine1 = Text(address, "line1") ?? model.AddressLine1;
            model.AddressLine2 = Text(address, "line2") ?? model.AddressLine2;
            model.City = Text(address, "city") ?? model.City;
            model.Region = Text(address, "region") ?? model.Region;
            model.PostalCode = Text(address, "postalCode") ?? model.PostalCode;
            model.Country = Text(address, "country") ?? model.Country;
        }

        if (ReadJson(arguments, "roles") is { } roles)
        {
            if (roles.ValueKind != JsonValueKind.Array || roles.EnumerateArray().Any(role => role.ValueKind != JsonValueKind.String))
            {
                return $"{Refused}: give the roles as a list of role names.";
            }

            model.Roles = [.. roles.EnumerateArray().Select(role => role.GetString()?.Trim()).Where(role => !string.IsNullOrEmpty(role))];
        }

        if (ReadJson(arguments, "keys") is { } keys)
        {
            if (keys.ValueKind != JsonValueKind.Array)
            {
                return $"{Refused}: give the keys as a list of objects with departmentId, label and presetAmount.";
            }

            var list = new List<RegisterKeyViewModel>();

            foreach (var key in keys.EnumerateArray())
            {
                if (key.ValueKind != JsonValueKind.Object || Text(key, "departmentId") is not { } departmentId)
                {
                    return $"{Refused}: each key needs the departmentId of its department.";
                }

                string preset = null;

                if (key.TryGetProperty("presetAmount", out var amount) && amount.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
                {
                    if (!TryReadAmount(amount, out var value))
                    {
                        return $"{Refused}: give each key's preset amount as a number, such as 5.00.";
                    }

                    preset = value.ToString(CultureInfo.InvariantCulture);
                }

                list.Add(new RegisterKeyViewModel { DepartmentId = departmentId, Label = Text(key, "label"), PresetAmount = preset });
            }

            model.Keys = list;
        }

        var rules = services.GetRequiredService<RegisterEditorRules>();
        var errors = await rules.ValidateAsync(model, cancellationToken);

        if (errors.Count > 0)
        {
            return $"{Refused}: {string.Join(" ", errors.Select(error => error.Message).Distinct(StringComparer.Ordinal))}";
        }

        rules.Apply(model, register);

        if (registerId is null)
        {
            await registers.CreateAsync(register, cancellationToken);
        }
        else
        {
            await registers.UpdateAsync(register, cancellationToken);
        }

        if (await CommitAsync(services, Refused, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        return Json(new
        {
            registerId = register.ItemId,
            created = registerId is null,
            name = register.Name,
            locationId = register.LocationId,
            currency = register.Currency,
            isEnabled = register.IsEnabled,
            address = new
            {
                line1 = register.Address?.AddressLine1,
                line2 = register.Address?.AddressLine2,
                city = register.Address?.City,
                region = register.Address?.Region,
                postalCode = register.Address?.PostalCode,
                country = register.Address?.Country,
            },
            roles = register.Roles,
            keys = register.Keys.Select(key => new { departmentId = key.DepartmentId, label = key.Label, presetAmount = key.PresetAmount }),
            message = registerId is null
                ? $"Register '{register.Name}' was added. Staff who may sell at registers can open a shift at it from the web register or a till app."
                : $"Register '{register.Name}' was saved.",
        });
    }

    private static bool TryReadAmount(JsonElement element, out decimal value)
    {
        value = 0m;

        return element.ValueKind switch
        {
            JsonValueKind.Number => element.TryGetDecimal(out value),
            JsonValueKind.String => decimal.TryParse(element.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out value),
            _ => false,
        };
    }

    private static string Text(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString().Trim()
            : null;
}
