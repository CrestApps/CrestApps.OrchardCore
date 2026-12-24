using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Logging;
using Moq;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.Managements;

/// <summary>
/// The not-in-service numbers log never writes the value they were asked to mark, which reaches a person.
/// </summary>
public sealed class NotInServiceNumberServiceLogTests
{
    [Fact]
    public async Task MarkAsync_WhenTheValueIsNotAPhoneNumber_DoesNotLogTheValue()
    {
        // Arrange
        const string value = "jane.doe@example.com";

        var logger = new RecordingLogger<NotInServiceNumberService>();
        var service = new NotInServiceNumberService(
            Mock.Of<ISession>(),
            Mock.Of<IPhoneNumberService>(),
            Mock.Of<IClock>(),
            logger);

        // Act
        var record = await service.MarkAsync(
            new NotInServiceMark
            {
                PhoneNumber = value,
                Source = "Automated",
                ActivityId = "activity-1",
            },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(record);

        var entry = Assert.Single(logger.Entries);

        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.DoesNotContain(value, entry.Message, StringComparison.Ordinal);
        Assert.Contains("activity-1", entry.Message, StringComparison.Ordinal);
    }
}
