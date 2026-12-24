using CrestApps.Core;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.Tooling.Instances.Documentation;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.AI.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Tools.Drivers;

/// <summary>
/// Display driver that captures the settings for the built-in Algolia DocSearch documentation search tool
/// instance source, such as the application identifier, the search-only API key, and the index name.
/// </summary>
internal sealed class AlgoliaDocumentationToolInstanceDisplayDriver : DisplayDriver<AIToolInstance>
{
    private static readonly LocalizationSource _algoliaIndexSource = LocalizationSource.Create<AlgoliaDocumentationToolInstanceDisplayDriver>("Algolia index");

    private readonly IServiceProvider _serviceProvider;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AlgoliaDocumentationToolInstanceDisplayDriver"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AlgoliaDocumentationToolInstanceDisplayDriver(
        IServiceProvider serviceProvider,
        IStringLocalizer<AlgoliaDocumentationToolInstanceDisplayDriver> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIToolInstance instance, BuildEditorContext context)
    {
        if (!IsSource(instance))
        {
            return null;
        }

        return Initialize<AlgoliaDocumentationToolInstanceViewModel>("AlgoliaDocumentationToolInstance_Edit", model =>
        {
            var settings = instance.GetOrCreate<AlgoliaDocumentationToolSettings>();

            model.ApplicationId = settings.ApplicationId;
            model.IndexName = settings.IndexName;
            model.MaxResults = settings.MaxResults;

            var apiKey = instance.GetStoredSecret(nameof(settings.ApiKey), settings.ApiKey);
            model.ApiKey = apiKey.ToInput();
            model.HasApiKey = apiKey.IsSet;
        }).Location(l => l.Zone("Content", "5").Card(_algoliaIndexSource, "20"));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIToolInstance instance, UpdateEditorContext context)
    {
        if (!IsSource(instance))
        {
            return null;
        }

        var model = new AlgoliaDocumentationToolInstanceViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var existing = instance.GetOrCreate<AlgoliaDocumentationToolSettings>();

        if (string.IsNullOrWhiteSpace(model.ApplicationId))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ApplicationId), S["The application ID is required."]);
        }

        if (string.IsNullOrWhiteSpace(model.IndexName))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.IndexName), S["The index name is required."]);
        }

        if (model.MaxResults.HasValue && model.MaxResults.Value <= 0)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.MaxResults), S["The maximum results must be greater than zero."]);
        }

        // The editor never shows the stored key, so whoever changes the application, which names the server, may not know
        // it. The key must not go to another server.
        var moved = !string.IsNullOrWhiteSpace(model.ApplicationId) && ToolInstanceCredentialServers.HasAlgoliaMoved(existing.ApplicationId, model.ApplicationId);

        var apiKey = await CredentialEditor.ApplySecretAsync(
            context,
            _serviceProvider,
            DocumentationToolConstants.AlgoliaDataProtectionPurpose,
            instance.GetStoredSecret(nameof(existing.ApiKey), existing.ApiKey),
            model.ApiKey,
            moved,
            Prefix,
            nameof(model.ApiKey),
            S,
            S["The search-only API key is required."]);

        instance.Put(new AlgoliaDocumentationToolSettings
        {
            ApplicationId = model.ApplicationId?.Trim(),
            ApiKey = apiKey.ProtectedValue,
            IndexName = model.IndexName?.Trim(),
            MaxResults = model.MaxResults,
        });

        instance.SetSecretName(nameof(existing.ApiKey), apiKey.SecretName);

        return Edit(instance, context);
    }

    private static bool IsSource(AIToolInstance instance)
        => string.Equals(instance.Source, DocumentationToolConstants.AlgoliaSourceName, StringComparison.OrdinalIgnoreCase);
}
