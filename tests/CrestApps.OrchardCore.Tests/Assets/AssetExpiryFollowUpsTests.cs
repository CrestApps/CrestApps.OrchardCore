using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.FollowUps;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Tests.Assets;

/// <summary>
/// The follow-ups of warranties and software licenses: scheduled when a last day is set or changed, whoever saves the
/// record, canceled when the day is cleared or the record is no longer in use, and one notice for each person who manages
/// assets when a step goes out.
/// </summary>
public sealed class AssetExpiryFollowUpsTests
{
    private static readonly DateOnly _today = DateOnly.FromDateTime(CalendarTestHarness.Now);

    private readonly RecordingFollowUpService _followUps = new();
    private readonly RecordingFollowUpNoticeSender _notices = new();
    private readonly RecordingObserver _observer = new();

    [Fact]
    public async Task WarrantySet_SchedulesFollowUp()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AssetCmdbHarness.AddTypeAsync(harness);
        var end = new DateOnly(2027, 6, 30);

        // Act
        var asset = await AddAssetAsync(harness, type, end);
        await AssetCmdbHarness.AddAssetAsync(harness, type, "Switch");

        // Assert: counted from midnight in the site's time zone (New York) 90 days before the last day.
        var followUp = Assert.Single(_followUps.FollowUps);
        Assert.Equal(AssetsConstants.FollowUpKinds.WarrantyEnding, followUp.Kind);
        Assert.Equal(new RecordRef(AssetsConstants.RecordKind, asset.ItemId), followUp.Subject);
        Assert.Equal(new DateTime(2027, 4, 1, 4, 0, 0, DateTimeKind.Utc), followUp.AnchorUtc);
        Assert.Equal("2027-06-30", followUp.Data[AssetExpiryScheduler.EndDateKey]);
        Assert.Equal(30, AssetExpiryScheduler.CountedFromDays - AssetExpiryScheduler.DefaultOffsets.Single().TotalDays);
    }

    [Fact]
    public async Task WarrantyChanged_SchedulesAgain_UnrelatedSaveDoesNot()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AssetCmdbHarness.AddTypeAsync(harness);
        var asset = await AddAssetAsync(harness, type, _today.AddDays(200));

        // Act
        await UpdateAssetAsync(harness, asset.ItemId, stored => stored.Name = "Core firewall");
        var afterRename = _followUps.FollowUps.Count;
        await UpdateAssetAsync(harness, asset.ItemId, stored => stored.Warranty.EndDate = _today.AddDays(400));

        // Assert
        Assert.Equal(1, afterRename);
        Assert.Equal(2, _followUps.FollowUps.Count);
        Assert.Equal(FollowUpState.Canceled, _followUps.FollowUps[0].State);
        Assert.True(AssetExpiryScheduler.IsAbout(Assert.Single(_followUps.Open), _today.AddDays(400)));
    }

    [Fact]
    public async Task WarrantyTold_IsNotToldAgainByAnotherSave()
    {
        // Arrange: the step went out, then the asset is saved with another name.
        await using var harness = await CreateAsync();
        var type = await AssetCmdbHarness.AddTypeAsync(harness);
        var asset = await AddAssetAsync(harness, type, _today.AddDays(10));
        _followUps.FollowUps[0].State = FollowUpState.Completed;

        // Act
        await UpdateAssetAsync(harness, asset.ItemId, stored => stored.Name = "Core firewall");
        await RunStepAsync<AssetWarrantyFollowUpsStep>(harness);

        // Assert
        Assert.Single(_followUps.FollowUps);
    }

    [Theory]
    [InlineData("clear")]
    [InlineData("past")]
    [InlineData("retire")]
    [InlineData("dispose")]
    [InlineData("delete")]
    public async Task WarrantyNoLongerNeeded_CancelsFollowUp(string change)
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AssetCmdbHarness.AddTypeAsync(harness);
        var asset = await AddAssetAsync(harness, type, _today.AddDays(200));

        // Act
        if (change == "delete")
        {
            await harness.RunAsync(async services =>
            {
                var manager = services.GetRequiredService<AssetManager>();

                await manager.DeleteAsync(await manager.FindByIdAsync(asset.ItemId));
            });
        }
        else
        {
            await UpdateAssetAsync(harness, asset.ItemId, stored =>
            {
                switch (change)
                {
                    case "clear":
                        stored.Warranty = null;
                        break;
                    case "past":
                        stored.Warranty.EndDate = _today.AddDays(-1);
                        break;
                    case "retire":
                        stored.Status = AssetStatus.Retired;
                        break;
                    default:
                        stored.LifecycleState = AssetLifecycleState.Disposed;
                        break;
                }
            });
        }

        // Assert
        Assert.Equal(FollowUpState.Canceled, Assert.Single(_followUps.FollowUps).State);
    }

    [Fact]
    public async Task WarrantyInThePast_SchedulesNothing()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AssetCmdbHarness.AddTypeAsync(harness);

        // Act
        await AddAssetAsync(harness, type, _today.AddDays(-1));

        // Assert
        Assert.Empty(_followUps.FollowUps);
    }

    [Fact]
    public async Task License_FollowsItsExpiryDate()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var license = await AddLicenseAsync(harness, _today.AddDays(100));

        // Act
        await UpdateLicenseAsync(harness, license.ItemId, stored => stored.Notes = "Renewal asked.");
        var afterNotes = _followUps.FollowUps.Count;
        await UpdateLicenseAsync(harness, license.ItemId, stored => stored.ExpiresOn = _today.AddDays(465));
        var renewed = Assert.Single(_followUps.Open);
        await UpdateLicenseAsync(harness, license.ItemId, stored => stored.ExpiresOn = null);

        // Assert
        Assert.Equal(1, afterNotes);
        Assert.Equal(AssetsConstants.FollowUpKinds.SoftwareLicenseExpiring, renewed.Kind);
        Assert.Equal(new RecordRef(AssetsConstants.SoftwareLicenseRecordKind, license.ItemId), renewed.Subject);
        Assert.True(AssetExpiryScheduler.IsAbout(renewed, _today.AddDays(465)));
        Assert.Empty(_followUps.Open);
    }

    [Fact]
    public async Task RecordsFromBefore_GetTheirFollowUpsOnce()
    {
        // Arrange: records saved while Follow-ups was off.
        await using var harness = await CreateAsync(withTriggers: false);
        var type = await AssetCmdbHarness.AddTypeAsync(harness);
        var asset = await AddAssetAsync(harness, type, _today.AddDays(200));
        await AddAssetAsync(harness, type, _today.AddDays(-200));
        await AssetCmdbHarness.AddAssetAsync(harness, type, "Retired", stored =>
        {
            stored.Warranty = new AssetWarranty { EndDate = _today.AddDays(200) };
            stored.Status = AssetStatus.Retired;
        });
        var license = await AddLicenseAsync(harness, _today.AddDays(100));
        await AddLicenseAsync(harness, null);

        // Act
        var assetsDone = await RunStepAsync<AssetWarrantyFollowUpsStep>(harness);
        await RunStepAsync<AssetWarrantyFollowUpsStep>(harness);
        var licensesDone = await RunStepAsync<SoftwareLicenseFollowUpsStep>(harness);
        await RunStepAsync<SoftwareLicenseFollowUpsStep>(harness);

        // Assert
        Assert.True(assetsDone);
        Assert.True(licensesDone);
        Assert.Equal([asset.ItemId, license.ItemId], _followUps.FollowUps.Select(followUp => followUp.Subject.Id));
    }

    [Fact]
    public async Task Step_TellsEachPersonWhoManagesAssetsOnce()
    {
        // Arrange: the administrator also has the role that manages assets; one of its users is disabled.
        await using var harness = await CreateAsync();
        var type = await AssetCmdbHarness.AddTypeAsync(harness);
        await AddAssetAsync(harness, type, _today.AddDays(20));
        await AddLicenseAsync(harness, _today.AddDays(20));

        // Act
        var warranty = await SendAsync<AssetWarrantyFollowUpHandler>(harness, _followUps.FollowUps[0]);
        var license = await SendAsync<SoftwareLicenseFollowUpHandler>(harness, _followUps.FollowUps[1]);

        // Assert: the stored follow-up keeps no recipient.
        Assert.Equal(FollowUpStepOutcome.Sent, warranty.Outcome);
        Assert.Equal(FollowUpStepOutcome.Sent, license.Outcome);
        Assert.Equal(["admin-id", "keeper-id", "admin-id", "keeper-id"], _notices.Sent.Select(notice => notice.FollowUp.Recipient.Id));
        Assert.All(_followUps.FollowUps, followUp => Assert.Null(followUp.Recipient.Id));
        Assert.Equal(["Firewall", "Office suite"], _observer.Heard);
    }

    [Fact]
    public async Task Step_IsTriedAgain_OnlyWhenNobodyWasTold()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AssetCmdbHarness.AddTypeAsync(harness);
        await AddAssetAsync(harness, type, _today.AddDays(20));
        var followUp = _followUps.FollowUps[0];

        // Act
        _notices.Failing.UnionWith(["admin-id", "keeper-id"]);
        var nobody = await SendAsync<AssetWarrantyFollowUpHandler>(harness, followUp);
        var heardByThen = _observer.Heard.Count;
        _notices.Failing.Remove("keeper-id");
        var someone = await SendAsync<AssetWarrantyFollowUpHandler>(harness, followUp);

        // Assert: trying again after one was told would tell them twice.
        Assert.Equal(FollowUpStepOutcome.Retry, nobody.Outcome);
        Assert.Equal(0, heardByThen);
        Assert.Equal(FollowUpStepOutcome.Sent, someone.Outcome);
        Assert.Equal(["keeper-id"], _notices.Sent.Select(notice => notice.FollowUp.Recipient.Id));
    }

    [Theory]
    [InlineData("changed")]
    [InlineData("retired")]
    [InlineData("deleted")]
    public async Task Step_StopsWhenTheWarrantyIsAnother(string change)
    {
        // Arrange: the record changes without the follow-up hearing about it.
        await using var harness = await CreateAsync(withTriggers: false);
        var type = await AssetCmdbHarness.AddTypeAsync(harness);
        var asset = await AddAssetAsync(harness, type, _today.AddDays(20));
        await RunStepAsync<AssetWarrantyFollowUpsStep>(harness);

        if (change == "deleted")
        {
            await harness.RunAsync(async services =>
            {
                var manager = services.GetRequiredService<AssetManager>();

                await manager.DeleteAsync(await manager.FindByIdAsync(asset.ItemId));
            });
        }
        else
        {
            await UpdateAssetAsync(harness, asset.ItemId, stored =>
            {
                stored.Warranty.EndDate = change == "changed" ? _today.AddDays(385) : stored.Warranty.EndDate;
                stored.Status = change == "retired" ? AssetStatus.Retired : stored.Status;
            });
        }

        // Act
        var result = await SendAsync<AssetWarrantyFollowUpHandler>(harness, Assert.Single(_followUps.FollowUps));

        // Assert
        Assert.Equal(FollowUpStepOutcome.Stop, result.Outcome);
        Assert.Empty(_notices.Sent);
        Assert.Empty(_observer.Heard);
    }

    private Task<CalendarTestHarness> CreateAsync(bool withTriggers = true)
        => AssetCmdbHarness.CreateAsync(services =>
        {
            services.AddSingleton<IClock>(new ZonedTestClock(CalendarTestHarness.Now));
            services.AddSingleton<IFollowUpService>(_followUps);
            services.AddSingleton<IFollowUpNoticeSender>(_notices);
            services.AddSingleton<IAssetExpiryObserver>(_observer);
            services.AddAssetExpiryFollowUps();
            services.AddScoped<AssetWarrantyFollowUpHandler>();
            services.AddScoped<SoftwareLicenseFollowUpHandler>();
            services.AddScoped<AssetWarrantyFollowUpsStep>();
            services.AddScoped<SoftwareLicenseFollowUpsStep>();
            AddPeople(services);

            if (withTriggers)
            {
                services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Asset>, AssetWarrantyFollowUpTrigger>());
                services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<SoftwareLicense>, SoftwareLicenseFollowUpTrigger>());
            }
        });

    private static void AddPeople(IServiceCollection services)
    {
        var admin = new User { UserId = "admin-id", UserName = "admin", IsEnabled = true };
        var keeper = new User { UserId = "keeper-id", UserName = "keeper", IsEnabled = true };
        var gone = new User { UserId = "gone-id", UserName = "gone", IsEnabled = false };
        var userManager = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);

        userManager.Setup(manager => manager.GetUsersInRoleAsync("Administrator")).ReturnsAsync([admin]);
        userManager.Setup(manager => manager.GetUsersInRoleAsync("Asset keeper")).ReturnsAsync([keeper, admin, gone]);
        userManager.Setup(manager => manager.GetUserIdAsync(It.IsAny<IUser>())).ReturnsAsync((IUser user) => ((User)user).UserId);

        var roleService = new Mock<IRoleService>();

        roleService.Setup(service => service.GetRolesAsync()).ReturnsAsync(
        [
            new Role { RoleName = "Asset keeper", RoleClaims = [new RoleClaim { ClaimType = Permission.ClaimType, ClaimValue = AssetsPermissions.ManageAssets.Name }] },
        ]);
        services.AddSingleton(userManager.Object);
        services.AddSingleton(roleService.Object);
    }

    private static Task<Asset> AddAssetAsync(CalendarTestHarness harness, AssetType type, DateOnly warrantyEnd)
        => AssetCmdbHarness.AddAssetAsync(harness, type, "Firewall", asset => asset.Warranty = new AssetWarranty { EndDate = warrantyEnd });

    private static Task UpdateAssetAsync(CalendarTestHarness harness, string assetId, Action<Asset> change)
        => harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<AssetManager>();
            var stored = await manager.FindByIdAsync(assetId);

            change(stored);
            await manager.UpdateAsync(stored);
        });

    private static Task<SoftwareLicense> AddLicenseAsync(CalendarTestHarness harness, DateOnly? expiresOn)
        => harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<SoftwareLicenseManager>();
            var license = await manager.NewAsync();

            license.Product = "Office suite";
            license.Seats = 5;
            license.ExpiresOn = expiresOn;
            await manager.CreateAsync(license);

            return license;
        });

    private static Task UpdateLicenseAsync(CalendarTestHarness harness, string licenseId, Action<SoftwareLicense> change)
        => harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<SoftwareLicenseManager>();
            var stored = await manager.FindByIdAsync(licenseId);

            change(stored);
            await manager.UpdateAsync(stored);
        });

    private static Task<bool> RunStepAsync<TStep>(CalendarTestHarness harness)
        where TStep : IResumableStep
        => harness.RunAsync(services => services.GetRequiredService<TStep>().RunAsync(new ResumableStepContext(), TestContext.Current.CancellationToken));

    private static Task<FollowUpStepResult> SendAsync<THandler>(CalendarTestHarness harness, FollowUp followUp)
        where THandler : IFollowUpKindHandler
        => harness.RunAsync(services => services.GetRequiredService<THandler>().SendAsync(new FollowUpStepContext { FollowUp = followUp }, TestContext.Current.CancellationToken), commit: false);

    private sealed class RecordingObserver : IAssetExpiryObserver
    {
        public List<string> Heard { get; } = [];

        public Task WarrantyEndingAsync(Asset asset, CancellationToken cancellationToken = default)
        {
            Heard.Add(asset.Name);

            return Task.CompletedTask;
        }

        public Task LicenseExpiringAsync(SoftwareLicense license, CancellationToken cancellationToken = default)
        {
            Heard.Add(license.Product);

            return Task.CompletedTask;
        }
    }
}
