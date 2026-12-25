using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentFields.Fields;
using OrchardCore.ContentFields.Settings;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Records;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Data;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Lists.Models;
using OrchardCore.Title.Models;
using YesSql;
using YesSql.Services;
using YesSql.Sql;
using YesSql.Sql.Schema;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Migrations;

/// <summary>
/// Creates the CRM parts with their content fields, the <c>LeadSource</c> content type, the lead and opportunity
/// indexes, and seeds the lead statuses and opportunity stages. The <c>Account</c> type comes from the Accounts
/// feature, which the CRM depends on.
/// </summary>
/// <remarks>
/// The migration never alters a content type that already exists, and it creates no contact, lead or opportunity
/// type: those are the tenant's to name.
/// </remarks>
public sealed class CrmMigrations : OmnichannelIndexMigration
{
    private const int FieldMoveBatchSize = 200;

    private readonly IContentDefinitionManager _contentDefinitionManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="CrmMigrations"/> class.
    /// </summary>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="store">The YesSql store.</param>
    /// <param name="dbConnectionAccessor">The database connection accessor.</param>
    /// <param name="logger">The logger.</param>
    public CrmMigrations(
        IContentDefinitionManager contentDefinitionManager,
        IStore store,
        IDbConnectionAccessor dbConnectionAccessor,
        ILogger<CrmMigrations> logger)
        : base(store, dbConnectionAccessor, logger)
    {
        _contentDefinitionManager = contentDefinitionManager;
    }

    /// <summary>
    /// Creates the CRM parts, the account type, the indexes and the seeded catalogs.
    /// </summary>
    public async Task<int> CreateAsync()
    {
        await _contentDefinitionManager.AlterPartDefinitionAsync(OmnichannelConstants.ContentParts.Lead, part => part
            .Attachable()
            .WithDisplayName("Lead")
            .WithDescription("Marks a contact type as a lead type: its records are called and texted like contacts but kept apart from them until they are converted. Attach it together with the Omnichannel Contact part."));

        await _contentDefinitionManager.AlterPartDefinitionAsync(OmnichannelConstants.ContentParts.Opportunity, part => part
            .Attachable()
            .WithDisplayName("Opportunity")
            .WithDescription("Marks a content type as an opportunity, a deal in progress with a stage, an amount and a close date. Attach it to one content type per kind of deal."));

        await CreateLeadSourceTypeAsync();
        await AddLeadFieldsAsync();
        await AddOpportunityFieldsAsync();

        // A tenant can hold one of these tables from an earlier install although its migration was never recorded.
        // Creating it again failed this step on every start ("There is already an object named ..."), so only a
        // missing table is created, and a table that is already there is given every column it lacks.
        var existingTableFound = false;

        if (await IndexTableExistsAsync<LeadIndex>(null))
        {
            existingTableFound = true;
        }
        else
        {
            await CreateLeadIndexAsync(SchemaBuilder);
        }

        if (await IndexTableExistsAsync<OpportunityIndex>(null))
        {
            existingTableFound = true;
        }
        else
        {
            await CreateOpportunityIndexAsync(SchemaBuilder);
        }

        if (existingTableFound)
        {
            await EnsureIndexColumnsAsync();
        }

        if (existingTableFound)
        {
            if (Logger.IsEnabled(LogLevel.Warning))
            {
                Logger.LogWarning("The CRM index tables were partly present before the CRM migration ran; existing leads and opportunities will be moved into fields and indexed again.");
            }

            ShellScope.AddDeferredTask(MoveValuesIntoFieldsAsync);
        }

        await EnsureLeadImportIndexAsync();

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider
            .GetRequiredService<CrmCatalogSeeder>()
            .SeedAsync());

        return 8;
    }

    /// <summary>
    /// Adds the lead source content type, moves the data of the lead and opportunity parts into content fields, and
    /// adds the lead source identifier column to the lead and opportunity indexes. Stored values move into the
    /// fields; free-text sources cannot name a lead source item, so they are dropped. The old free-text
    /// <c>Source</c> columns are left in place, unused, because migrations only add to the schema.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom1Async()
    {
        await CreateLeadSourceTypeAsync();
        await AddLeadFieldsAsync();
        await AddOpportunityFieldsAsync();

        // A tenant can be recorded at version 1 without the index tables; adding a column to a missing table would
        // fail the migration, so the tables are created first.
        await EnsureIndexTablesAsync();

        await EnsureColumnExistsAsync<LeadIndex>(
            null,
            "SourceId",
            table => table.AddColumn<string>("SourceId", column => column.WithLength(26)),
            "add the 'SourceId' column to the lead index");

        await EnsureColumnExistsAsync<OpportunityIndex>(
            null,
            "SourceId",
            table => table.AddColumn<string>("SourceId", column => column.WithLength(26)),
            "add the 'SourceId' column to the opportunity index");

        ShellScope.AddDeferredTask(MoveValuesIntoFieldsAsync);

        return 3;
    }

    /// <summary>
    /// Recreates the lead and opportunity index tables on tenants whose migration was recorded without them. A
    /// missing table fails every content save that maps to it, and with it any bulk import into the tenant.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom2Async()
    {
        await EnsureIndexTablesAsync();

        return 3;
    }

    /// <summary>
    /// Adds the index of the file imports leads arrived in, so the leads of one file can be loaded together, and
    /// records the imports already made on the leads they wrote.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom3Async()
    {
        await EnsureLeadImportIndexAsync();

        return 4;
    }

    /// <summary>
    /// Adds the covering index the leads list needs to filter and count on a large tenant without a lookup per lead.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom4Async()
    {
        if (await IndexTableExistsAsync<LeadIndex>(null))
        {
            await IndexTableIndexCreation.CreateIfMissingAsync<LeadIndex>(
                SchemaBuilder,
                LeadConvertedIndexName,
                collection: null,
                "DocumentId",
                "IsConverted",
                "Published",
                "Latest");
        }

        return 5;
    }

    /// <summary>
    /// Adds the index the leads list counts its leads from, so the count reads only the leads it counts.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom5Async()
    {
        if (await IndexTableExistsAsync<LeadIndex>(null))
        {
            await IndexTableIndexCreation.CreateIfMissingAsync<LeadIndex>(
                SchemaBuilder,
                LeadCountIndexName,
                collection: null,
                _leadCountIndexColumns);
        }

        return 6;
    }

    /// <summary>
    /// Adds the lead and opportunity index columns that a table from an earlier install is missing. Such a table was
    /// kept by the create step, which only added <c>SourceId</c> to it, so a tenant could lack a column every query of
    /// the index names: the Opportunities list failed with "Invalid column name 'IsClosed'". The leads and opportunities
    /// are indexed again when a column was added, so the new column holds their values rather than its default.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom6Async()
    {
        if (await EnsureIndexColumnsAsync())
        {
            if (Logger.IsEnabled(LogLevel.Warning))
            {
                Logger.LogWarning("Added the columns the CRM index tables were missing; existing leads and opportunities will be indexed again.");
            }

            ShellScope.AddDeferredTask(MoveValuesIntoFieldsAsync);
        }

        return 7;
    }

    /// <summary>
    /// Makes the seeded <c>Working - Contacted</c> status the one a lead moves to once an activity for it is completed,
    /// so a lead that was called is no longer loaded by a load that picks the default status, then moves the leads that
    /// were already called there. Both run as deferred tasks, after the request that ran the migration, so a large
    /// tenant does not hold up its activation; each deferred task runs in its own scope, so the backfill reads the
    /// status the first one saved.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public static int UpdateFrom7()
    {
        ShellScope.AddDeferredTask(scope => scope.ServiceProvider
            .GetRequiredService<CrmCatalogSeeder>()
            .SeedContactedStatusAsync());

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider
            .GetRequiredService<LeadContactedStatusBackfill>()
            .RunAsync());

        return 8;
    }

    // PSA lane wp07
    /// <summary>
    /// Adds the forecast category and the one-time and monthly recurring amounts of the primary quote to the opportunity
    /// index (plan M04 item 4). Existing opportunities read as Pipeline with no quote until they are saved again.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom8Async()
    {
        await EnsureIndexColumnsAsync();

        return 9;
    }

    // Gives an existing lead or opportunity index table every column this version maps. Returns whether any was added.
    private async Task<bool> EnsureIndexColumnsAsync()
    {
        var added = false;

        if (await IndexTableExistsAsync<LeadIndex>(null))
        {
            foreach (var (name, addColumn) in _leadIndexColumns)
            {
                added |= await EnsureColumnExistsAsync<LeadIndex>(null, name, addColumn, $"add the '{name}' column to the lead index");
            }
        }

        if (await IndexTableExistsAsync<OpportunityIndex>(null))
        {
            foreach (var (name, addColumn) in _opportunityIndexColumns)
            {
                added |= await EnsureColumnExistsAsync<OpportunityIndex>(null, name, addColumn, $"add the '{name}' column to the opportunity index");
            }
        }

        return added;
    }

    // The imports already made are recorded on their leads by LeadImportBackfillBackgroundTask, after activation:
    // recorded here, a large tenant's backfill outlived the command timeout while the tenant was starting, and the
    // version was recorded anyway, so the imports were never recorded at all.
    private async Task EnsureLeadImportIndexAsync()
    {
        if (!await IndexTableExistsAsync<LeadImportIndex>(null))
        {
            await CreateLeadImportIndexAsync(SchemaBuilder);
        }
    }

    // Creates whichever index table is missing. Items saved while it was missing have no index row, so they are
    // saved again once it exists; moving their values into fields is safe to repeat and saves every one of them.
    private async Task EnsureIndexTablesAsync()
    {
        var created = false;

        if (!await IndexTableExistsAsync<LeadIndex>(null))
        {
            await CreateLeadIndexAsync(SchemaBuilder);
            created = true;

            if (Logger.IsEnabled(LogLevel.Warning))
            {
                Logger.LogWarning("Created the missing lead index table; existing leads will be indexed again.");
            }
        }

        if (!await IndexTableExistsAsync<OpportunityIndex>(null))
        {
            await CreateOpportunityIndexAsync(SchemaBuilder);
            created = true;

            if (Logger.IsEnabled(LogLevel.Warning))
            {
                Logger.LogWarning("Created the missing opportunity index table; existing opportunities will be indexed again.");
            }
        }

        if (created)
        {
            ShellScope.AddDeferredTask(MoveValuesIntoFieldsAsync);
        }
    }

    // Leads and opportunities saved before the parts had fields hold plain values under the names the fields now use,
    // which could not be read as fields. Each is rewritten into the shape of its field, then saved to reindex it.
    private static async Task MoveValuesIntoFieldsAsync(ShellScope scope)
    {
        var store = scope.ServiceProvider.GetRequiredService<IStore>();
        var definitions = await scope.ServiceProvider.GetRequiredService<IContentDefinitionManager>().ListTypeDefinitionsAsync();

        await MoveValuesAsync(store, definitions, OmnichannelConstants.ContentParts.Lead, part =>
        {
            WrapText(part, nameof(LeadPart.Company));
            WrapText(part, nameof(LeadPart.ListName));
            WrapText(part, nameof(LeadPart.Rating));
            WrapId(part, "OwnerId", nameof(LeadPart.Owner), nameof(UserPickerField.UserIds));
            part.Remove("SourceId");

            if (part[nameof(LeadPart.Source)] is JsonValue)
            {
                part.Remove(nameof(LeadPart.Source));
            }
        });

        await MoveValuesAsync(store, definitions, OmnichannelConstants.ContentParts.Opportunity, part =>
        {
            WrapValue(part, nameof(OpportunityPart.Amount));
            WrapValue(part, nameof(OpportunityPart.CloseDate));
            WrapId(part, "OwnerId", nameof(OpportunityPart.Owner), nameof(UserPickerField.UserIds));
            WrapId(part, "PrimaryContactItemId", nameof(OpportunityPart.PrimaryContact), nameof(ContentPickerField.ContentItemIds));
            part.Remove("SourceId");

            if (part[nameof(OpportunityPart.Source)] is JsonValue)
            {
                part.Remove(nameof(OpportunityPart.Source));
            }
        });
    }

    private static async Task MoveValuesAsync(
        IStore store,
        IEnumerable<ContentTypeDefinition> definitions,
        string partName,
        Action<JsonObject> move)
    {
        var contentTypes = definitions
            .Where(definition => Core.Services.OmnichannelRecordKinds.HasPart(definition, partName))
            .Select(definition => definition.Name)
            .ToArray();

        if (contentTypes.Length == 0)
        {
            return;
        }

        var documentId = 0L;

        while (true)
        {
            await using var session = store.CreateSession();

            var batch = (await session.Query<ContentItem, ContentItemIndex>(index =>
                    index.ContentType.IsIn(contentTypes) &&
                    index.DocumentId > documentId)
                .OrderBy(index => index.DocumentId)
                .Take(FieldMoveBatchSize)
                .ListAsync())
                .ToList();

            if (batch.Count == 0)
            {
                break;
            }

            foreach (var contentItem in batch)
            {
                documentId = Math.Max(documentId, contentItem.Id);

                if (((JsonObject)contentItem.Content)[partName] is JsonObject part)
                {
                    move(part);
                    await session.SaveAsync(contentItem);
                }
            }

            await session.SaveChangesAsync();
        }
    }

    private static void WrapText(JsonObject part, string name)
    {
        if (part[name] is JsonValue value)
        {
            part[name] = new JsonObject
            {
                [nameof(TextField.Text)] = value.ToString(),
            };
        }
    }

    private static void WrapValue(JsonObject part, string name)
    {
        if (part[name] is JsonValue value)
        {
            part[name] = new JsonObject
            {
                ["Value"] = value.DeepClone(),
            };
        }
    }

    private static void WrapId(JsonObject part, string oldName, string fieldName, string idsName)
    {
        var id = part[oldName] is JsonValue value ? value.ToString() : null;

        part.Remove(oldName);

        if (!string.IsNullOrEmpty(id) && part[fieldName] is null)
        {
            part[fieldName] = new JsonObject
            {
                [idsName] = new JsonArray(JsonValue.Create(id)),
            };
        }
    }

    private Task AddLeadFieldsAsync()
    {
        return _contentDefinitionManager.AlterPartDefinitionAsync(OmnichannelConstants.ContentParts.Lead, part => part
            .WithField(nameof(LeadPart.Company), field => field
                .OfType(nameof(TextField))
                .WithDisplayName("Company")
                .WithPosition("1")
                .WithSettings(new TextFieldSettings
                {
                    Hint = "The company the lead works for. Converting the lead creates or picks an account with this name.",
                }))
            .WithField(nameof(LeadPart.Source), field => field
                .OfType(nameof(ContentPickerField))
                .WithDisplayName("Lead source")
                .WithPosition("2")
                .WithSettings(new ContentPickerFieldSettings
                {
                    Hint = "Where the lead came from, for example Web form, Purchased list or Trade show.",
                    DisplayedContentTypes = [OmnichannelConstants.ContentTypes.LeadSource],
                }))
            .WithField(nameof(LeadPart.ListName), field => field
                .OfType(nameof(TextField))
                .WithDisplayName("List")
                .WithPosition("3")
                .WithSettings(new TextFieldSettings
                {
                    Hint = "The list or import the lead arrived in, so the whole list can be loaded and reported on together.",
                }))
            .WithField(nameof(LeadPart.Rating), field => field
                .OfType(nameof(TextField))
                .WithDisplayName("Rating")
                .WithPosition("4")
                .WithEditor("PredefinedList")
                .MergeSettings<TextFieldPredefinedListEditorSettings>(settings =>
                {
                    settings.Editor = EditorOption.Dropdown;
                    settings.DefaultValue = string.Empty;
                    settings.Options = LeadRatings.All
                        .Select(rating => new ListValueOption
                        {
                            Name = rating,
                            Value = rating,
                        })
                        .ToArray();
                }))
            .WithField(nameof(LeadPart.Owner), field => field
                .OfType(nameof(UserPickerField))
                .WithDisplayName("Lead owner")
                .WithPosition("5")
                .WithSettings(new UserPickerFieldSettings
                {
                    Hint = "The person responsible for working the lead.",
                    DisplayAllUsers = true,
                })));
    }

    private async Task AddOpportunityFieldsAsync()
    {
        // The primary contact picker lists the contact types; the account list synchronizer keeps it current as
        // contact types are added or removed.
        var contactTypes = (await _contentDefinitionManager.ListTypeDefinitionsAsync())
            .Where(Core.Services.OmnichannelRecordKinds.IsContact)
            .Select(definition => definition.Name)
            .ToArray();

        await _contentDefinitionManager.AlterPartDefinitionAsync(OmnichannelConstants.ContentParts.Opportunity, part => part
            .WithField(nameof(OpportunityPart.Amount), field => field
                .OfType(nameof(NumericField))
                .WithDisplayName("Amount")
                .WithPosition("1")
                .WithSettings(new NumericFieldSettings
                {
                    Hint = "The expected value of the deal.",
                    Scale = 2,
                    Minimum = 0,
                }))
            .WithField(nameof(OpportunityPart.CloseDate), field => field
                .OfType(nameof(DateField))
                .WithDisplayName("Close date")
                .WithPosition("2")
                .WithSettings(new DateFieldSettings
                {
                    Hint = "When the deal is expected to close.",
                }))
            .WithField(nameof(OpportunityPart.PrimaryContact), field => field
                .OfType(nameof(ContentPickerField))
                .WithDisplayName("Primary contact")
                .WithPosition("3")
                .WithSettings(new ContentPickerFieldSettings
                {
                    Hint = "The main person the deal is with.",
                    DisplayedContentTypes = contactTypes,
                }))
            .WithField(nameof(OpportunityPart.Owner), field => field
                .OfType(nameof(UserPickerField))
                .WithDisplayName("Opportunity owner")
                .WithPosition("4")
                .WithSettings(new UserPickerFieldSettings
                {
                    Hint = "The person responsible for the deal.",
                    DisplayAllUsers = true,
                }))
            .WithField(nameof(OpportunityPart.Source), field => field
                .OfType(nameof(ContentPickerField))
                .WithDisplayName("Lead source")
                .WithPosition("5")
                .WithSettings(new ContentPickerFieldSettings
                {
                    Hint = "Where the deal came from. A converted lead passes its source on.",
                    DisplayedContentTypes = [OmnichannelConstants.ContentTypes.LeadSource],
                })));
    }

    private async Task CreateLeadSourceTypeAsync()
    {
        if (await _contentDefinitionManager.GetTypeDefinitionAsync(OmnichannelConstants.ContentTypes.LeadSource) is not null)
        {
            return;
        }

        await _contentDefinitionManager.AlterTypeDefinitionAsync(OmnichannelConstants.ContentTypes.LeadSource, type => type
            .WithDisplayName("Lead Source")
            .Creatable()
            .Listable()
            .Securable()
            .WithPart<TitlePart>(part => part
                .WithPosition("1")
                .WithSettings(new TitlePartSettings
                {
                    Options = TitlePartOptions.EditableRequired,
                })));
    }

    internal static async Task CreateLeadIndexAsync(ISchemaBuilder schemaBuilder)
    {
        await schemaBuilder.CreateMapIndexTableAsync<LeadIndex>(table => table
            .Column<string>("ContentItemId", column => column.WithLength(26))
            .Column<string>("ContentType", column => column.WithLength(255))
            .Column<bool>("Published", column => column.NotNull().WithDefault(false))
            .Column<bool>("Latest", column => column.NotNull().WithDefault(false))
            .Column<string>("StatusId", column => column.WithLength(50))
            .Column<bool>("IsClosed", column => column.NotNull().WithDefault(false))
            .Column<bool>("IsConverted", column => column.NotNull().WithDefault(false))
            .Column<string>("SourceId", column => column.WithLength(26))
            .Column<string>("ListName", column => column.WithLength(255))
            .Column<string>("Rating", column => column.WithLength(20))
            .Column<string>("OwnerId", column => column.WithLength(50))
            .Column<string>("ConvertedContactItemId", column => column.WithLength(26))
            .Column<DateTime>("ConvertedUtc", column => column.Nullable())
            .Column<DateTime>("CreatedUtc", column => column.Nullable()));

        await schemaBuilder.AlterIndexTableAsync<LeadIndex>(table => table
            .CreateIndex("IDX_LeadIndex_DocumentId", "DocumentId", "ContentItemId", "Published", "Latest"));

        await schemaBuilder.AlterIndexTableAsync<LeadIndex>(table => table
            .CreateIndex("IDX_LeadIndex_Status", "StatusId", "IsConverted", "Published", "Latest"));

        await schemaBuilder.AlterIndexTableAsync<LeadIndex>(table => table
            .CreateIndex("IDX_LeadIndex_ListName", "ListName", "IsConverted", "Published", "Latest"));

        await schemaBuilder.AlterIndexTableAsync<LeadIndex>(table => table
            .CreateIndex("IDX_LeadIndex_Owner", "OwnerId", "IsConverted", "Published", "Latest"));

        await schemaBuilder.AlterIndexTableAsync<LeadIndex>(table => table
            .CreateIndex(LeadConvertedIndexName, "DocumentId", "IsConverted", "Published", "Latest"));

        await schemaBuilder.AlterIndexTableAsync<LeadIndex>(table => table
            .CreateIndex(LeadCountIndexName, _leadCountIndexColumns));
    }

    // Covers the join from the content list to the lead index together with the converted filter, so counting a
    // large lead list reads this index alone instead of looking up every lead row to test IsConverted.
    private const string LeadConvertedIndexName = "IDX_LeadIndex_DocumentId_Converted";

    // Covers the count of the leads list (LeadListCountQueryFactory): the lead types, whether the lead was converted
    // and the version, so the count seeks to the leads it counts and reads nothing else.
    private const string LeadCountIndexName = "IDX_LeadIndex_ContentType_Converted";

    private static readonly string[] _leadCountIndexColumns = ["ContentType", "IsConverted", "Latest", "Published"];

    // The columns CreateLeadIndexAsync and CreateOpportunityIndexAsync create, for a table that was already there.
    private static readonly (string Name, Action<IAlterTableCommand> AddColumn)[] _leadIndexColumns =
    [
        ("ContentItemId", table => table.AddColumn<string>("ContentItemId", column => column.WithLength(26))),
        ("ContentType", table => table.AddColumn<string>("ContentType", column => column.WithLength(255))),
        ("Published", table => table.AddColumn<bool>("Published", column => column.NotNull().WithDefault(false))),
        ("Latest", table => table.AddColumn<bool>("Latest", column => column.NotNull().WithDefault(false))),
        ("StatusId", table => table.AddColumn<string>("StatusId", column => column.WithLength(50))),
        ("IsClosed", table => table.AddColumn<bool>("IsClosed", column => column.NotNull().WithDefault(false))),
        ("IsConverted", table => table.AddColumn<bool>("IsConverted", column => column.NotNull().WithDefault(false))),
        ("SourceId", table => table.AddColumn<string>("SourceId", column => column.WithLength(26))),
        ("ListName", table => table.AddColumn<string>("ListName", column => column.WithLength(255))),
        ("Rating", table => table.AddColumn<string>("Rating", column => column.WithLength(20))),
        ("OwnerId", table => table.AddColumn<string>("OwnerId", column => column.WithLength(50))),
        ("ConvertedContactItemId", table => table.AddColumn<string>("ConvertedContactItemId", column => column.WithLength(26))),
        ("ConvertedUtc", table => table.AddColumn<DateTime>("ConvertedUtc", column => column.Nullable())),
        ("CreatedUtc", table => table.AddColumn<DateTime>("CreatedUtc", column => column.Nullable())),
    ];

    private static readonly (string Name, Action<IAlterTableCommand> AddColumn)[] _opportunityIndexColumns =
    [
        ("ContentItemId", table => table.AddColumn<string>("ContentItemId", column => column.WithLength(26))),
        ("ContentType", table => table.AddColumn<string>("ContentType", column => column.WithLength(255))),
        ("Published", table => table.AddColumn<bool>("Published", column => column.NotNull().WithDefault(false))),
        ("Latest", table => table.AddColumn<bool>("Latest", column => column.NotNull().WithDefault(false))),
        ("StageId", table => table.AddColumn<string>("StageId", column => column.WithLength(50))),
        ("IsClosed", table => table.AddColumn<bool>("IsClosed", column => column.NotNull().WithDefault(false))),
        ("IsWon", table => table.AddColumn<bool>("IsWon", column => column.NotNull().WithDefault(false))),
        ("Probability", table => table.AddColumn<int>("Probability", column => column.Nullable())),
        ("Amount", table => table.AddColumn<decimal>("Amount", column => column.Nullable())),
        ("CloseDate", table => table.AddColumn<DateTime>("CloseDate", column => column.Nullable())),
        ("OwnerId", table => table.AddColumn<string>("OwnerId", column => column.WithLength(50))),
        ("AccountContentItemId", table => table.AddColumn<string>("AccountContentItemId", column => column.WithLength(26))),
        ("CampaignId", table => table.AddColumn<string>("CampaignId", column => column.WithLength(50))),
        ("PrimaryContactItemId", table => table.AddColumn<string>("PrimaryContactItemId", column => column.WithLength(26))),
        ("SourceId", table => table.AddColumn<string>("SourceId", column => column.WithLength(26))),
        ("ConvertedFromLeadItemId", table => table.AddColumn<string>("ConvertedFromLeadItemId", column => column.WithLength(26))),
        ("CreatedUtc", table => table.AddColumn<DateTime>("CreatedUtc", column => column.Nullable())),
        ("ForecastCategory", table => table.AddColumn<int>("ForecastCategory", column => column.NotNull().WithDefault(0))),
        ("OneTimeAmount", table => table.AddColumn<decimal>("OneTimeAmount", column => column.Nullable())),
        ("RecurringAmount", table => table.AddColumn<decimal>("RecurringAmount", column => column.Nullable())),
    ];

    internal static async Task CreateLeadImportIndexAsync(ISchemaBuilder schemaBuilder)
    {
        await schemaBuilder.CreateMapIndexTableAsync<LeadImportIndex>(table => table
            .Column<string>("ContentItemId", column => column.WithLength(26))
            .Column<string>("ContentType", column => column.WithLength(255))
            .Column<bool>("Published", column => column.NotNull().WithDefault(false))
            .Column<bool>("Latest", column => column.NotNull().WithDefault(false))
            .Column<string>("EntryId", column => column.WithLength(26))
            .Column<string>("FileName", column => column.WithLength(255))
            .Column<DateTime>("ImportedUtc", column => column.NotNull()));

        await schemaBuilder.AlterIndexTableAsync<LeadImportIndex>(table => table
            .CreateIndex("IDX_LeadImportIndex_DocumentId", "DocumentId", "ContentItemId", "Published", "Latest"));

        await schemaBuilder.AlterIndexTableAsync<LeadImportIndex>(table => table
            .CreateIndex("IDX_LeadImportIndex_EntryId", "EntryId", "ContentType", "Published", "Latest"));
    }

    private static async Task CreateOpportunityIndexAsync(ISchemaBuilder schemaBuilder)
    {
        await schemaBuilder.CreateMapIndexTableAsync<OpportunityIndex>(table => table
            .Column<string>("ContentItemId", column => column.WithLength(26))
            .Column<string>("ContentType", column => column.WithLength(255))
            .Column<bool>("Published", column => column.NotNull().WithDefault(false))
            .Column<bool>("Latest", column => column.NotNull().WithDefault(false))
            .Column<string>("StageId", column => column.WithLength(50))
            .Column<bool>("IsClosed", column => column.NotNull().WithDefault(false))
            .Column<bool>("IsWon", column => column.NotNull().WithDefault(false))
            .Column<int>("Probability", column => column.Nullable())
            .Column<decimal>("Amount", column => column.Nullable())
            .Column<DateTime>("CloseDate", column => column.Nullable())
            .Column<string>("OwnerId", column => column.WithLength(50))
            .Column<string>("AccountContentItemId", column => column.WithLength(26))
            .Column<string>("CampaignId", column => column.WithLength(50))
            .Column<string>("PrimaryContactItemId", column => column.WithLength(26))
            .Column<string>("SourceId", column => column.WithLength(26))
            .Column<string>("ConvertedFromLeadItemId", column => column.WithLength(26))
            .Column<DateTime>("CreatedUtc", column => column.Nullable()));

        await schemaBuilder.AlterIndexTableAsync<OpportunityIndex>(table => table
            .CreateIndex("IDX_OpportunityIndex_DocumentId", "DocumentId", "ContentItemId", "Published", "Latest"));

        await schemaBuilder.AlterIndexTableAsync<OpportunityIndex>(table => table
            .CreateIndex("IDX_OpportunityIndex_Stage", "StageId", "IsClosed", "Published", "Latest"));

        await schemaBuilder.AlterIndexTableAsync<OpportunityIndex>(table => table
            .CreateIndex("IDX_OpportunityIndex_Account", "AccountContentItemId", "Published", "Latest"));

        await schemaBuilder.AlterIndexTableAsync<OpportunityIndex>(table => table
            .CreateIndex("IDX_OpportunityIndex_CloseDate", "CloseDate", "IsClosed", "Published", "Latest"));
    }
}
