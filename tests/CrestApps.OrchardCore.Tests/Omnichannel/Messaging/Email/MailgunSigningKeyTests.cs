using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.DeliveryEvents;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Webhooks;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.SigningKeys;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Primitives;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email;

/// <summary>
/// Covers when Mailgun's two webhooks accept a call, by where the signing key is kept and whether it can be read.
/// </summary>
public sealed class MailgunSigningKeyTests
{
    private const string SecretName = "Mailgun.SigningKey";

    private static readonly DateTime _now = new(2026, 10, 9, 12, 0, 0, DateTimeKind.Utc);

    private readonly EphemeralDataProtectionProvider _protection = new();
    private readonly InMemorySecretManager _secrets = new();

    [Theory]
    [InlineData("secret-key", true)]
    [InlineData("other-key", false)]
    public async Task KeyInASecret_ChecksTheSignature(string signedWith, bool accepted)
    {
        await _secrets.SaveSecretAsync(SecretName, new TextSecret { Text = "secret-key" });

        await AssertAcceptedAsync(accepted, new EmailInboundSettings { MailgunSigningKeySecretName = SecretName }, signedWith);
    }

    // Anyone could post email to the site if a key that is set but can't be read counted as no key.
    [Fact]
    public async Task KeyInADeletedSecret_RefusesEveryCall()
    {
        var settings = new EmailInboundSettings { MailgunSigningKeySecretName = SecretName };

        await AssertAcceptedAsync(false, settings, signedWith: "secret-key");
        await AssertAcceptedAsync(false, settings, signedWith: null);
    }

    [Fact]
    public async Task KeyInASecretWhileSecretsIsOff_RefusesEveryCall()
    {
        await AssertAcceptedAsync(false, new EmailInboundSettings { MailgunSigningKeySecretName = SecretName }, signedWith: null, secretsEnabled: false);
    }

    [Fact]
    public async Task KeyEncryptedWithOtherKeys_RefusesEveryCall()
    {
        var settings = new EmailInboundSettings
        {
            MailgunSigningKey = new EphemeralDataProtectionProvider().ProtectSetting(EmailChannelConstants.SecretProtectorPurpose, "key"),
        };

        await AssertAcceptedAsync(false, settings, signedWith: "key");
        await AssertAcceptedAsync(false, settings, signedWith: null);
    }

    [Fact]
    public async Task NoKey_AcceptsACallWithoutASignature()
    {
        await AssertAcceptedAsync(true, new EmailInboundSettings(), signedWith: null);
    }

    private async Task AssertAcceptedAsync(bool accepted, EmailInboundSettings settings, string signedWith, bool secretsEnabled = true)
    {
        var protector = new EmailSecretProtector(_protection, SecretServices.Create(_protection, secretsEnabled ? _secrets : null), NullLogger<EmailSecretProtector>.Instance);
        var clock = Mock.Of<IClock>(value => value.UtcNow == _now);

        var timestamp = new DateTimeOffset(_now).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var signature = signedWith is null
            ? string.Empty
            : Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(signedWith), Encoding.UTF8.GetBytes(timestamp + "token-1")));

        var inbound = await new MailgunInboundEmailParser(protector, clock, NullLogger<MailgunInboundEmailParser>.Instance)
            .ParseAsync(CreateInboundRequest(timestamp, signature), settings, TestContext.Current.CancellationToken);

        var events = await new MailgunDeliveryEventParser(protector, clock, NullLogger<MailgunDeliveryEventParser>.Instance)
            .ParseAsync(CreateEventRequest(timestamp, signature), settings, TestContext.Current.CancellationToken);

        Assert.Equal(accepted, !inbound.IsUnauthorized);
        Assert.Equal(accepted, !events.IsUnauthorized);
    }

    private static HttpRequest CreateInboundRequest(string timestamp, string signature)
    {
        var request = new DefaultHttpContext().Request;

        request.ContentType = "application/x-www-form-urlencoded";
        request.Form = new FormCollection(new Dictionary<string, StringValues>
        {
            ["from"] = "ann@example.com",
            ["To"] = "support@contoso.com",
            ["subject"] = "Hello",
            ["body-plain"] = "Hello",
            ["timestamp"] = timestamp,
            ["token"] = "token-1",
            ["signature"] = signature,
        });

        return request;
    }

    private static HttpRequest CreateEventRequest(string timestamp, string signature)
    {
        var request = new DefaultHttpContext().Request;

        request.Body = new MemoryStream(Encoding.UTF8.GetBytes($$"""
            {
              "signature": { "timestamp": "{{timestamp}}", "token": "token-1", "signature": "{{signature}}" },
              "event-data": { "event": "complained", "id": "evt-1", "recipient": "ann@example.com", "timestamp": 1760011200.5 }
            }
            """));

        return request;
    }
}
