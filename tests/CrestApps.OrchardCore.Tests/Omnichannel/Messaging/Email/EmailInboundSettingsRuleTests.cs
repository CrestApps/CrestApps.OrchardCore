using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email;

/// <summary>
/// The received-mail limit, the sign-in and Gmail's topic of an email address are checked by the address's rules, so a
/// recipe is refused the same values the editor is.
/// </summary>
public sealed class EmailInboundSettingsRuleTests
{
    [Theory]
    [InlineData(-1, 60, "MaxMessages")]
    [InlineData(EmailInboundThrottleSettings.MaxAllowed + 1, 60, "MaxMessages")]
    [InlineData(10, 0, "WindowMinutes")]
    [InlineData(10, EmailInboundThrottleSettings.MaxWindowMinutes + 1, "WindowMinutes")]
    public async Task ValidateAsync_AThrottleOutOfRange_IsRefusedOnItsField(int maxMessages, int windowMinutes, string member)
    {
        // Arrange
        var context = Validate(new EmailAddressSettings
        {
            InboundThrottle = new EmailInboundThrottleSettings { MaxMessages = maxMessages, WindowMinutes = windowMinutes },
        });

        // Act
        await Rule().ValidateAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(context.Result.Succeeded);
        Assert.Contains(context.Result.Errors, error => error.MemberNames.Contains(member));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(20, 60)]
    [InlineData(EmailInboundThrottleSettings.MaxAllowed, EmailInboundThrottleSettings.MaxWindowMinutes)]
    public async Task ValidateAsync_AThrottleInRange_OrTurnedOff_IsAllowed(int maxMessages, int windowMinutes)
    {
        // Arrange
        var context = Validate(new EmailAddressSettings
        {
            InboundThrottle = new EmailInboundThrottleSettings { MaxMessages = maxMessages, WindowMinutes = windowMinutes },
        });

        // Act
        await Rule().ValidateAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(context.Result.Succeeded);
    }

    [Theory]
    [InlineData("Yahoo", "connection", "Provider")]
    [InlineData(EmailOAuthProviders.Google, null, "ConnectionId")]
    [InlineData(EmailOAuthProviders.Microsoft, " ", "ConnectionId")]
    public async Task ValidateAsync_ASignInThatCannotWork_IsRefusedOnItsField(string provider, string connectionId, string member)
    {
        // Arrange
        var context = Validate(new EmailAddressSettings
        {
            OAuth = new EmailOAuthConnection { Provider = provider, ConnectionId = connectionId },
        });

        // Act
        await Rule().ValidateAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(context.Result.Succeeded);
        Assert.Contains(context.Result.Errors, error => error.MemberNames.Contains(member));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(EmailOAuthProviders.Google, "google-app")]
    public async Task ValidateAsync_NoSignIn_OrAKnownProviderWithItsApp_IsAllowed(string provider, string connectionId)
    {
        // Arrange
        var context = Validate(new EmailAddressSettings
        {
            OAuth = new EmailOAuthConnection { Provider = provider, ConnectionId = connectionId },
        });

        // Act
        await Rule().ValidateAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(context.Result.Succeeded);
    }

    [Theory]
    [InlineData(EmailOAuthProviders.Google, "smtp.gmail.com", "mail.evil.example", "ImapHost")]
    [InlineData(EmailOAuthProviders.Google, "mail.evil.example", "imap.gmail.com", "SmtpHost")]
    [InlineData(EmailOAuthProviders.Microsoft, "smtp.office365.com", "imap.gmail.com", "ImapHost")]
    [InlineData(EmailOAuthProviders.Google, "smtp.gmail.com", "imap.gmail.com", null)]
    [InlineData(EmailOAuthProviders.Microsoft, "smtp.office365.com", "outlook.office365.com", null)]
    public async Task ValidateAsync_AProviderSignIn_OnlyGoesWithTheProvidersOwnServers(string provider, string smtpHost, string imapHost, string member)
    {
        // Arrange
        var context = Validate(new EmailAddressSettings
        {
            TransportName = EmailChannelConstants.Transports.Smtp,
            Smtp = new EmailServerSettings { Host = smtpHost },
            InboundMode = EmailInboundMode.Mailbox,
            Mailbox = new EmailMailboxSettings { Server = new EmailServerSettings { Host = imapHost } },
            OAuth = new EmailOAuthConnection { Provider = provider, ConnectionId = "app-1" },
        });

        // Act
        await Rule().ValidateAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(member is null ? [] : [member], context.Result.Errors.SelectMany(error => error.MemberNames));
    }

    [Fact]
    public async Task ValidateAsync_AnotherServerThatSignsInWithAPassword_IsAllowed()
    {
        // Arrange: the mailbox is read over IMAP with a password; only sending uses the provider's sign-in.
        var context = Validate(new EmailAddressSettings
        {
            InboundMode = EmailInboundMode.Mailbox,
            Mailbox = new EmailMailboxSettings { Server = new EmailServerSettings { Host = "mail.contoso.com" } },
            OAuth = new EmailOAuthConnection { Provider = EmailOAuthProviders.Google, ConnectionId = "app-1", UseForImap = false },
        });

        // Act
        await Rule().ValidateAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(context.Result.Succeeded);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("support-inbox")]
    [InlineData("projects/my-project/subscriptions/support-inbox")]
    public async Task ValidateAsync_GmailWithoutAFullTopicName_IsRefused(string topic)
    {
        // Arrange
        var context = Validate(new EmailAddressSettings
        {
            InboundMode = EmailInboundMode.Gmail,
            Gmail = new EmailGmailSettings { TopicName = topic },
        });

        // Act
        await Rule().ValidateAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(context.Result.Succeeded);
        Assert.Contains(context.Result.Errors, error => error.MemberNames.Contains("GmailTopicName"));
    }

    [Fact]
    public async Task ValidateAsync_GmailWithAFullTopicName_IsAllowed()
    {
        // Arrange
        var context = Validate(new EmailAddressSettings
        {
            InboundMode = EmailInboundMode.Gmail,
            Gmail = new EmailGmailSettings { TopicName = "projects/my-project/topics/support-inbox" },
        });

        // Act
        await Rule().ValidateAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(context.Result.Succeeded);
    }

    [Fact]
    public async Task ValidateAsync_AnEmailAddressNotUsedForEmail_StillHasItsReceivedMailLimitChecked()
    {
        // Arrange: the editor shows the limit on every email address, used for email or not.
        var address = new OmnichannelChannelEndpoint { AddressType = OmnichannelAddressTypes.EmailAddress };
        address.Put(new EmailAddressSettings { InboundThrottle = new EmailInboundThrottleSettings { MaxMessages = -5, WindowMinutes = 60 } });
        var context = new ValidatingContext<OmnichannelChannelEndpoint>(address);

        // Act
        await Rule().ValidateAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(context.Result.Errors, error => error.MemberNames.Contains("MaxMessages"));
    }

    private static EmailAddressSettingsRule Rule()
        => new(new PassThroughStringLocalizer<EmailAddressSettingsRule>());

    // An address that receives over the provider's API needs no SMTP or IMAP server, so only the settings under test
    // can fail.
    private static ValidatingContext<OmnichannelChannelEndpoint> Validate(EmailAddressSettings settings)
    {
        var address = new OmnichannelChannelEndpoint
        {
            AddressType = OmnichannelAddressTypes.EmailAddress,
            Capabilities = [OmnichannelConstants.Channels.Email],
        };

        address.Put(settings);

        return new ValidatingContext<OmnichannelChannelEndpoint>(address);
    }
}
