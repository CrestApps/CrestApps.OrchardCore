using CrestApps.OrchardCore.Checkout.Migrations;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Moq;
using OrchardCore.Documents;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// Builds the checkout's migrations on a test database, with the steps they ask for kept in a document of the test.
/// </summary>
internal static class CheckoutMigrationTestHelper
{
    public static CheckoutMigrations Create(ISchemaBuilder schemaBuilder, ResumableStepsDocument steps = null)
        => new(Steps(steps ?? new ResumableStepsDocument())) { SchemaBuilder = schemaBuilder };

    public static ResumableSteps Steps(ResumableStepsDocument document)
    {
        var documents = new Mock<IDocumentManager<ResumableStepsDocument>>();
        documents.Setup(manager => manager.GetOrCreateMutableAsync(It.IsAny<Func<Task<ResumableStepsDocument>>>())).ReturnsAsync(document);
        documents.Setup(manager => manager.GetOrCreateImmutableAsync(It.IsAny<Func<Task<ResumableStepsDocument>>>())).ReturnsAsync(document);

        return new ResumableSteps(documents.Object);
    }
}
