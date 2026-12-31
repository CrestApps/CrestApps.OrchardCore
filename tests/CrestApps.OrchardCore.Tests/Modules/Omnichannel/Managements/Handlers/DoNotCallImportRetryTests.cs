using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.DncRegistry;
using CrestApps.OrchardCore.DncRegistry.Models;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Handlers;
using CrestApps.OrchardCore.Omnichannel.Managements.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.Tests.Modules.ContentTransfer;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.Managements.Handlers;

/// <summary>
/// #1800: the do-not-call screening leaves what it decided about a row in the scope for the import handler, by the row. A
/// batch that failed ran again in another scope with rows the screening hadn't seen, so a number on the registry was
/// imported as one to call. This runs the real screening and the real handler in a whole import.
/// </summary>
public sealed class DoNotCallImportRetryTests
{
    private const string ListedNumber = "2502000003";

    /// <summary>
    /// A row of the same batch fails, or the database is too slow once, so the listed row is saved by the retry.
    /// </summary>
    /// <param name="failingRow">The row whose save fails, the third being the listed one.</param>
    /// <param name="timesOut">Whether it fails as a slow database does, for the whole batch, once.</param>
    [Theory]
    [InlineData("Row 04", false)]
    [InlineData("Row 04", true)]
    [InlineData("Row 03", true)]
    public async Task ANumberOnTheRegistry_IsStillMarkedDoNotCall_WhenItsBatchFailedOnce(string failingRow, bool timesOut)
    {
        // Arrange
        await using var harness = await ImportRunHarness.CreateAsync(
            [.. Enumerable.Range(1, 5).Select(number => $"Row {number:00},250200000{number}")],
            batchSize: 5,
            ConfigureServices,
            header: "Title,Cell Phone",
            configureEntry: entry => entry.Put(new OmnichannelContactImportOptionsPart
            {
                IgnoreDuplicateByPhoneNumber = false,
                IgnoreDoNotCallNumbers = true,
                MarkRegistryNumbersDoNotCall = true,
                SelectedCountryCode = "CA",
                SelectedRegistryKeys = ["local-dnc"],
            }));

        // Act: after a timeout the import pauses, and the host stops in the pause.
        if (timesOut)
        {
            harness.FailOnce(failingRow, new TimeoutException("The database is busy."));
            await harness.RunUntilAFailedRunAsync();
        }
        else
        {
            harness.FailAlways(failingRow);
        }

        await harness.RunAsync();

        // Assert
        var contacts = await harness.ItemsAsync();
        Assert.Equal(2, harness.Attempts("Row 03"));
        Assert.Equal(timesOut ? 5 : 4, contacts.Length);
        Assert.Equal(["Row 03"], contacts.Where(contact => contact.GetOrCreate<OmnichannelContactPart>().DoNotCall).Select(contact => contact.DisplayText));
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        var listed = PhoneNumber.FromE164("+1" + ListedNumber);
        var registry = new Mock<INationalDoNotCallRegistry>();
        registry.SetupGet(list => list.Key).Returns("local-dnc");
        registry.Setup(list => list.GetRegisteredNumbersAsync(It.IsAny<IEnumerable<PhoneNumber>>(), It.IsAny<NumberSearchContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<PhoneNumber> numbers, NumberSearchContext _, CancellationToken _) => [.. numbers.Where(number => number.Equals(listed))]);

        var contact = new ContentTypePartDefinition(
            OmnichannelConstants.ContentParts.OmnichannelContact,
            new ContentPartDefinition(OmnichannelConstants.ContentParts.OmnichannelContact),
            []);
        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(manager => manager.GetTypeDefinitionAsync(ImportRunHarness.ContentType))
            .ReturnsAsync(new ContentTypeDefinition(ImportRunHarness.ContentType, ImportRunHarness.ContentType, [contact], []));

        services
            .AddSingleton(definitions.Object)
            .AddSingleton(registry.Object)
            .AddSingleton(Mock.Of<ISiteService>(siteService => siteService.GetSiteSettingsAsync() == Task.FromResult<ISite>(new SiteSettings())))
            .AddSingleton(Mock.Of<IOmnichannelContactDuplicateLookupService>())
            .AddSingleton<IPhoneNumberService, DefaultPhoneNumberService>()
            .AddSingleton(TestContactMethods.Accessor)
            .AddScoped<ImportRowDoNotCallFlags>()
            .AddScoped<IContentImportRowFilter, OmnichannelContactImportRowFilter>()
            .AddScoped<OmnichannelContactPartContentImportHandler>()
            .AddScoped<ImportRunHarness.IRowMapped, ContactRow>();
    }

    private sealed class ContactRow : ImportRunHarness.IRowMapped
    {
        private readonly OmnichannelContactPartContentImportHandler _handler;

        public ContactRow(OmnichannelContactPartContentImportHandler handler)
        {
            _handler = handler;
        }

        public void Mapped(ContentImportContext context)
            => _handler.ImportAsync(new ContentPartImportMapContext
            {
                ContentItem = context.ContentItem,
                Entry = context.Entry,
                Columns = context.Columns,
                Row = context.Row,
            }).GetAwaiter().GetResult();
    }
}
