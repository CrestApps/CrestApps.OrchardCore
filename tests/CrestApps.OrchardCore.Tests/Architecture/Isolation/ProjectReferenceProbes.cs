using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Architecture.Isolation;

/// <summary>
/// The agreements a person may charge a project to (the project's editor and <c>api/projects/v1</c>): naming one by its id
/// is a way in, since the project then shows its number and name and its work counts against it.
/// </summary>
internal sealed class ProjectAgreementReferenceProbe : IIsolationProbe
{
    public string Name => "Projects: agreement a project names";

    public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
    {
        var records = new Mock<IRecordDirectory>();
        var source = new AgreementRecordSource(
            services.GetRequiredService<ISession>(),
            new AgreementStore(services.GetRequiredService<ISession>()),
            IsolationProbes.AgreementAccess(services),
            Options.Create(new AdminOptions()));

        records.Setup(directory => directory.GetSource(AgreementsConstants.RecordKind)).Returns(source);

        var check = new ProjectReferenceCheck(records.Object, Mock.Of<IContentManager>(), Mock.Of<IAccountContentTypeProvider>(), RecipeRoundTrip.Localizer<ProjectReferenceCheck>());
        var allowed = new List<string>();

        foreach (var id in new[] { "agreement-a1", "agreement-a2", "agreement-b1", "agreement-b2" })
        {
            if (await check.CheckAgreementAsync(user.Principal, current: null, id, TestContext.Current.CancellationToken) is null)
            {
                allowed.Add(id);
            }
        }

        return allowed;
    }
}
