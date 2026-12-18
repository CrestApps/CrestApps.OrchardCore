using System.Globalization;
using CrestApps.OrchardCore.Seo.AICrawlers;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Seo.Services;
using CrestApps.OrchardCore.Seo.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Seo;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.Drivers;

/// <summary>
/// Settings › Search › Search Engine Optimization › Robots, below Orchard Core's own rules: what <c>robots.txt</c>
/// tells AI crawlers, and a preview of the file the site serves.
/// </summary>
internal sealed class AICrawlerSettingsDisplayDriver : SiteDisplayDriver<AICrawlerSettings>
{
    private static readonly LocalizationSource _policiesCard = LocalizationSource.Create<AICrawlerSettingsDisplayDriver>("AI crawlers");
    private static readonly LocalizationSource _crawlersCard = LocalizationSource.Create<AICrawlerSettingsDisplayDriver>("AI crawler list");
    private static readonly LocalizationSource _previewCard = LocalizationSource.Create<AICrawlerSettingsDisplayDriver>("Preview");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly RobotsTxtReader _robotsTxtReader;
    private readonly AICrawlerOptions _crawlerOptions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AICrawlerSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="robotsTxtReader">The reader of the <c>robots.txt</c> the site serves.</param>
    /// <param name="crawlerOptions">The known AI crawlers.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AICrawlerSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        RobotsTxtReader robotsTxtReader,
        IOptions<AICrawlerOptions> crawlerOptions,
        IStringLocalizer<AICrawlerSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _robotsTxtReader = robotsTxtReader;
        _crawlerOptions = crawlerOptions.Value;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId
        => SeoConstants.RobotsSettingsGroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, AICrawlerSettings settings, BuildEditorContext context)
        => Combine(
            Initialize<AICrawlerSettingsViewModel>("AICrawlerSettings_Edit", model => Populate(model, settings))
                .Location(l => l.Zone("Content", "5").Card(_policiesCard, "20"))
                .RenderWhen(AuthorizeAsync)
                .OnGroup(SettingsGroupId),
            Initialize<AICrawlerSettingsViewModel>("AICrawlerSettingsCrawlers_Edit", model => Populate(model, settings))
                .Location(l => l.Zone("Content", "5").Card(_crawlersCard, "30"))
                .RenderWhen(AuthorizeAsync)
                .OnGroup(SettingsGroupId),
            Initialize<AICrawlerSettingsViewModel>("AICrawlerSettingsPreview_Edit", async model =>
            {
                var (content, fromFile) = await _robotsTxtReader.ReadAsync();

                model.RobotsPreview = content;
                model.RobotsFileOverrides = fromFile;
                model.ConflictingUserAgents = fromFile
                    ? []
                    : await GetConflictingUserAgentsAsync(settings);
            })
                .Location(l => l.Zone("Content", "5").Card(_previewCard, "40"))
                .RenderWhen(AuthorizeAsync)
                .OnGroup(SettingsGroupId));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, AICrawlerSettings settings, UpdateEditorContext context)
    {
        if (!await AuthorizeAsync())
        {
            return null;
        }

        var model = new AICrawlerSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        settings.SearchPolicy = Valid(model.SearchPolicy);
        settings.UserFetchPolicy = Valid(model.UserFetchPolicy);
        settings.TrainingPolicy = Valid(model.TrainingPolicy);
        settings.UseTokenPolicy = Valid(model.UseTokenPolicy);
        ApplyPreset(settings, model.Preset);

        var known = _crawlerOptions.Crawlers.Select(crawler => crawler.UserAgent).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var custom = new List<AICrawler>();
        var customPolicies = new Dictionary<string, AICrawlerPolicy>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in (model.CustomCrawlers ?? []).Values)
        {
            var userAgent = row?.UserAgent?.Trim();

            // A row left empty is a row the user added and did not fill in.
            if (string.IsNullOrEmpty(userAgent))
            {
                continue;
            }

            if (!AICrawlerRobotsWriter.IsValidUserAgent(userAgent))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.CustomCrawlers), S["'{0}' is not a user agent robots.txt can name: use letters, digits, dots, dashes and underscores.", userAgent]);
            }
            else if (known.Contains(userAgent) || custom.Any(crawler => string.Equals(crawler.UserAgent, userAgent, StringComparison.OrdinalIgnoreCase)))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.CustomCrawlers), S["The crawler '{0}' is already listed.", userAgent]);
            }

            // A row with an error stays in the editor so it can be fixed; the settings are not saved while there is
            // an error, and robots.txt skips a user agent it cannot name or already has.
            custom.Add(new AICrawler
            {
                UserAgent = userAgent,
                Owner = row.Owner?.Trim(),
                Purpose = Enum.IsDefined(row.Purpose) ? row.Purpose : AICrawlerPurpose.Training,
            });

            if (Valid(row.Policy) != AICrawlerPolicy.NoRule)
            {
                customPolicies[userAgent] = row.Policy;
            }
        }

        settings.CustomCrawlers = custom;
        settings.Overrides = model.Preset == AICrawlerPreset.Custom
            ? (model.Overrides ?? [])
                .Where(pair => known.Contains(pair.Key) && Valid(pair.Value) != AICrawlerPolicy.NoRule)
                .Concat(customPolicies)
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, AICrawlerPolicy>(StringComparer.OrdinalIgnoreCase);

        settings.WriteContentSignals = model.WriteContentSignals;

        return Edit(site, settings, context);
    }

    /// <summary>
    /// Sets the policies of a preset. <see cref="AICrawlerPreset.Custom"/> keeps them.
    /// </summary>
    /// <param name="settings">The settings to change.</param>
    /// <param name="preset">The preset.</param>
    internal static void ApplyPreset(AICrawlerSettings settings, AICrawlerPreset preset)
    {
        (AICrawlerPolicy Search, AICrawlerPolicy Fetch, AICrawlerPolicy Training, AICrawlerPolicy Token)? policies = preset switch
        {
            AICrawlerPreset.AllowSearchBlockTraining => (AICrawlerPolicy.Allow, AICrawlerPolicy.Allow, AICrawlerPolicy.Disallow, AICrawlerPolicy.Disallow),
            AICrawlerPreset.AllowAll => (AICrawlerPolicy.Allow, AICrawlerPolicy.Allow, AICrawlerPolicy.Allow, AICrawlerPolicy.Allow),
            AICrawlerPreset.BlockAll => (AICrawlerPolicy.Disallow, AICrawlerPolicy.Disallow, AICrawlerPolicy.Disallow, AICrawlerPolicy.Disallow),
            AICrawlerPreset.NoRules => (AICrawlerPolicy.NoRule, AICrawlerPolicy.NoRule, AICrawlerPolicy.NoRule, AICrawlerPolicy.NoRule),
            _ => null,
        };

        if (policies is null)
        {
            return;
        }

        settings.SearchPolicy = policies.Value.Search;
        settings.UserFetchPolicy = policies.Value.Fetch;
        settings.TrainingPolicy = policies.Value.Training;
        settings.UseTokenPolicy = policies.Value.Token;
    }

    private void Populate(AICrawlerSettingsViewModel model, AICrawlerSettings settings)
    {
        model.Preset = AICrawlerPreset.Custom;
        model.SearchPolicy = settings.SearchPolicy;
        model.UserFetchPolicy = settings.UserFetchPolicy;
        model.TrainingPolicy = settings.TrainingPolicy;
        model.UseTokenPolicy = settings.UseTokenPolicy;
        model.Overrides = new Dictionary<string, AICrawlerPolicy>(settings.Overrides ?? [], StringComparer.OrdinalIgnoreCase);
        model.WriteContentSignals = settings.WriteContentSignals;
        model.Crawlers = _crawlerOptions.Crawlers
            .Where(crawler => AICrawlerRobotsWriter.IsValidUserAgent(crawler.UserAgent))
            .DistinctBy(crawler => crawler.UserAgent, StringComparer.OrdinalIgnoreCase)
            .OrderBy(crawler => crawler.Purpose)
            .ThenBy(crawler => crawler.Owner, StringComparer.OrdinalIgnoreCase)
            .Select(crawler => new AICrawlerViewModel
            {
                UserAgent = crawler.UserAgent,
                Owner = crawler.Owner,
                DocumentationUrl = crawler.DocumentationUrl,
                Purpose = crawler.Purpose switch
                {
                    AICrawlerPurpose.Search => S["AI search"],
                    AICrawlerPurpose.UserFetch => S["Assistant fetch"],
                    AICrawlerPurpose.Training => S["AI training"],
                    _ => S["AI use token"],
                },
                EffectivePolicy = EffectivePolicy(settings, crawler),
            })
            .ToList();

        var index = 0;

        model.CustomCrawlers = (settings.CustomCrawlers ?? [])
            .Where(crawler => crawler is not null)
            .ToDictionary(
                _ => "c" + (index++).ToString(CultureInfo.InvariantCulture),
                crawler => new AICustomCrawlerViewModel
                {
                    UserAgent = crawler.UserAgent,
                    Owner = crawler.Owner,
                    Purpose = crawler.Purpose,
                    Policy = settings.Overrides != null && settings.Overrides.TryGetValue(crawler.UserAgent ?? string.Empty, out var policy) ? policy : AICrawlerPolicy.NoRule,
                    EffectivePolicy = EffectivePolicy(settings, crawler),
                });
    }

    /// <summary>
    /// Gets the AI crawlers that get a group from these settings and a group of their own from another provider, such
    /// as Orchard Core's Additional rules. A crawler merges the groups that name it, so its rules become hard to
    /// predict.
    /// </summary>
    private async Task<IReadOnlyList<string>> GetConflictingUserAgentsAsync(AICrawlerSettings settings)
    {
        var (allowed, disallowed) = AICrawlerRobotsWriter.GetGroups(settings, AICrawlerRobotsWriter.Combine(_crawlerOptions.Crawlers, settings.CustomCrawlers));
        var others = RobotsTxtRules.Parse(await _robotsTxtReader.ReadWithoutAICrawlersAsync()).NamedUserAgents;

        return allowed.Concat(disallowed)
            .Where(others.Contains)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private string EffectivePolicy(AICrawlerSettings settings, AICrawler crawler)
        => AICrawlerRobotsWriter.GetPolicy(settings, crawler) switch
        {
            AICrawlerPolicy.Allow => S["Allowed"],
            AICrawlerPolicy.Disallow => S["Disallowed"],
            _ => S["No rule"],
        };

    private static AICrawlerPolicy Valid(AICrawlerPolicy policy)
        => Enum.IsDefined(policy)
            ? policy
            : AICrawlerPolicy.NoRule;

    private Task<bool> AuthorizeAsync()
        => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, AdvancedSeoPermissionsProvider.ManageAdvancedSeoSettings);
}
