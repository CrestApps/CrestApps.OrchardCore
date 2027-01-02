using System.Reflection;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.BackgroundTasks;
using CrestApps.OrchardCore.ContentTransfer.Indexes;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Entities;
using OrchardCore.Lists.Models;
using OrchardCore.Recipes.Services;
using OrchardCore.Users;
using YesSql;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The migration toolkit: each CSV template the ProfessionalServices module ships under <c>wwwroot/migration</c> imports its
/// sample file through ContentTransfer on a fresh professional services tenant, in the order a provider moving from another system loads
/// them: accounts, contacts, assets, agreements with entitlements, open tickets and rate cards.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class MigrationToolkitTests
{
    private readonly ProfessionalServicesTestHost _host;

    public MigrationToolkitTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task EachTemplate_ImportsItsSampleFile()
    {
        // Arrange: a professional services tenant with the CRM's contacts, whose Contact type comes from the CRM starter recipe.
        var tenant = await _host.CreateTenantAsync(OmnichannelConstants.Features.Crm);
        await _host.InTenantAsync(tenant, services => RunRecipeAsync(services, "OmnichannelCrmStarter"));

        // Act and assert: every template's columns are columns of its target, and its sample file imports with no failed row.
        foreach (var (file, target) in Templates)
        {
            await AssertTemplateColumnsAsync(tenant, file, target);

            AssertImported(await ImportAsync(tenant, target, file), file);
        }

        // Assert: the records, linked to each other by the names the files use.
        await _host.InTenantAsync(tenant, async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var accounts = (await session.QueryIndex<ContentItemIndex>(index => index.ContentType == AccountsConstants.ContentTypes.Account && index.Published).ListAsync())
                .ToDictionary(index => index.DisplayText, index => index.ContentItemId);

            Assert.Equal(["Contoso Ltd.", "Fabrikam Inc.", "Northwind Traders"], accounts.Keys.Order());

            var contacts = (await session.Query<ContentItem, ContentItemIndex>(index => index.ContentType == "Contact" && index.Latest).ListAsync()).ToList();
            var ana = contacts.SingleOrDefault(contact => contact.DisplayText == "Ana Ruiz");

            Assert.True(ana is not null, $"The contacts are named {string.Join(", ", contacts.Select(contact => $"[{contact.DisplayText}]"))}.");

            Assert.Equal(3, contacts.Count);
            Assert.Equal(accounts["Contoso Ltd."], ana.Get<ContainedPart>(nameof(ContainedPart))?.ListContentItemId);

            var assets = (await services.GetRequiredService<AssetStore>().GetAllAsync()).ToList();
            var firewall = Assert.Single(assets, asset => asset.Name == "CONTOSO-FW01");

            Assert.Equal(3, assets.Count);
            Assert.Equal((AssetOwnerKind.Account, accounts["Contoso Ltd."], "FW8812345"), (firewall.OwnerKind, firewall.OwnerId, firewall.SerialNumber));
            Assert.Equal(new DateOnly(2028, 3, 9), firewall.Warranty.EndDate);
            Assert.Contains(firewall.ExternalKeys, key => key.Key == "CI-1001");

            var agreements = (await services.GetRequiredService<ICatalog<Agreement>>().GetAllAsync()).ToList();
            var managed = Assert.Single(agreements, agreement => agreement.Name == "Managed services");

            Assert.Equal(2, agreements.Count);
            Assert.All(agreements, agreement => Assert.Equal(AgreementStatus.Active, agreement.Status));
            Assert.Equal(accounts["Contoso Ltd."], managed.AccountId);
            Assert.Equal(
                [("Onsite visits", EntitlementKind.Incidents, 2m), ("Remote support hours", EntitlementKind.Hours, 600m)],
                managed.Entitlements.Select(entitlement => (entitlement.Name, entitlement.Kind, entitlement.Amount)).OrderBy(entitlement => entitlement.Name));

            var tickets = (await session.Query<ContentItem, ContentItemIndex>(index => index.Latest && (index.ContentType == "Incident" || index.ContentType == "ServiceRequest")).ListAsync()).ToList();
            var printer = Assert.Single(tickets, ticket => ticket.DisplayText == "Printer on the second floor jams");
            var ticket = printer.Get<TicketPart>(TicketsConstants.PartName);

            Assert.Equal(3, tickets.Count);
            Assert.Equal((accounts["Contoso Ltd."], TicketsConstants.Channels.Import, "ana.ruiz@contoso.example"), (ticket.AccountId, ticket.Channel, ticket.RequesterContact?.Email));
            Assert.False(string.IsNullOrEmpty(ticket.Number));

            var card = Assert.Single(await services.GetRequiredService<ICatalog<RateCard>>().GetAllAsync(), card => card.Name == "Contoso rates");

            Assert.Equal(accounts["Contoso Ltd."], card.Scope.Id);
            Assert.Equal(3, card.Lines.Count);
        });
    }

    [Fact]
    public async Task ImportingTheAssetsAgain_UpdatesThemByTheirExternalId()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        var (accountsFile, accountsTarget) = Templates[0];
        var (assetsFile, assetsTarget) = Templates[2];

        AssertImported(await ImportAsync(tenant, accountsTarget, accountsFile), accountsFile);
        AssertImported(await ImportAsync(tenant, assetsTarget, assetsFile), assetsFile);

        // Act
        var again = await ImportAsync(tenant, assetsTarget, assetsFile);

        // Assert
        var count = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<AssetStore>().GetAllAsync()).Count);

        AssertImported(again, assetsFile);
        Assert.Equal(3, count);
    }

    [Fact]
    public async Task ImportingTicketsAgain_AddsNoTicketTwice_AndTellsTheSameNumberOfAnotherSystemApart()
    {
        // Arrange: a file whose first import stopped after its tickets were saved, so the person imports it again, with one
        // more row, and a file of another system that has a ticket with the same number as one of them.
        var tenant = await _host.CreateTenantAsync();
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("n") + ".csv");
        string[] rows = ["ExternalId,Subject,Desk", "1001,Mail is slow,Service Desk", "1002,VPN drops,Service Desk"];

        await File.WriteAllLinesAsync(path, rows, TestContext.Current.CancellationToken);
        AssertImported(await ImportFileAsync(tenant, "Tickets.Ticket", "tickets.csv", path), "tickets.csv");

        // Act
        await File.WriteAllLinesAsync(path, [.. rows, "1003,Screen flickers,Service Desk"], TestContext.Current.CancellationToken);
        AssertImported(await ImportFileAsync(tenant, "Tickets.Ticket", "tickets.csv", path), "tickets.csv");
        await File.WriteAllLinesAsync(path, [rows[0], "1001,Replace the toner,Service Desk"], TestContext.Current.CancellationToken);
        AssertImported(await ImportFileAsync(tenant, "Tickets.Ticket", "other-tickets.csv", path), "other-tickets.csv");
        File.Delete(path);

        // Assert
        var subjects = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<ISession>()
            .Query<ContentItem, ContentItemIndex>(index => index.Latest)
            .ListAsync())
            .Where(item => item.Has<TicketPart>())
            .Select(item => item.DisplayText)
            .Order(StringComparer.Ordinal)
            .ToList());

        Assert.Equal(["Mail is slow", "Replace the toner", "Screen flickers", "VPN drops"], subjects);
    }

    [Fact]
    public async Task RowsThatNameUnknownRecords_FailWithTheirReason()
    {
        // Arrange: one good ticket, one for an account that doesn't exist and one for a desk that doesn't.
        var tenant = await _host.CreateTenantAsync();
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("n") + ".csv");

        await File.WriteAllLinesAsync(path,
        [
            "ExternalId,Subject,Desk,Account",
            "1,Mail is slow,Service Desk,",
            "2,VPN drops,Service Desk,Nobody Ltd.",
            "3,Screen flickers,Front Office,",
        ], TestContext.Current.CancellationToken);

        // Act
        var entry = await ImportFileAsync(tenant, "Tickets.Ticket", "tickets.csv", path);
        File.Delete(path);

        // Assert
        var stats = entry.TryGet<ImportFileProcessStatsPart>(out var part) ? part : null;

        Assert.Equal(ContentTransferEntryStatus.CompletedWithErrors, entry.Status);
        Assert.Equal(1, stats.ImportedCount);
        Assert.Equal(2, stats.Errors.Count);
        Assert.Contains(stats.ErrorMessages.Values, message => message.Contains("Nobody Ltd.", StringComparison.Ordinal));
        Assert.Contains(stats.ErrorMessages.Values, message => message.Contains("Front Office", StringComparison.Ordinal));
    }

    // The templates in the order a migration loads them, with the import target each is for.
    private static readonly (string File, string Target)[] Templates =
    [
        ("accounts.csv", AccountsConstants.ContentTypes.Account),
        ("contacts.csv", "Contact"),
        ("assets.csv", "Assets.Asset"),
        ("agreements.csv", "Agreements.Agreement"),
        ("open-tickets.csv", "Tickets.Ticket"),
        ("rate-cards.csv", "Rates.RateCard"),
    ];

    private static void AssertImported(ContentTransferEntry entry, string file)
    {
        var stats = entry.TryGet<ImportFileProcessStatsPart>(out var part) ? part : null;
        var errors = stats?.ErrorMessages?.Select(error => $"row {error.Key}: {error.Value}") ?? [];

        Assert.True(entry.Status == ContentTransferEntryStatus.Completed, $"{file} ended {entry.Status}: {entry.Error} {string.Join("; ", errors)}");
        Assert.True(stats?.ImportedCount > 0, $"{file} imported no row.");
    }

    private async Task AssertTemplateColumnsAsync(TestTenant tenant, string file, string targetName)
    {
        var header = File.ReadLines(TemplatePath(file)).First().Split(',');

        await _host.InTenantAsync(tenant, async services =>
        {
            var target = await services.GetRequiredService<IContentTransferImportTargetResolver>().FindAsync(targetName);

            Assert.True(target is not null, $"No import target {targetName}.");

            var columns = await target.GetColumnsAsync(TestContext.Current.CancellationToken);
            var known = columns.SelectMany(column => (column.AdditionalNames ?? []).Prepend(column.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var unknown = header.Where(name => !known.Contains(name)).ToList();

            Assert.True(unknown.Count == 0, $"{file} has columns {targetName} doesn't read: {string.Join(", ", unknown)}. It reads: {string.Join(", ", columns.Select(column => column.Name))}.");
        });
    }

    // Uploads a template as the Bulk Import page does and runs the import to its end.
    private Task<ContentTransferEntry> ImportAsync(TestTenant tenant, string targetName, string file)
        => ImportFileAsync(tenant, targetName, file, TemplatePath(file));

    private async Task<ContentTransferEntry> ImportFileAsync(TestTenant tenant, string targetName, string file, string path)
    {
        var entryId = await _host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var admin = await users.FindByNameAsync(TestSiteLogin.UserName);
            var target = await services.GetRequiredService<IContentTransferImportTargetResolver>().FindAsync(targetName);
            await using var stream = File.OpenRead(path);
            var storedName = await services.GetRequiredService<IContentTransferFileStore>().CreateFileFromStreamAsync(Guid.NewGuid().ToString("n") + ".csv", stream, false);
            var entry = new ContentTransferEntry
            {
                EntryId = Guid.NewGuid().ToString("n")[..26],
                ContentType = targetName,
                UploadedFileName = file,
                Owner = await users.GetUserIdAsync(admin),
                Author = admin.UserName,
                StoredFileName = storedName,
                Status = ContentTransferEntryStatus.Pending,
                Direction = ContentTransferDirection.Import,
                CreatedUtc = DateTime.UtcNow,
            };

            new ImportContent
            {
                ContentTypeId = targetName,
                ContentTypeName = targetName,
                IsContentType = target.IsContentType,
            }.CopyPropertiesTo(entry);

            entry.Put(new ImportContentOptionsPart { PublishImportedContent = true, RowContentTypes = target.IsContentType ? [targetName] : [] });

            var session = services.GetRequiredService<ISession>();
            await session.SaveAsync(entry, false, collection: null);
            await session.SaveChangesAsync();

            return entry.EntryId;
        });

        await _host.InTenantAsync(tenant, services =>
        {
            var method = typeof(ImportFilesBackgroundTask).GetMethod("ProcessEntriesAsync", BindingFlags.NonPublic | BindingFlags.Static, [typeof(IServiceProvider), typeof(string), typeof(CancellationToken)]);

            return (Task)method.Invoke(null, [services, entryId, CancellationToken.None]);
        });

        return await _host.InTenantAsync(tenant, services => services.GetRequiredService<ISession>()
            .Query<ContentTransferEntry, ContentTransferEntryIndex>(index => index.EntryId == entryId)
            .FirstOrDefaultAsync());
    }

    private static async Task RunRecipeAsync(IServiceProvider services, string name)
    {
        var recipes = new List<global::OrchardCore.Recipes.Models.RecipeDescriptor>();

        foreach (var harvester in services.GetServices<IRecipeHarvester>())
        {
            recipes.AddRange(await harvester.HarvestRecipesAsync());
        }

        var recipe = recipes.FirstOrDefault(candidate => candidate.Name == name) ?? throw new InvalidOperationException($"No recipe '{name}'.");

        await services.GetRequiredService<IRecipeExecutor>().ExecuteAsync(Guid.NewGuid().ToString("n"), recipe, new Dictionary<string, object>(), CancellationToken.None);
    }

    internal static string TemplatePath(string file)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CrestApps.OrchardCore.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);

        return Path.Combine(directory.FullName, "src", "Modules", "CrestApps.OrchardCore.ProfessionalServices", "wwwroot", "migration", file);
    }
}
