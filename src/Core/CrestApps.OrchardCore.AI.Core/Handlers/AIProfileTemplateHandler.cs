using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Settings;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Core.Liquid;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Core.Handlers;

/// <summary>
/// Handles catalog lifecycle events for <see cref="AIProfileTemplate"/> entries, including initialization, validation, creation, and population from JSON data.
/// </summary>
public sealed class AIProfileTemplateHandler : CatalogEntryAuditHandlerBase<AIProfileTemplate>
{
    private readonly INamedCatalog<AIProfileTemplate> _templatesCatalog;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileTemplateHandler"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor for retrieving the current user.</param>
    /// <param name="templatesCatalog">The templates catalog used for uniqueness validation.</param>
    /// <param name="clock">The clock service for obtaining the current UTC time.</param>
    /// <param name="stringLocalizer">The string localizer for validation messages.</param>
    public AIProfileTemplateHandler(
        IHttpContextAccessor httpContextAccessor,
        INamedCatalog<AIProfileTemplate> templatesCatalog,
        IClock clock,
        IStringLocalizer<AIProfileTemplateHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        _templatesCatalog = templatesCatalog;
        S = stringLocalizer;
    }

    protected override void SetCreated(AIProfileTemplate entry, DateTime createdUtc, string ownerId, string author, bool hasUser)
    {
        entry.CreatedUtc = createdUtc;

        if (hasUser)
        {
            entry.OwnerId = ownerId;
            entry.Author = author;
        }
    }

    public override Task InitializingAsync(InitializingContext<AIProfileTemplate> context, CancellationToken cancellationToken = default)
        => PopulateAsync(context.Model, context.Data, true);

    public override Task UpdatingAsync(UpdatingContext<AIProfileTemplate> context, CancellationToken cancellationToken = default)
    {
        StampModified(context.Model);

        return PopulateAsync(context.Model, context.Data, false);
    }

    public override async Task ValidatingAsync(ValidatingContext<AIProfileTemplate> context, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(context.Model.Name))
        {
            context.Result.Fail(new ValidationResult(S["Template name is required."], [nameof(AIProfileTemplate.Name)]));
        }
        else
        {
            var existing = await _templatesCatalog.FindByNameAsync(context.Model.Name, cancellationToken);

            if (existing is not null && existing.ItemId != context.Model.ItemId)
            {
                context.Result.Fail(new ValidationResult(S["A template with this name already exists. The name must be unique."], [nameof(AIProfileTemplate.Name)]));
            }
        }

        if (string.IsNullOrWhiteSpace(context.Model.DisplayText))
        {
            context.Result.Fail(new ValidationResult(S["Title is required."], [nameof(AIProfileTemplate.DisplayText)]));
        }

        if (!RestrictedLiquid.TryValidate(context.Model.GetOrCreate<ProfileTemplateMetadata>().SystemMessage, out var error))
        {
            context.Result.Fail(new ValidationResult(S["The instructions aren't valid Liquid: {0}", error], [nameof(ProfileTemplateMetadata.SystemMessage)]));
        }
    }

    public override Task InitializedAsync(InitializedContext<AIProfileTemplate> context, CancellationToken cancellationToken = default)
    {
        StampCreated(context.Model);

        return Task.CompletedTask;
    }

    public override Task CreatingAsync(CreatingContext<AIProfileTemplate> context, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(context.Model.DisplayText))
        {
            context.Model.DisplayText = context.Model.Name;
        }

        return Task.CompletedTask;
    }

    private static Task PopulateAsync(AIProfileTemplate template, JsonNode data, bool isNew)
    {
        if (isNew)
        {
            var name = data[nameof(AIProfileTemplate.Name)]?.GetValue<string>()?.Trim();

            if (!string.IsNullOrEmpty(name))
            {
                template.Name = name;
            }

            var source = data[nameof(AIProfileTemplate.Source)]?.GetValue<string>()?.Trim();

            if (!string.IsNullOrEmpty(source))
            {
                template.Source = source;
            }
        }

        var displayText = data[nameof(AIProfileTemplate.DisplayText)]?.GetValue<string>()?.Trim();

        if (!string.IsNullOrEmpty(displayText))
        {
            template.DisplayText = displayText;
        }

        var description = data[nameof(AIProfileTemplate.Description)]?.GetValue<string>()?.Trim();

        if (!string.IsNullOrEmpty(description))
        {
            template.Description = description;
        }

        var category = data[nameof(AIProfileTemplate.Category)]?.GetValue<string>()?.Trim();

        if (!string.IsNullOrEmpty(category))
        {
            template.Category = category;
        }

        var isListable = data[nameof(AIProfileTemplate.IsListable)];

        if (isListable != null)
        {
            template.IsListable = isListable.GetValue<bool>();
        }

        var properties = data[nameof(AIProfileTemplate.Properties)]?.AsObject();

        if (properties != null)
        {
            template.Properties ??= new Dictionary<string, object>();

            // Convert current properties to JsonObject for merge.
            var currentJson = JsonSerializer.SerializeToNode(template.Properties)?.AsObject() ?? [];

            // Snapshot existing properties before merge so named entries can be
            // merged by name (upsert) instead of being fully replaced.
            var existingSnapshot = JObject.Clone(currentJson);

            // Merge incoming properties.
            currentJson.Merge(properties, new JsonMergeSettings
            {
                MergeArrayHandling = MergeArrayHandling.Replace,
            });

            AIPropertiesMergeHelper.MergeNamedEntries(currentJson, existingSnapshot);

            // Convert back to dictionary.
            template.Properties = JsonSerializer.Deserialize<Dictionary<string, object>>(currentJson) ?? [];
        }

        if (string.IsNullOrWhiteSpace(template.DisplayText))
        {
            template.DisplayText = template.Name;
        }

        return Task.CompletedTask;
    }
}
