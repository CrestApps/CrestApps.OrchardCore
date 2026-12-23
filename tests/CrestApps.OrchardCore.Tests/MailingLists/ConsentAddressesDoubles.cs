using System.Security.Cryptography;
using System.Text;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.Signatures.Core.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Hosting;
using Moq;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.MailingLists;

/// <summary>
/// The evidence addresses on CrestApps.Core's real remote address protector, with a keyed hasher whose key is fixed and
/// a site whose settings keep the addresses the given way.
/// </summary>
internal static class ConsentAddressesDoubles
{
    public static MailingListConsentAddresses Create(RemoteAddressStorageMode mode = RemoteAddressStorageMode.PlainText)
    {
        var site = new Mock<ISite>();

        site.Setup(value => value.GetOrCreate<MailingListConsentSettings>()).Returns(new MailingListConsentSettings { RemoteAddressMode = mode });

        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        return new MailingListConsentAddresses(new EvidenceAddresses(Protector()), siteService.Object);
    }

    public static RemoteAddressProtector Protector()
    {
        var environment = new Mock<IHostEnvironment>();
        environment.Setup(value => value.ApplicationName).Returns("CrestApps.OrchardCore.Tests");

        return new(new FixedKeyHasher(), new EphemeralDataProtectionProvider(), environment.Object);
    }

    private sealed class FixedKeyHasher : IKeyedHasher
    {
        private static readonly byte[] _key = Encoding.UTF8.GetBytes("a fixed key for the tests only");

        public string Hash(string purpose, string value)
            => string.IsNullOrEmpty(value) ? null : Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(purpose + "\n" + value)));

        public Task EnsureKeyAsync(CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}
