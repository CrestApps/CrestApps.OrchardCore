using Json.Schema;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Core.Recipes;

/// <summary>
/// Describes a file format's own settings to the recipe schema of EFT originators. Register one beside the format, with
/// <c>services.AddSingleton&lt;IEftFormatSettingsSchema, MySchema&gt;()</c>.
/// </summary>
public interface IEftFormatSettingsSchema
{
    /// <summary>
    /// Gets the name the settings are kept under in the originator's <c>Properties</c>: the name of their type.
    /// </summary>
    string SettingsName { get; }

    /// <summary>
    /// Describes the settings.
    /// </summary>
    /// <returns>The schema.</returns>
    JsonSchemaBuilder Build();
}
