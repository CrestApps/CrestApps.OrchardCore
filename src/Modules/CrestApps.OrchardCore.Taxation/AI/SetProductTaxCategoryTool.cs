using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Taxation.AI;

/// <summary>
/// Sets whether a product is taxed, and its tax category, classification and external tax codes, as the Taxation part
/// of the product's editor does (<see cref="TaxRuleEditorRules.ApplyPart"/>, with the part's settings on the product's
/// type), through <see cref="ProductChangeService"/>: <c>EditContent</c> on the product, published unless a draft is asked for.
/// </summary>
internal sealed class SetProductTaxCategoryTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setProductTaxCategory";

    private static readonly JsonElement _jsonSchema = Schema($$"""
    {
      "type": "object",
      "properties": {
        "contentItemId": { "type": "string", "description": "The product's content item id, from listProducts." },
        "taxable": { "type": "boolean", "description": "Whether the product is taxed. Left out, it keeps its value." },
        "taxCategoryCode": { "type": ["string", "null"], "description": "The tax category code (listRecords with the kind taxCategory); null for none, so the type's default applies." },
        "taxClassificationCode": { "type": ["string", "null"], "description": "The tax classification code, when the product type shows it." },
        "externalTaxCode": { "type": ["string", "null"], "description": "The tax code of an outside tax service (such as TaxJar), when the product type shows it." },
        "publish": { "type": "boolean", "description": "{{ProductChangeService.PublishDescription}}" }
      },
      "required": ["contentItemId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets whether a product is taxed and its tax category, classification and external tax codes, as the Taxation part of the product's editor does. Publishes the change unless asked to save a draft. Only the fields given change.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    /// <remarks>
    /// Checked on the product, as the product editor does, so an editor who may edit only some products is not refused
    /// up front.
    /// </remarks>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var products = ProductChangeService.From(services);
        var (latest, type, error) = await products.LoadAsync(Read(arguments, "contentItemId"));

        if (latest is null)
        {
            return error;
        }

        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(caller, CommonPermissions.EditContent, latest))
        {
            return NotAllowedMessage;
        }

        if (type.Parts.FirstOrDefault(part => part.PartDefinition.Name == nameof(TaxationPart)) is not { } typePart)
        {
            return $"Nothing was changed: the product type '{latest.ContentType}' has no Taxation part. Add the part to the content type first.";
        }

        var settings = typePart.GetSettings<TaxationPartSettings>();

        if (!settings.AllowClassificationOverride && (arguments.ContainsKey("taxCategoryCode") || arguments.ContainsKey("taxClassificationCode")))
        {
            return $"Nothing was changed: products of the type '{latest.ContentType}' take the type's tax category and classification; change them in the type's Taxation part settings.";
        }

        if (!settings.ShowClassification && arguments.ContainsKey("taxClassificationCode"))
        {
            return $"Nothing was changed: products of the type '{latest.ContentType}' have no tax classification of their own.";
        }

        if (!settings.ShowExternalTaxCode && arguments.ContainsKey("externalTaxCode"))
        {
            return $"Nothing was changed: products of the type '{latest.ContentType}' have no external tax code.";
        }

        var current = latest.TryGet<TaxationPart>(out var existing) ? existing : new TaxationPart();
        var category = arguments.ContainsKey("taxCategoryCode") ? Read(arguments, "taxCategoryCode") : current.TaxCategoryCode;

        if (category is not null && arguments.ContainsKey("taxCategoryCode") &&
            (await services.GetRequiredService<INamedCatalog<TaxCategory>>().GetAllAsync(cancellationToken)).All(candidate => !string.Equals(candidate.Code, category, StringComparison.OrdinalIgnoreCase)))
        {
            return $"Nothing was changed: no tax category has the code '{category}'. List them with listRecords and the kind taxCategory.";
        }

        var taxable = ReadBool(arguments, "taxable") ?? current.Taxable;
        var classification = arguments.ContainsKey("taxClassificationCode") ? Read(arguments, "taxClassificationCode") : current.TaxClassificationCode;
        var external = arguments.ContainsKey("externalTaxCode") ? Read(arguments, "externalTaxCode") : current.ExternalTaxCode;

        var (item, published, saveError) = await products.SaveAsync(caller, latest, ReadBool(arguments, "publish") != false, version =>
            version.Alter<TaxationPart>(typePart.Name, part => TaxRuleEditorRules.ApplyPart(part, settings, taxable, category, classification, external)));

        if (item is null)
        {
            return saveError;
        }

        var saved = item.TryGet<TaxationPart>(out var written) ? written : null;

        return Json(new
        {
            contentItemId = item.ContentItemId,
            product = item.DisplayText,
            taxable = saved?.Taxable,
            taxCategoryCode = saved?.TaxCategoryCode,
            taxClassificationCode = saved?.TaxClassificationCode,
            externalTaxCode = saved?.ExternalTaxCode,
            published,
            message = published ? "The product's taxation was changed and published." : "The product's taxation was changed in a draft.",
        });
    }
}
