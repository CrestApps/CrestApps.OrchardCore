using CrestApps.OrchardCore.Customers.PersonalData;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// The professional services records that hold a person's details take part in personal data requests: estimates (the bill-to, the name
/// signed with and the address hash), time approvals and projects (the change orders a customer decided).
/// </summary>
public sealed class ProfessionalServicesPersonalDataContributorTests
{
    public static TheoryData<string, Type, Type> Registrations => new()
    {
        { "EstimatePersonalDataContributor", typeof(global::CrestApps.OrchardCore.Invoicing.Estimates.EstimatesStartup), typeof(ICommercePersonalDataContributor) },
        { "TimeApprovalPersonalDataContributor", typeof(global::CrestApps.OrchardCore.TimeTracker.Approvals.Startup), typeof(IPersonalDataContributor) },
        { "ProjectPersonalDataContributor", typeof(global::CrestApps.OrchardCore.Projects.Startup), typeof(IPersonalDataContributor) },
    };

    [Theory]
    [MemberData(nameof(Registrations))]
    public void FeatureRegistersItsPersonalDataContributor(string contributor, Type startupType, Type contract)
    {
        // Arrange
        var services = new ServiceCollection();
        var startup = (IStartup)Activator.CreateInstance(startupType);

        // Act
        startup.ConfigureServices(services);

        // Assert
        Assert.Contains(services, descriptor => descriptor.ServiceType == contract && descriptor.ImplementationType?.Name == contributor);
    }

    [Fact]
    public async Task Projects_ExportTheChangeOrdersACustomerDecided_AndErasureRemovesTheirName()
    {
        // Arrange: Casey decided a change order in the portal; a staff member decided another.
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync();
        var theirs = await DecideAsync(kit, project.ItemId, "Casey Customer", "Casey Customer agrees.");
        var staff = await DecideAsync(kit, project.ItemId, "Sam Sponsor", "Fine by me.");
        var subject = new PersonalDataSubject(userId: "casey-id");
        subject.AddName("Casey Customer");
        var export = new PersonalDataExport();
        var result = new PersonalDataAnonymizeResult();

        // Act
        await kit.RunAsync(async services =>
        {
            await Contributor(services).ExportAsync(new PersonalDataExportContext(subject, export), TestContext.Current.CancellationToken);

            return true;
        });
        await kit.RunAsync(async services =>
        {
            await Contributor(services).AnonymizeAsync(new PersonalDataAnonymizeContext(subject, "[removed]", result), TestContext.Current.CancellationToken);

            return true;
        });

        // Assert
        var record = Assert.Single(export.Records, record => record.Kind == ProjectPersonalDataContributor.ChangeOrderDecisionKind);
        Assert.Equal(theirs, record.Id);
        Assert.Equal(1, result.Records[ProjectPersonalDataContributor.ChangeOrderDecisionKind]);

        var stored = await kit.RunAsync(services => services.GetRequiredService<ChangeOrderStore>().ListByProjectAsync(project.ItemId, TestContext.Current.CancellationToken));
        var anonymized = Assert.Single(stored, changeOrder => changeOrder.ItemId == theirs);
        Assert.Equal("[removed]", anonymized.DecidedBy);
        Assert.DoesNotContain("Casey", anonymized.DecisionNote, StringComparison.Ordinal);
        Assert.Equal("Sam Sponsor", Assert.Single(stored, changeOrder => changeOrder.ItemId == staff).DecidedBy);
    }

    private static ProjectPersonalDataContributor Contributor(IServiceProvider services)
        => ActivatorUtilities.CreateInstance<ProjectPersonalDataContributor>(services);

    private static async Task<string> DecideAsync(ProjectsKit kit, string projectId, string decidedBy, string note)
    {
        var created = await kit.RunAsync(async services =>
        {
            var changeOrder = await services.GetRequiredService<CrestApps.Core.Services.ICatalogManager<ChangeOrder>>().NewAsync();

            changeOrder.ProjectId = projectId;
            changeOrder.Title = "More rooms";
            changeOrder.Category = ProjectCostCategory.Labor;
            changeOrder.EffortDeltaMinutes = 60;
            changeOrder.AmountDelta = 90;

            return await services.GetRequiredService<IChangeOrderService>().CreateAsync(changeOrder, TestContext.Current.CancellationToken);
        });

        await kit.RunAsync(services => services.GetRequiredService<IChangeOrderService>().SubmitAsync(created.Value.ItemId, null, TestContext.Current.CancellationToken));
        var approved = await kit.RunAsync(services => services.GetRequiredService<IChangeOrderService>().ApproveAsync(created.Value.ItemId, null, decidedBy, note, TestContext.Current.CancellationToken));

        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));

        return created.Value.ItemId;
    }
}
