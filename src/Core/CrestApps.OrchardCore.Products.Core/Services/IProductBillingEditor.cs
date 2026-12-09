using System.Text.Json;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Products.Core.Services;

/// <summary>Lets the subscription feature validate billing changes before the product draft is opened.</summary>
public interface IProductBillingEditor
{
    /// <summary>Prepares an edit for the version being saved, or returns a validation error.</summary>
    (Action<ContentItem> Apply, string Error) Prepare(ContentItem product, JsonElement changes);
}
