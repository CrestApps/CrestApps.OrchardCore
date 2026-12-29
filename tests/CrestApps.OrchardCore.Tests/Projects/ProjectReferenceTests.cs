using System.Security.Claims;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Projects.Agreements;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Doubles;
using Moq;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// The records a project points at: a person names only an account and an agreement they may view, and the agreement is
/// one of the project's account whoever saves the project.
/// </summary>
public sealed class ProjectReferenceTests
{
    private readonly ClaimsPrincipal _user = ProjectsKit.User("pm");

    [Theory]
    [InlineData(null, "account-seen", true)]
    [InlineData(null, "account-hidden", false)]
    [InlineData(null, "missing", false)]
    [InlineData(null, "page-seen", false)]
    [InlineData("account-seen", "account-hidden", false)]
    [InlineData("account-hidden", "account-hidden", true)]
    [InlineData("account-hidden", null, true)]
    public async Task Account_OnlyOneTheUserMayView(string current, string given, bool allowed)
    {
        // Act
        var error = await Check().CheckAccountAsync(_user, current, given, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(allowed, error is null);
    }

    [Theory]
    [InlineData(null, "agreement-seen", true)]
    [InlineData(null, "agreement-hidden", false)]
    [InlineData("agreement-seen", "agreement-hidden", false)]
    [InlineData("agreement-hidden", "agreement-hidden", true)]
    [InlineData("agreement-hidden", null, true)]
    public async Task Agreement_OnlyOneTheUserMayView(string current, string given, bool allowed)
    {
        // Act
        var error = await Check().CheckAgreementAsync(_user, current, given, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(allowed, error is null);
    }

    [Fact]
    public async Task Agreement_CantBeNamedWhileNothingProvidesAgreements()
    {
        // Act
        var error = await Check(agreements: false).CheckAgreementAsync(_user, null, "agreement-seen", TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(error);
    }

    [Fact]
    public async Task Refusal_IsTheSameForAHiddenAndAMissingRecord()
    {
        // Act
        var hidden = await Check().CheckAccountAsync(_user, null, "account-hidden", TestContext.Current.CancellationToken);
        var missing = await Check().CheckAccountAsync(_user, null, "missing", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(missing, hidden);
    }

    [Theory]
    [InlineData("account-1", "agreement-1", true)]
    [InlineData("account-2", "agreement-1", false)]
    [InlineData(null, "agreement-1", false)]
    [InlineData("account-1", null, true)]
    [InlineData("account-1", "removed", true)]
    public async Task Project_IsChargedToAnAgreementOfItsAccount(string accountId, string agreementId, bool valid)
    {
        // Arrange
        var agreements = new Mock<IAgreementManager>();
        agreements.Setup(manager => manager.FindByIdAsync("agreement-1", It.IsAny<CancellationToken>())).ReturnsAsync(new Agreement { ItemId = "agreement-1", AccountId = "account-1" });
        var context = new ValidatingContext<Project>(new Project { AccountId = accountId, AgreementId = agreementId });

        // Act
        await new ProjectAgreementHandler(agreements.Object, RecipeRoundTrip.Localizer<ProjectAgreementHandler>()).ValidatingAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(valid, context.Result.Succeeded);
        Assert.All(context.Result.Errors, error => Assert.Equal([nameof(Project.AgreementId)], error.MemberNames));
    }

    private static ProjectReferenceCheck Check(bool agreements = true)
    {
        var records = new Mock<IRecordDirectory>();
        var content = new Mock<IContentManager>();
        var types = new Mock<IAccountContentTypeProvider>();

        records.Setup(directory => directory.GetSource(RecordKinds.ContentItem)).Returns(Source("account-seen", "page-seen"));
        records.Setup(directory => directory.GetSource(AgreementsConstants.RecordKind)).Returns(agreements ? Source("agreement-seen") : null);
        content.Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((string id, VersionOptions _) => id == "missing" ? null : new ContentItem { ContentItemId = id, ContentType = id.StartsWith("page", StringComparison.Ordinal) ? "Page" : "Account" });
        types.Setup(provider => provider.IsAccountTypeAsync("Account")).ReturnsAsync(true);

        return new ProjectReferenceCheck(records.Object, content.Object, types.Object, RecipeRoundTrip.Localizer<ProjectReferenceCheck>());
    }

    private static IRecordSource Source(params string[] visible)
    {
        var source = new Mock<IRecordSource>();

        source.Setup(value => value.CanViewAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClaimsPrincipal _, string id, CancellationToken _) => visible.Contains(id));

        return source.Object;
    }
}
