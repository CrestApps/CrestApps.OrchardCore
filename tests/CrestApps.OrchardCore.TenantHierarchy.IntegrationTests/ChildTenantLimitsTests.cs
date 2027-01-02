using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.SiteLimits;
using CrestApps.OrchardCore.SiteLimits.Services;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;
using OrchardCore.Title.Models;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.TenantHierarchy.IntegrationTests;

/// <summary>
/// The limit of staff accounts in a real child tenant, and what its parent sees of it.
/// </summary>
[Collection(TenantHierarchyCollection.Name)]
public sealed class ChildTenantLimitsTests : IAsyncDisposable
{
    private const string Editor = "Editor";

    private readonly TenantHierarchyFixture _fixture;
    private readonly List<string> _childEntryIds = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildTenantLimitsTests"/> class.
    /// </summary>
    /// <param name="fixture">The shared hierarchy.</param>
    public ChildTenantLimitsTests(TenantHierarchyFixture fixture)
    {
        _fixture = fixture;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// Removes the children a test made: the firm is shared and may have only a few.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        foreach (var entryId in _childEntryIds)
        {
            await InFirmAsync(async services =>
            {
                var manager = services.GetRequiredService<ChildTenantManager>();
                await manager.SuspendAsync(entryId);

                return await manager.RemoveAsync(entryId);
            });
        }
    }

    [Fact]
    public async Task StaffAccounts_StopAtTheLimit_AndOtherAccountsDoNot()
    {
        // Arrange: the plan has one more staff account than the site has now.
        var child = await CreateChildAsync("Limited", "limited");
        await SetLimitAsync(child.EntryId, 1000);
        var used = await CountStaffAsync(child.TenantName);
        await SetLimitAsync(child.EntryId, used + 1);

        // Act
        var second = await CreateAsync(child.TenantName, "second", Editor);
        var third = await CreateAsync(child.TenantName, "third", Editor);
        var member = await CreateAsync(child.TenantName, "member");
        var promoted = await ChangeAsync(child.TenantName, "member", user => user.RoleNames.Add(Editor));
        var saved = await ChangeAsync(child.TenantName, "second", user => user.Email = "second-new@example.com");
        var usage = await InFirmAsync(services => services.GetRequiredService<ITenantHierarchyBroker>().GetChildUsageAsync(child.EntryId, [new(SiteLimitKinds.Staff, 1200)], Token));
        await InFirmAsync(services => services.GetRequiredService<ChildTenantManager>().RaiseLimitAsync(
            child.EntryId,
            new ChildTenantLimitException { Kind = SiteLimitKinds.Staff, Limit = used + 2, EndsOn = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7), Reason = "Campaign" },
            DateOnly.FromDateTime(DateTime.UtcNow)));
        var afterwards = await ChangeAsync(child.TenantName, "member", user => user.RoleNames.Add(Editor));

        // Assert
        Assert.True(second.Succeeded, string.Join(' ', second.Errors.Select(error => error.Description)));
        Assert.Contains(third.Errors, error => error.Code == "StaffLimitReached");
        Assert.True(member.Succeeded);
        Assert.Contains(promoted.Errors, error => error.Code == "StaffLimitReached");
        Assert.True(saved.Succeeded, string.Join(' ', saved.Errors.Select(error => error.Description)));
        var staff = Assert.Single(usage, item => item.Kind == SiteLimitKinds.Staff);
        Assert.Equal(((used + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), (long)used + 1, "1,200"), (staff.Used, staff.Amount, staff.Texts[1200]));
        Assert.True(afterwards.Succeeded, string.Join(' ', afterwards.Errors.Select(error => error.Description)));
    }

    [Fact]
    public async Task ASite_CanNotTurnItsLimitsOff()
    {
        // Arrange
        var child = await CreateChildAsync("Fixed", "fixed");
        await SetLimitAsync(child.EntryId, 5);

        // Act
        await _fixture.Host.InTenantAsync(child.TenantName, async services =>
        {
            var features = services.GetRequiredService<IShellFeaturesManager>();
            await features.DisableFeaturesAsync((await features.GetEnabledFeaturesAsync()).Where(feature => feature.Id == SiteLimitsConstants.Feature), force: true);
        });

        // Assert
        Assert.True(await _fixture.Host.InTenantAsync(child.TenantName, services => Task.FromResult(services.GetService<ISiteLimitService>() is not null)));
    }

    [Fact]
    public async Task ATrainingSite_StopsAtItsCoursesAndLearners_AndKeepsWhoIsIn()
    {
        // Arrange
        var child = await CreateChildAsync("Training", "training");
        await _fixture.Host.InTenantAsync(child.TenantName, async services =>
        {
            var features = services.GetRequiredService<IShellFeaturesManager>();
            await features.EnableFeaturesAsync((await features.GetAvailableFeaturesAsync()).Where(feature => feature.Id == LearningConstants.Features.Learning), force: true);
        });
        await CreateAsync(child.TenantName, "ana");
        await CreateAsync(child.TenantName, "ben");
        await SetLimitsAsync(child.EntryId, new Dictionary<string, long> { [LearningLimitKinds.PublishedCourses] = 1, [LearningLimitKinds.Learners] = 1 });

        // Act
        var first = await PublishCourseAsync(child.TenantName, "Safety");
        var second = await PublishCourseAsync(child.TenantName, "First aid");
        var ana = await EnrollAsync(child.TenantName, first.Id, "ana");
        await LearnAsync(child.TenantName, "ana");
        var ben = await EnrollAsync(child.TenantName, first.Id, "ben");

        // Assert
        Assert.True(first.Published);
        Assert.False(second.Published);
        Assert.True(ana.Succeeded, ana.ErrorCode);
        Assert.Equal(EnrollmentErrors.Refused, ben.ErrorCode);
        Assert.DoesNotContain("plan", ben.Refusal.LearnerMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ATrainingSite_CanTurnOnTheMoveFromMoodle()
    {
        // Arrange
        var child = await CreateChildAsync("Mover", "mover");

        // Act
        await _fixture.Host.InTenantAsync(child.TenantName, async services =>
        {
            var features = services.GetRequiredService<IShellFeaturesManager>();
            await features.EnableFeaturesAsync((await features.GetAvailableFeaturesAsync()).Where(feature => feature.Id == MoodleConstants.MoveFeature), force: true);
        });

        // Assert
        Assert.Contains(
            MoodleConstants.MoveFeature,
            await _fixture.Host.InTenantAsync(child.TenantName, async services => (await services.GetRequiredService<IShellFeaturesManager>().GetEnabledFeaturesAsync()).Select(feature => feature.Id).ToArray()));
    }

    private async Task<ChildTenantEntry> CreateChildAsync(string displayName, string slug)
    {
        var child = await _fixture.CreateChildAsync(TenantHierarchyFixture.FirmA, displayName, slug + Guid.NewGuid().ToString("N")[..8]);
        _childEntryIds.Add(child.EntryId);

        return child;
    }

    private Task<T> InFirmAsync<T>(Func<IServiceProvider, Task<T>> work)
        => _fixture.Host.InTenantAsync(TenantHierarchyFixture.FirmA, work);

    private Task SetLimitAsync(string entryId, long staff)
        => SetLimitsAsync(entryId, new Dictionary<string, long> { [SiteLimitKinds.Staff] = staff });

    private async Task SetLimitsAsync(string entryId, Dictionary<string, long> limits)
    {
        var result = await InFirmAsync(services => services.GetRequiredService<ChildTenantManager>().SetLimitsAsync(entryId, limits));

        Assert.True(result.Succeeded, result.Error);
    }

    private Task<long> CountStaffAsync(string tenantName)
        => _fixture.Host.InTenantAsync(tenantName, async services => (await services.GetRequiredService<ISiteLimitService>().GetAsync(SiteLimitKinds.Staff, Token)).Used.Value);

    private Task<IdentityResult> CreateAsync(string tenantName, string name, params string[] roles)
        => _fixture.Host.InTenantAsync(tenantName, services => services.GetRequiredService<UserManager<IUser>>().CreateAsync(
            new User { UserName = name, Email = $"{name}@example.com", IsEnabled = true, EmailConfirmed = true, RoleNames = [.. roles] },
            _fixture.Password));

    private Task<IdentityResult> ChangeAsync(string tenantName, string name, Action<User> change)
        => _fixture.Host.InTenantAsync(tenantName, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var user = (User)await users.FindByNameAsync(name);

            change(user);

            return await users.UpdateAsync(user);
        });

    private Task<(string Id, bool Published)> PublishCourseAsync(string tenantName, string title)
        => _fixture.Host.InTenantAsync(tenantName, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var course = await contentManager.NewAsync(LearningConstants.ContentTypes.Course);
            course.DisplayText = title;
            course.Alter<TitlePart>(part => part.Title = title);
            await contentManager.CreateAsync(course, VersionOptions.Draft);
            await contentManager.PublishAsync(course);

            return (course.ContentItemId, course.Published);
        });

    private Task<EnrollmentResult> EnrollAsync(string tenantName, string courseId, string userName)
        => _fixture.Host.InTenantAsync(tenantName, async services => await services.GetRequiredService<IEnrollmentService>().EnrollAsync(new EnrollmentRequest
        {
            UserId = await GetUserIdAsync(services, userName),
            CourseId = courseId,
            Source = LearningConstants.EnrollmentSources.Manual,
            SourceId = "test",
        }));

    private Task LearnAsync(string tenantName, string userName)
        => _fixture.Host.InTenantAsync(tenantName, async services =>
        {
            var enrollments = services.GetRequiredService<IEnrollmentStore>();
            var userId = await GetUserIdAsync(services, userName);
            var enrollment = Assert.Single(await enrollments.ListByUserAsync(userId));
            enrollment.LastActivityUtc = DateTime.UtcNow;
            await services.GetRequiredService<ISession>().SaveAsync(enrollment, collection: LearningConstants.CollectionName);
        });

    private static async Task<string> GetUserIdAsync(IServiceProvider services, string userName)
        => ((User)await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(userName)).UserId;
}
