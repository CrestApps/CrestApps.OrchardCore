using System.Net;
using CrestApps.OrchardCore.Asterisk;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Hubs;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Indexes;
using OrchardCore.AuditTrail.Models;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Settings;
using OrchardCore.Users.AuditTrail.Models;
using YesSql;

namespace CrestApps.OrchardCore.ContactCenter.FeatureActivationTests;

/// <summary>
/// Orchard Core's Users Audit Trail beside the features that erase phone numbers and addresses from their logs, in every
/// combination, on real tenants.
/// </summary>
/// <remarks>
/// Users Audit Trail keys the tenant's redactors by type name, on its settings page and again each time it stores the
/// properties of a user. Each of the four features added redactors of its own to that list, so with any of them the page
/// answered 500 and the events of created and updated users were lost.
/// </remarks>
public sealed class UsersAuditTrailActivationTests : IClassFixture<UsersAuditTrailActivationTests.HostFixture>
{
    private const string SmsAutomation = "CrestApps.OrchardCore.Omnichannel.Sms";
    private const string PhoneNumber = "+17025550123";

    private static readonly string[] _loggingFeatures =
    [
        TelephonyConstants.Feature.Area,
        AsteriskConstants.Feature.Area,
        MessagingConstants.Feature.Workspace,
        SmsAutomation,
    ];

    private readonly OrchardTestHost _host;

    public UsersAuditTrailActivationTests(HostFixture fixture)
    {
        _host = fixture.Host;
    }

    /// <summary>
    /// Every combination of the four features. Asterisk brings Telephony along, so the combinations with Asterisk alone are
    /// those with both.
    /// </summary>
    public static TheoryData<string> Combinations
    {
        get
        {
            var data = new TheoryData<string>();

            for (var mask = 1; mask < 1 << _loggingFeatures.Length; mask++)
            {
                var features = _loggingFeatures.Where((_, index) => (mask & (1 << index)) != 0).ToList();

                if (!features.Contains(AsteriskConstants.Feature.Area) || features.Contains(TelephonyConstants.Feature.Area))
                {
                    data.Add(string.Join(' ', features));
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Combinations))]
    public async Task UsersAuditTrail_WithTheFeatures_OpensAndRecordsUsers_AndAddressesAreErased(string features)
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(OrchardTestHost.BlankRecipe, [OrchardCoreFeatureIds.UsersAuditTrail, .. features.Split(' ')]);

        await _host.InTenantAsync(tenant.Name, async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            site.Put(new AuditTrailUserEventSettings
            {
                UserSnapshotRedactors = new() { ["Email"] = nameof(NullRedactor) },
            });
            await siteService.UpdateSiteSettingsAsync(site);
        });

        // Act
        using var http = await _host.CreateClientAsync(tenant.BaseAddress, TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);
        using var page = await http.GetAsync("Admin/Users/AuditTrail/Index", TestContext.Current.CancellationToken);
        var userId = await _host.InTenantAsync(tenant.Name, services => OrchardTestHost.CreateUserAsync(services, "casey"));
        var created = await _host.InTenantAsync(tenant.Name, services => services.GetRequiredService<ISession>()
            .Query<AuditTrailEvent, AuditTrailEventIndex>(index => index.Name == "Created" && index.CorrelationId == userId, collection: AuditTrailEvent.Collection)
            .FirstOrDefaultAsync(TestContext.Current.CancellationToken));
        var logged = await _host.InTenantAsync(tenant.Name, services => Task.FromResult(services.GetRequiredKeyedService<IRedactorProvider>(LogDataClassifications.RedactorProviderKey)
            .GetRedactor(LogDataClassifications.AddressSet)
            .Redact(PhoneNumber)));
        var built = await _host.InTenantAsync(tenant.Name, services => Task.FromResult(BuildServicesThatEraseAddresses(services)));

        // Assert
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.NotNull(created);
        Assert.Equal("casey@example.com", created.GetOrCreate<AuditTrailUserEvent>().Snapshot?["Email"]?.GetValue<string>());
        Assert.Empty(logged);
        Assert.NotEmpty(built);
    }

    /// <summary>
    /// Builds the tenant's services that erase addresses from their logs, as a call or a message does. It throws when one
    /// asks for a redactor provider the tenant does not have.
    /// </summary>
    /// <param name="services">The tenant's services.</param>
    /// <returns>The services.</returns>
    private static List<object> BuildServicesThatEraseAddresses(IServiceProvider services)
    {
        List<object> built = [.. services.GetServices<IOmnichannelEventHandler>(), .. services.GetServices<IMessagingInboundProcessor>()];

        if (services.GetService<ITelephonyProviderResolver>() is not null)
        {
            built.Add(ActivatorUtilities.CreateInstance<TelephonyHub>(services));
            built.AddRange(services.GetRequiredService<IOptions<TelephonyProviderOptions>>().Value.Providers.Values
                .Select(provider => services.CreateInstance<ITelephonyProvider>(provider.Type)));
        }

        return built;
    }

    /// <summary>
    /// The host the combinations share, each with a tenant of its own.
    /// </summary>
    public sealed class HostFixture : IAsyncLifetime
    {
        /// <summary>
        /// Gets the host.
        /// </summary>
        public OrchardTestHost Host { get; private set; }

        /// <inheritdoc/>
        public async ValueTask InitializeAsync()
            => Host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
            {
                ApplicationAssembly = typeof(HostFixture).Assembly,
                Name = "users-audit-trail",
                RunBackgroundTasks = false,
            });

        /// <inheritdoc/>
        public ValueTask DisposeAsync()
            => Host.DisposeAsync();
    }
}
