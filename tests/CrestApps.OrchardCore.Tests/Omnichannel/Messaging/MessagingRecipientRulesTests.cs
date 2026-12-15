using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using CrestApps.OrchardCore.Tests.Omnichannel.Messaging.AITools;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging;

/// <summary>
/// The messaging composer and the broadcast page check the sending address and the recipients through
/// <see cref="MessagingRecipientRules"/>. These tests pin what the pages did before the checks moved there: the address
/// picks the first messaging channel it has, the recipients typed and picked are normalized and kept once, an invalid
/// address is reported and the stricter typed-address rule then skipped, a typed number no contact owns must be in
/// international format, and a recipient whose conversation the sender may not send on is reported.
/// </summary>
public sealed class MessagingRecipientRulesTests
{
    private readonly MessagingToolHarness _harness = new();

    public MessagingRecipientRulesTests()
    {
        _harness.Endpoints.Add(new OmnichannelChannelEndpoint { ItemId = "line-1", DisplayText = "Support", Value = "+15550109000", Capabilities = ["SMS"] });
    }

    /// <summary>
    /// Without a sending address there is no channel, the recipients are only trimmed and kept once, and nothing else is
    /// checked.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("missing")]
    public async Task CheckAsync_WithoutASendingAddress_ChecksNothingElse(string endpointId)
    {
        // Act
        var check = await CheckAsync(_harness.Build(), endpointId, "ann@example.com, ANN@example.com\n+12015550123", [" +12015550123 "]);

        // Assert
        Assert.Null(check.Endpoint);
        Assert.Null(check.Channel);
        Assert.Equal(["ann@example.com", "+12015550123"], check.Recipients);
        Assert.Empty(check.InvalidAddresses);
        Assert.Empty(check.UnlistedAddresses);
        Assert.Empty(check.UnreachableRecipients);
    }

    /// <summary>
    /// A sending address uses its messaging channel; valid recipients, typed or picked, are kept once and pass.
    /// </summary>
    [Fact]
    public async Task CheckAsync_ForValidRecipients_KeepsEachOnce_AndFindsNoProblem()
    {
        // Act
        var check = await CheckAsync(_harness.Build(), "line-1", "+12015550123; +12015550124", ["+12015550123", " "]);

        // Assert
        Assert.Equal("line-1", check.Endpoint?.ItemId);
        Assert.Equal("SMS", check.Channel?.Name);
        Assert.Equal(["+12015550123", "+12015550124"], check.Recipients);
        Assert.Empty(check.InvalidAddresses);
        Assert.Empty(check.UnlistedAddresses);
        Assert.Empty(check.UnreachableRecipients);
    }

    /// <summary>
    /// An address that is not valid on the channel is reported, and the typed-address rule is not applied on top.
    /// </summary>
    [Fact]
    public async Task CheckAsync_ForAnInvalidAddress_ReportsIt_AndSkipsTheTypedAddressRule()
    {
        // Act
        var check = await CheckAsync(_harness.Build(), "line-1", "ann@example.com, 2015550123", []);

        // Assert
        Assert.Equal(["ann@example.com"], check.InvalidAddresses);
        Assert.Empty(check.UnlistedAddresses);
    }

    /// <summary>
    /// A typed national number no contact owns is reported: a typed number must be in international format.
    /// </summary>
    [Fact]
    public async Task CheckAsync_ForATypedNationalNumberNoContactOwns_ReportsIt()
    {
        // Act
        var check = await CheckAsync(_harness.Build(), "line-1", "2015550123", []);

        // Assert
        Assert.Empty(check.InvalidAddresses);
        Assert.Equal(["2015550123"], check.UnlistedAddresses);
    }

    /// <summary>
    /// A recipient who has a conversation the sender may not send on is reported.
    /// </summary>
    [Fact]
    public async Task CheckAsync_ForARecipientWhoseConversationTheSenderMayNotSendOn_ReportsThem()
    {
        // Arrange
        _harness.AddConversation(configure: conversation => conversation.ContactAddress = "+12015550123");
        var services = _harness.Build(authorize: MessagingToolHarness.Deny(ConversationOperation.Send));

        // Act
        var check = await CheckAsync(services, "line-1", "+12015550123, +12015550124", []);

        // Assert
        Assert.Equal(["+12015550123"], check.UnreachableRecipients);
    }

    private static Task<MessagingRecipientCheck> CheckAsync(IServiceProvider services, string endpointId, string recipients, IEnumerable<string> contactAddresses)
        => MessagingRecipientRules.CheckAsync(
            services.GetRequiredService<IOmnichannelChannelEndpointManager>(),
            services.GetRequiredService<IMessagingChannelResolver>(),
            services.GetRequiredService<MessagingContactSearch>(),
            services.GetRequiredService<MessagingWorkspaceBuilder>(),
            services.GetRequiredService<IHttpContextAccessor>().HttpContext.User,
            endpointId,
            recipients,
            contactAddresses,
            TestContext.Current.CancellationToken);
}
