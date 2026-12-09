using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Addresses.Core.Editing;
using CrestApps.OrchardCore.Addresses.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Addresses.AI;

/// <summary>
/// Returns how a country writes an address, from the same layout the address editor reads (its lines, labels in the
/// user's language, required parts and regions) and the country's postal code pattern, so an address is filled in
/// correctly before it is saved. An address format is public, the same for everyone; the tool still answers only a
/// signed-in user, as every admin tool does.
/// </summary>
internal sealed class GetAddressFormatTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getAddressFormat";

    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "country": {
          "type": "string",
          "description": "The country: its two-letter ISO code, such as US or DE, or its name."
        }
      },
      "required": ["country"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Returns how a country writes an address: the fields in their order, line by line, with the labels the address form uses, which fields are required, the regions (states, provinces) when the country has a list, and what its postal codes look like. Use it before filling in an address for that country.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;
        var user = services.GetService<IUserAccessor>()?.User
            ?? services.GetService<IHttpContextAccessor>()?.HttpContext?.User;

        if (user?.Identity?.IsAuthenticated != true)
        {
            return "You are not allowed to use this function.";
        }

        var typed = arguments.TryGetFirstString("country", out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

        if (typed is null)
        {
            return "Nothing was found: give the country's two-letter code or its name.";
        }

        var code = await FindCountryCodeAsync(services, typed);

        if (code is null)
        {
            return $"Nothing was found: '{typed}' is not a country this site knows. Give its two-letter ISO code, such as US or DE.";
        }

        var layout = await services.GetRequiredService<IAddressEditorService>().GetLayoutAsync(code);
        var format = await services.GetRequiredService<IAddressFormatProvider>().GetFormatAsync(code);

        return JsonSerializer.Serialize(new
        {
            country = code,
            countryName = (await services.GetRequiredService<ICountryService>().GetCountriesAsync()).FirstOrDefault(country => string.Equals(country.Code, code, StringComparison.OrdinalIgnoreCase))?.Name,
            lines = layout.Lines.Select(line => line.Select(field => new
            {
                field,
                label = layout.LabelOf(field),
                required = layout.IsRequired(field),
            })),
            required = layout.Required,
            regions = layout.Regions.Count == 0 ? null : layout.Regions.Select(region => new { code = region.Code, name = region.Name }),
            regionMustBeInList = layout.Regions.Count > 0 ? true : (bool?)null,
            postalCodeExample = layout.PostalCodeExample,
            postalCodeExamples = format.PostalCodeExamples?.Count > 0 ? format.PostalCodeExamples : null,
            postalCodePattern = format.PostalCodePattern,
        }, _jsonOptions);
    }

    private static async Task<string> FindCountryCodeAsync(IServiceProvider services, string typed)
    {
        var countries = await services.GetRequiredService<ICountryService>().GetCountriesAsync();

        if (typed.Length == 2 && CountryCodeUtility.IsCountryCode(typed))
        {
            var code = typed.ToUpperInvariant();

            return countries.Count == 0 || countries.Any(country => string.Equals(country.Code, code, StringComparison.OrdinalIgnoreCase)) ? code : null;
        }

        return countries.FirstOrDefault(country => string.Equals(country.Name, typed, StringComparison.OrdinalIgnoreCase))?.Code?.ToUpperInvariant();
    }
}
