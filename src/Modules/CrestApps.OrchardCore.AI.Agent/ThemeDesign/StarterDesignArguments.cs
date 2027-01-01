using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Reads what <see cref="ApplyStarterDesignTool"/> is asked to do.
/// </summary>
internal static class StarterDesignArguments
{
    /// <summary>
    /// Reads the arguments of a call.
    /// </summary>
    /// <param name="arguments">The arguments the model gave.</param>
    /// <param name="profiles">The service that manages the profiles.</param>
    /// <returns>The request, or what is wrong with the arguments.</returns>
    public static async Task<(ThemeStarterDesignRequest Request, string Error)> ReadAsync(AIFunctionArguments arguments, IThemeProfileManager profiles)
    {
        if (!arguments.TryGetFirstString("design", out var design))
        {
            return (null, "The design argument is required. listStarterDesigns names the designs.");
        }

        if (!AgentToolArguments.TryReadJsonObject(arguments, "values", out var values))
        {
            return (null, "The values argument is an object with a text for each name, such as {\"accent\": \"#7a1f1f\"}.");
        }

        if (!AgentToolArguments.TryReadJsonArray(arguments, "sections", out var sections))
        {
            return (null, "The sections argument is a list of objects with a contentType.");
        }

        var request = new ThemeStarterDesignRequest { DesignName = design.Trim(), NamesParameters = true };

        foreach (var (name, value) in values ?? [])
        {
            if (value is JsonObject or JsonArray)
            {
                return (null, $"The value of {name} is a text.");
            }

            request.Settings.Values[name] = value?.ToString() ?? string.Empty;
        }

        if (sections is not null)
        {
            request.Settings.Sections = [];

            foreach (var node in sections)
            {
                if (ReadSection(node) is not { } section)
                {
                    return (null, "A section has a contentType, and can have a heading, a text, a count and show: Newest, ListOrder or Upcoming.");
                }

                request.Settings.Sections.Add(section);
            }
        }

        if (arguments.TryGetFirstString("existingItems", out var existingItems))
        {
            request.ReplaceExisting = existingItems.Trim().ToUpperInvariant() switch
            {
                "REPLACE" => true,
                "KEEP" => false,
                _ => null,
            };

            if (request.ReplaceExisting is null)
            {
                return (null, "existingItems is replace or keep.");
            }
        }

        if (arguments.TryGetFirstString("siteTemplates", out var siteTemplates))
        {
            request.KeepSiteTemplates = siteTemplates.Trim().ToUpperInvariant() switch
            {
                "REPLACE" => false,
                "KEEP" => true,
                _ => null,
            };

            if (request.KeepSiteTemplates is null)
            {
                return (null, "siteTemplates is replace or keep.");
            }
        }

        if (!arguments.TryGetFirstString("newProfile", out var newProfile))
        {
            request.ProfileId = (await profiles.GetCurrentAsync())?.ProfileId;

            return (request, null);
        }

        newProfile = newProfile.Trim();

        request.NewProfileName = newProfile;

        if ((await profiles.ListAsync()).FirstOrDefault(profile => string.Equals(profile.Name, newProfile, StringComparison.OrdinalIgnoreCase)) is not { } existing)
        {
            return (request, null);
        }

        // A second call for the profile the first one added changes that profile, instead of adding another by the same name.
        // Any other profile is somebody's work, and the person who approves a new one doesn't expect it to change.
        if (!string.Equals((await profiles.GetAsync(existing.ProfileId))?.StarterDesign?.Name, request.DesignName?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return (null, $"There is a profile named '{existing.Name}' already, and this design didn't make it. Use another name, or call {SelectThemeProfileTool.TheName} for it and leave out newProfile.");
        }

        request.ProfileId = existing.ProfileId;

        return (request, null);
    }

    private static ThemeStarterDesignSection ReadSection(JsonNode node)
    {
        try
        {
            return node is JsonObject && node.Deserialize<ThemeStarterDesignSection>(JsonSerializerOptions.Web) is { } section && !string.IsNullOrWhiteSpace(section.ContentType)
                ? section
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
