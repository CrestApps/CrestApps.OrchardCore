using System.Text.Json;
using CrestApps.OrchardCore.Seo.Audits;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Seo.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// Reads or changes the SEO audit settings, as the 'Audits' tab of the Advanced SEO settings does: when pages are
/// audited, which content types, the thresholds of the content checks, and which checks run.
/// </summary>
internal sealed class ConfigureSeoAuditsTool : SeoAIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "configureSeoAudits";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "auditOnPublish": {
          "type": "boolean",
          "description": "Whether a page is audited again soon after it is published."
        },
        "reauditDays": {
          "type": "integer",
          "description": "Audit each page again after this many days, 1 to 365."
        },
        "pagesPerRun": {
          "type": "integer",
          "description": "How many pages the background task audits each minute, 1 to 200."
        },
        "contentTypes": {
          "type": "array",
          "items": { "type": "string" },
          "description": "The technical names of the content types to audit. An empty list audits every content type that has pages. Replaces the current list."
        },
        "disableChecks": {
          "type": "array",
          "items": { "type": "string" },
          "description": "The ids of the checks to turn off, such as content.keyphrase-density."
        },
        "enableChecks": {
          "type": "array",
          "items": { "type": "string" },
          "description": "The ids of the checks to turn on again."
        },
        "minimumWords": {
          "type": "integer",
          "description": "The words a page should have, 0 to 10000."
        },
        "minimumCornerstoneWords": {
          "type": "integer",
          "description": "The words a cornerstone page should have, 0 to 20000."
        },
        "maximumSectionWords": {
          "type": "integer",
          "description": "The most words between two headings, 50 to 5000."
        },
        "minimumReadingEase": {
          "type": "integer",
          "description": "The lowest Flesch reading ease, 0 to 100."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Reads or changes the SEO audit settings: auditing after publish, how often pages are audited again, which content types are audited, the thresholds of the content checks, and which checks are turned on (enableChecks, disableChecks). Only the arguments given are changed; call it with no arguments to read the settings and the list of checks.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override IReadOnlyCollection<string> ArgumentNames =>
    [
        "auditOnPublish", "reauditDays", "pagesPerRun", "contentTypes", "disableChecks", "enableChecks",
        "minimumWords", "minimumCornerstoneWords", "maximumSectionWords", "minimumReadingEase",
    ];

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var audits = services.GetRequiredService<SeoAuditService>();
        var allChecks = audits.GetAllChecks();
        var pageTypes = (await services.GetRequiredService<IContentDefinitionManager>().ListPageTypesAsync())
            .Select(type => type.Name)
            .ToHashSet(StringComparer.Ordinal);

        if (arguments.Count == 0)
        {
            return Describe(await services.GetRequiredService<ISiteService>().GetSettingsAsync<SeoAuditSettings>(), allChecks, pageTypes, saved: false);
        }

        if (!TryReadInteger(arguments, "reauditDays", 1, 365, out var reauditDays, out var error) ||
            !TryReadInteger(arguments, "pagesPerRun", 1, 200, out var pagesPerRun, out error) ||
            !TryReadInteger(arguments, "minimumWords", 0, 10_000, out var minimumWords, out error) ||
            !TryReadInteger(arguments, "minimumCornerstoneWords", 0, 20_000, out var minimumCornerstoneWords, out error) ||
            !TryReadInteger(arguments, "maximumSectionWords", 50, 5_000, out var maximumSectionWords, out error) ||
            !TryReadInteger(arguments, "minimumReadingEase", 0, 100, out var minimumReadingEase, out error))
        {
            return error;
        }

        var contentTypes = ReadTexts(arguments, "contentTypes");
        var disable = ReadTexts(arguments, "disableChecks") ?? [];
        var enable = ReadTexts(arguments, "enableChecks") ?? [];
        var checkIds = allChecks.Select(check => check.Id).ToHashSet(StringComparer.Ordinal);

        if (contentTypes?.FirstOrDefault(type => !pageTypes.Contains(type)) is { } unknownType)
        {
            return $"Nothing was changed: '{unknownType}' is not a content type with pages. The types that can be audited are: {string.Join(", ", pageTypes.Order(StringComparer.Ordinal))}.";
        }

        if (disable.Concat(enable).FirstOrDefault(id => !checkIds.Contains(id)) is { } unknownCheck)
        {
            return $"Nothing was changed: '{unknownCheck}' is not a check id. Call {TheName} with no arguments to list the checks.";
        }

        if (disable.Intersect(enable, StringComparer.Ordinal).FirstOrDefault() is { } both)
        {
            return $"Nothing was changed: the check '{both}' is both turned on and off.";
        }

        var settings = await UpdateSiteSettingsAsync<SeoAuditSettings>(services, settings =>
        {
            settings.AuditOnPublish = ReadBoolean(arguments, "auditOnPublish") ?? settings.AuditOnPublish;
            settings.ReauditDays = reauditDays ?? settings.ReauditDays;
            settings.PagesPerRun = pagesPerRun ?? settings.PagesPerRun;
            settings.MinimumWords = minimumWords ?? settings.MinimumWords;
            settings.MinimumCornerstoneWords = minimumCornerstoneWords ?? settings.MinimumCornerstoneWords;
            settings.MaximumSectionWords = maximumSectionWords ?? settings.MaximumSectionWords;
            settings.MinimumReadingEase = minimumReadingEase ?? settings.MinimumReadingEase;

            if (contentTypes is not null)
            {
                settings.ContentTypes = contentTypes.ToArray();
            }

            settings.DisabledChecks = (settings.DisabledChecks ?? [])
                .Where(checkIds.Contains)
                .Concat(disable)
                .Except(enable, StringComparer.Ordinal)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        });

        return Describe(settings, allChecks, pageTypes, saved: true);
    }

    private static string Describe(SeoAuditSettings settings, IReadOnlyList<ISeoCheck> checks, IEnumerable<string> pageTypes, bool saved)
    {
        var disabled = new HashSet<string>(settings.DisabledChecks ?? [], StringComparer.Ordinal);

        return ToJson(new
        {
            saved,
            settings = new
            {
                settings.AuditOnPublish,
                settings.ReauditDays,
                settings.PagesPerRun,
                contentTypes = settings.ContentTypes ?? [],
                settings.MinimumWords,
                settings.MinimumCornerstoneWords,
                settings.MaximumSectionWords,
                settings.MinimumReadingEase,
            },
            contentTypesWithPages = pageTypes.Order(StringComparer.Ordinal),
            checks = checks.Select(check => new
            {
                id = check.Id,
                title = check.Title.Value,
                category = check.Category,
                severity = check.Severity,
                lenses = SeoLensNames.Ids(check.Lenses),
                enabled = !disabled.Contains(check.Id),
            }),
            message = saved ? "Saved. The new settings apply from the next audit of each page; use queueSeoAudits to audit every page again now." : null,
        });
    }
}
