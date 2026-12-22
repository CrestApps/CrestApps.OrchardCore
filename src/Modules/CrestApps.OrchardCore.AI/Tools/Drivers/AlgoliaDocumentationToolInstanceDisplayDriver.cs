using CrestApps.Core;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.Tooling.Instances.Documentation;
using CrestApps.OrchardCore.AI.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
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

    private readonly IDataProtectionProvider _dataProtectionProvider;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AlgoliaDocumentationToolInstanceDisplayDriver"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The data protection provider used to protect the stored API key.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AlgoliaDocumentationToolInstanceDisplayDriver(
        IDataProtectionProvider dataProtectionProvider,
        IStringLocalizer<AlgoliaDocumentationToolInstanceDisplayDriver> stringLocalizer)
    {
        _dataProtectionProvider = dataProtectionProvider;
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
            model.HasApiKey = !string.IsNullOrEmpty(settings.ApiKey);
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
        var moved = !string.IsNullOrWhiteSpace(model.ApplicationId) && !CredentialDestination.IsSameServer(GetAddress(existing.ApplicationId), GetAddress(model.ApplicationId));

        var apiKey = CredentialEditor.ApplySecret(
            context,
            _dataProtectionProvider,
            DocumentationToolConstants.AlgoliaDataProtectionPurpose,
            existing.ApiKey,
            model.ApiKey,
            moved,
            Prefix,
            nameof(model.ApiKey),
            S,
            S["The search-only API key is required."]);

        instance.Put(new AlgoliaDocumentationToolSettings
        {
            ApplicationId = model.ApplicationId?.Trim(),
            ApiKey = apiKey,
            IndexName = model.IndexName?.Trim(),
            MaxResults = model.MaxResults,
        });

        return Edit(instance, context);
    }

    // The address CrestApps.Core searches an Algolia application at.
    private static string GetAddress(string applicationId)
        => string.IsNullOrWhiteSpace(applicationId) ? null : $"https://{applicationId.Trim()}-dsn.algolia.net";

    private static bool IsSource(AIToolInstance instance)
        => string.Equals(instance.Source, DocumentationToolConstants.AlgoliaSourceName, StringComparison.OrdinalIgnoreCase);
}
