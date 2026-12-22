using System.Reflection;
using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Indexes;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Indexes;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Banking.Core.Indexes;
using CrestApps.OrchardCore.Banking.Core.Services;
using CrestApps.OrchardCore.Banking.Indexes;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Indexes;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Indexes;
using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Transactions.Core.Indexes;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.Localization;
using Moq;
using YesSql;
using YesSql.Indexes;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using YesSql.Sql.Schema;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Core.Services;

/// <summary>
/// The search box of the paged admin lists, on a real SQLite store. A catalog filters by name only when its index says
/// that it holds one, so a list whose index didn't say so showed every record whatever was searched for.
/// </summary>
public sealed class CatalogListSearchTests
{
    private static readonly Dictionary<string, Func<Task<IReadOnlyList<string>>>> _lists = new(StringComparer.Ordinal)
    {
        ["Bank accounts"] = () => SearchAsync<BankAccount, BankAccountIndex>(
            new BankAccountIndexProvider(),
            session => new BankAccountStore(session, [], Mock.Of<IStringLocalizer<BankAccountStore>>()),
            name => new BankAccount { Name = name },
            account => account.Name),
        ["Agent platforms"] = () => SearchAsync<AgentPlatform, AgentPlatformIndex>(
            new AgentPlatformIndexProvider(),
            session => new AgentPlatformStore(session),
            name => new AgentPlatform { Name = name },
            platform => platform.Name),
        ["Agreements"] = () => SearchAsync<Agreement, AgreementIndex>(
            new AgreementIndexProvider(),
            session => new AgreementStore(session),
            name => new Agreement { Name = name },
            agreement => agreement.Name),
        ["Agreement types"] = () => SearchAsync<AgreementType, AgreementTypeIndex>(
            new AgreementTypeIndexProvider(),
            session => new AgreementTypeStore(session),
            name => new AgreementType { Name = name },
            type => type.Name),
        ["Queue groups"] = () => SearchAsync<ActivityQueueGroup, ActivityQueueGroupIndex>(
            new ActivityQueueGroupIndexProvider(),
            session => new ActivityQueueGroupStore(session),
            name => new ActivityQueueGroup { Name = name },
            group => group.Name),
        ["Queues"] = () => SearchAsync<ActivityQueue, ActivityQueueIndex>(
            new ActivityQueueIndexProvider(),
            session => new ActivityQueueStore(session),
            name => new ActivityQueue { Name = name },
            queue => queue.Name),
        ["Agent state reasons"] = () => SearchAsync<AgentStateReasonCode, AgentStateReasonCodeIndex>(
            new AgentStateReasonCodeIndexProvider(),
            session => new AgentStateReasonCodeStore(session),
            name => new AgentStateReasonCode { Name = name },
            reason => reason.Name),
        ["Entry points"] = () => SearchAsync<ContactCenterEntryPoint, ContactCenterEntryPointIndex>(
            new ContactCenterEntryPointIndexProvider(),
            session => new ContactCenterEntryPointStore(session),
            name => new ContactCenterEntryPoint { Name = name },
            entryPoint => entryPoint.Name),
        ["Dialer profiles"] = () => SearchAsync<DialerProfile, DialerProfileIndex>(
            new DialerProfileIndexProvider(),
            session => new DialerProfileStore(session),
            name => new DialerProfile { Name = name },
            profile => profile.Name),
        ["Voice media"] = () => SearchAsync<VoiceMediaItem, VoiceMediaItemIndex>(
            new VoiceMediaItemIndexProvider(),
            session => new VoiceMediaItemStore(session),
            name => new VoiceMediaItem { Name = name },
            item => item.Name),
        ["Late fee policies"] = () => SearchAsync<LateFeePolicy, LateFeePolicyIndex>(
            new LateFeePolicyIndexProvider(),
            session => new LateFeePolicyStore(session),
            name => new LateFeePolicy { Name = name },
            policy => policy.Name),
        ["Usage meters"] = () => SearchAsync<UsageMeter, UsageMeterIndex>(
            new UsageMeterIndexProvider(),
            session => new UsageMeterStore(session),
            name => new UsageMeter { Name = name },
            meter => meter.Name),
        ["Payment terms"] = () => SearchAsync<PaymentTerm, PaymentTermIndex>(
            new PaymentTermIndexProvider(),
            session => new PaymentTermStore(session),
            name => new PaymentTerm { Name = name },
            term => term.Name),
    };

    /// <summary>
    /// Gets the lists.
    /// </summary>
    public static TheoryData<string> Lists
        => [.. _lists.Keys];

    [Theory]
    [MemberData(nameof(Lists))]
    public async Task TheSearchBox_ListsWhatHasTheTextInItsName(string list)
    {
        // Act
        var found = await _lists[list]();

        // Assert
        Assert.Equal(["Contoso east", "Contoso west"], found);
    }

    private static async Task<IReadOnlyList<string>> SearchAsync<T, TIndex>(
        IndexProvider<T> provider,
        Func<ISession, DocumentCatalog<T, TIndex>> createStore,
        Func<string, T> create,
        Func<T, string> nameOf)
        where T : CatalogItem
        where TIndex : CatalogItemIndex
    {
        var token = TestContext.Current.CancellationToken;
        var path = Path.Combine(Path.GetTempPath(), $"catalog-search-{Guid.NewGuid():N}.db");
        var store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={path};Pooling=False"));

        try
        {
            store.RegisterIndexes([provider], provider.CollectionName);
            await store.InitializeAsync(token);

            if (!string.IsNullOrEmpty(provider.CollectionName))
            {
                await store.InitializeCollectionAsync(provider.CollectionName, token);
            }

            await using (var session = store.CreateSession())
            {
                var transaction = await session.BeginTransactionAsync(token);

                await new SchemaBuilder(store.Configuration, transaction).CreateMapIndexTableAsync<TIndex>(AddColumns, provider.CollectionName);
                await transaction.CommitAsync(token);
            }

            await using (var session = store.CreateSession())
            {
                var catalog = createStore(session);

                foreach (var name in new[] { "Contoso west", "Fabrikam", "Contoso east" })
                {
                    await catalog.CreateAsync(create(name), token);
                }

                await session.SaveChangesAsync(token);
            }

            await using (var session = store.CreateSession())
            {
                var page = await createStore(session).PageAsync(1, 10, new QueryContext { Name = "contoso", Sorted = true }, token);

                Assert.Equal(page.Entries.Count, page.Count);

                return [.. page.Entries.Select(nameOf)];
            }
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, path);
        }

        // One column for each value of the index, besides the ids the table has already: what is searched is tested here, not
        // the columns' lengths.
        static void AddColumns(ICreateTableCommand table)
        {
            var properties = typeof(TIndex).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.CanWrite && property.Name is not nameof(MapIndex.Id) and not "DocumentId");

            foreach (var property in properties)
            {
                table.Column(property.Name, Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType);
            }
        }
    }
}
