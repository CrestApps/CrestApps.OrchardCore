using CrestApps.OrchardCore.Omnichannel.Managements;
using CrestApps.OrchardCore.Omnichannel.Managements.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.Managements.Migrations;

/// <summary>
/// Orchard Core runs a feature's migrations in the order they were registered, on one session. The address migration
/// saves the address list, whose type name is one character longer than the data layer's column, and the next
/// migration that runs a query sends it to the database. On SQL Server and PostgreSQL that failed on a new site, and
/// the failure rolled back every migration of the activation, so the column has to be widened first.
/// </summary>
public sealed class DocumentTypeColumnMigrationOrderTests
{
    [Fact]
    public void TheDocumentTypeColumn_IsWidenedBeforeAnyOtherMigrationOfTheFeatureRuns()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        new OmnichannelActivitiesStartup(Mock.Of<IStringLocalizer<OmnichannelActivitiesStartup>>()).ConfigureServices(services);

        // Assert
        var migrations = services
            .Where(descriptor => descriptor.ServiceType == typeof(IDataMigration))
            .Select(descriptor => descriptor.ImplementationType)
            .ToArray();

        Assert.Contains(typeof(OmnichannelAddressMigrations), migrations);
        Assert.Equal(typeof(DocumentTypeColumnMigrations), migrations[0]);
    }
}
