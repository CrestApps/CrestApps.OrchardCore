using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.SensitiveData;
using Microsoft.AspNetCore.DataProtection;
using Moq;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.MailingLists;

/// <summary>
/// The evidence addresses on the real remote address protector, with a keyed hasher whose key is fixed and a site whose
/// settings keep the addresses the given way.
/// </summary>
internal static class ConsentAddressesDoubles
{
    public static MailingListConsentAddresses Create(RemoteAddressStorageMode mode = RemoteAddressStorageMode.PlainText)
    {
        var site = new Mock<ISite>();

        site.Setup(value => value.GetOrCreate<MailingListConsentSettings>()).Returns(new MailingListConsentSettings { RemoteAddressMode = mode });

        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        return new MailingListConsentAddresses(Protector(), siteService.Object);
    }

    public static RemoteAddressProtector Protector()
        => new(new FixedKeyHasher(), new DataProtectionSensitiveValueProtector(new EphemeralDataProtectionProvider()));

    private sealed class FixedKeyHasher : IKeyedHasher
    {
        private static readonly byte[] _key = Encoding.UTF8.GetBytes("a fixed key for the tests only");

        public Task<string> HashAsync(string purpose, string value, CancellationToken cancellationToken = default)
            => Task.FromResult(string.IsNullOrEmpty(value) ? null : Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(purpose + "\n" + value))));

        public Task EnsureKeyAsync(CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}
