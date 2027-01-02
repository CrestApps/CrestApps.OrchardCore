using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.SiteBackups.Models;
using Json.Schema;

namespace CrestApps.OrchardCore.SiteBackups.Recipes;

/// <summary>
/// Describes the <c>SiteBackupSettings</c> member of Orchard Core's <c>Settings</c> recipe step to CrestApps Recipes.
/// </summary>
internal sealed class SiteBackupSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(SiteBackupSettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("Settings › Site backups.")
            .Properties(
                (nameof(SiteBackupSettings.EveryHours), Number(24, "The hours between two backups of a site. 0 turns the scheduled backups off. The plan limit 'BackupEveryHours' goes first.")),
                (nameof(SiteBackupSettings.KeepAllDays), Number(2, "The days every backup is kept.")),
                (nameof(SiteBackupSettings.KeepDays), Number(14, "The days one backup of each day is kept. The plan limit 'BackupKeepDays' goes first, and then no backup is kept longer.")),
                (nameof(SiteBackupSettings.KeepWeeks), Number(8, "The weeks one backup of each week is kept.")),
                (nameof(SiteBackupSettings.KeepMonths), Number(6, "The months one backup of each month is kept.")),
                (nameof(SiteBackupSettings.TryWeekly), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Default(true).Description("Whether the newest backup of one site is restored to a scratch place each week and compared.")))
            .AdditionalProperties(true);

    private static JsonSchemaBuilder Number(int standard, string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(0).Default(standard).Description(description);
}
