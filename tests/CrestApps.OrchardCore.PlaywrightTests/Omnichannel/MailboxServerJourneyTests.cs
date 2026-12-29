using CrestApps.Core;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.DataConnectors.Http;
using CrestApps.OrchardCore.DataConnectors.Models;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Omnichannel;

/// <summary>
/// A person points a mailbox that is signed in with Google at another server: the page refuses it next to the field, and
/// the address keeps Google's server, so the mailbox's access token never goes anywhere else.
/// </summary>
public sealed class MailboxServerJourneyTests
{
    private readonly SiteFixture _site;

    public MailboxServerJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports
        => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnotherServerForAGoogleMailbox_IsRefusedNextToTheField(string viewportName)
    {
        // Arrange
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its mailbox in the hosted site.");
        }

        await using var admin = await _site.OpenAsync(Viewport.Named(viewportName));
        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, OmnichannelConstants.Features.ChannelEndpoints, EmailChannelConstants.Features.OAuth);
        var addressId = await InTenantAsync(async services =>
        {
            // The app registration the address signs in with, which its page needs to save.
            var registration = new DataConnection { ItemId = UniqueId.GenerateId(), Name = "google-app-" + Guid.NewGuid().ToString("N")[..8], DisplayText = "Google app", Connector = DataConnectorConstants.Connectors.HttpApi };
            registration.Put(new HttpConnectionSettings { BaseUrl = "https://oauth2.googleapis.com", Authentication = new HttpAuthenticationSettings { Type = HttpAuthenticationType.OAuth2, ClientId = "client-id" } });
            await services.GetRequiredService<IDataConnectionStore>().CreateAsync(registration, TestContext.Current.CancellationToken);

            var addresses = services.GetRequiredService<IOmnichannelChannelEndpointManager>();
            var address = await addresses.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            address.AddressType = OmnichannelAddressTypes.EmailAddress;
            address.Value = $"support-{Guid.NewGuid().ToString("N")[..8]}@contoso.example";
            address.DisplayText = "Support mailbox";
            address.Capabilities = [OmnichannelConstants.Channels.Email];
            address.Put(new EmailAddressSettings
            {
                InboundMode = EmailInboundMode.Mailbox,
                Mailbox = new EmailMailboxSettings { Server = new EmailServerSettings { Host = "imap.gmail.com" } },
                OAuth = new EmailOAuthConnection { Provider = EmailOAuthProviders.Google, ConnectionId = registration.ItemId, Status = EmailOAuthStatus.Connected, UseForImap = true },
            });
            await addresses.CreateAsync(address, TestContext.Current.CancellationToken);

            return address.ItemId;
        });

        // Act
        var response = await admin.GotoAsync($"Admin/omnichannel/channel-endpoints/edit/{addressId}");
        Assert.True(response?.Ok, $"The address answered {response?.Status}.");
        await admin.Page.Locator("[name$='ImapHost']").FillAsync("mail.example.org");
        await admin.Page.Locator(".action-bar-bottom button[type='submit']").First.ClickAsync();
        var error = admin.Page.Locator("[data-valmsg-for$='ImapHost']");
        await Assertions.Expect(error).ToContainTextAsync("its mailbox can only be read from the provider's own server, imap.gmail.com");
        await error.ScrollIntoViewIfNeededAsync();
        var accessibility = await admin.CheckAccessibilityAsync();
        var ux = await admin.CheckUxAsync();
        await admin.ScreenshotAsync("mailbox-of-another-server");
        var saved = await InTenantAsync(async services => (await services.GetRequiredService<IOmnichannelChannelEndpointManager>().FindByIdAsync(addressId, TestContext.Current.CancellationToken)).GetOrCreate<EmailAddressSettings>());

        // Assert
        PageAssert.NoFindings("The mailbox", admin, accessibility, ux);
        Assert.Equal("imap.gmail.com", saved.Mailbox.Server.Host);
    }

    private Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> work)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, work);
}
