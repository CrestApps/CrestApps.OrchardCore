using System.Text.Json;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.TenantHierarchy;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.Tests.TenantHierarchy.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.TenantHierarchy;

/// <summary>
/// Inviting the first administrator of a child tenant: when an e-mail goes out, what the parent keeps, and that the link is in
/// the e-mail only.
/// </summary>
public sealed class ChildTenantAdministratorTests
{
    private const string Email = "pat@example.com";

    private static readonly HierarchyActor _actor = new(null, "Checkout");
    private static readonly DateTime _now = new(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc);

    private readonly List<(TemplatedEmail Email, TemplatedEmailContent Content)> _sent = [];
    private readonly List<string> _invited = [];
    private bool _sendFails;
    private bool _isAccepted;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EnsureInvited_Repeated_SendsOneEmail()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var entry = await harness.AddChildAsync("north");
        var provisioner = harness.Build().GetRequiredService<IChildTenantProvisioner>();

        // Act
        var first = await provisioner.EnsureAdministratorInvitedAsync(entry.EntryId, new ChildAdministratorRequest(Email, "Pat"), _actor, Token);
        var second = await provisioner.EnsureAdministratorInvitedAsync(entry.EntryId, new ChildAdministratorRequest("PAT@example.com", "Pat"), _actor, Token);

        // Assert
        var (sent, content) = Assert.Single(_sent);
        var administrator = (await harness.EntryStore.FindByEntryIdAsync(entry.EntryId)).Administrator;

        Assert.True(first.Succeeded, first.Error);
        Assert.True(second.Succeeded, second.Error);
        Assert.Equal(Email, sent.To);
        Assert.Equal(TenantHierarchyEmails.AdministratorInvitation, sent.Kind);
        Assert.Contains("Hello Pat,", content.Text, StringComparison.Ordinal);
        Assert.Contains("https://north.firm.platform.com/site-administrator/user.secret1", content.Text, StringComparison.Ordinal);
        Assert.Contains("site-administrator/user.secret1", content.Html, StringComparison.Ordinal);
        Assert.Equal(Email, administrator.Email);
        Assert.True(administrator.IsSent);
        Assert.Equal(_now.AddDays(7), administrator.ExpiresUtc);
        Assert.Null(administrator.AcceptedUtc);
    }

    [Fact]
    public async Task TheLink_IsNotKeptOrRecordedAnywhere()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var entry = await harness.AddChildAsync("north");
        var provisioner = harness.Build().GetRequiredService<IChildTenantProvisioner>();

        // Act
        await provisioner.EnsureAdministratorInvitedAsync(entry.EntryId, new ChildAdministratorRequest(Email, null), _actor, Token);

        // Assert
        var recorded = Assert.Single(harness.AuditEvents).AuditTrailEventItem;

        Assert.Equal(HierarchyAuditEventNames.AdministratorInvited, recorded.Name);
        Assert.DoesNotContain("secret", JsonSerializer.Serialize(recorded), StringComparison.Ordinal);
        Assert.DoesNotContain("secret", JsonSerializer.Serialize(await harness.EntryStore.FindByEntryIdAsync(entry.EntryId)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEmail_ThatCanNotBeSent_IsSentByTheNextRun()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var entry = await harness.AddChildAsync("north");
        var provisioner = harness.Build().GetRequiredService<IChildTenantProvisioner>();
        var request = new ChildAdministratorRequest(Email, "Pat");
        _sendFails = true;

        // Act
        var failed = await provisioner.EnsureAdministratorInvitedAsync(entry.EntryId, request, _actor, Token);
        var kept = (await harness.EntryStore.FindByEntryIdAsync(entry.EntryId)).Administrator.IsSent;
        _sendFails = false;
        var sent = await provisioner.EnsureAdministratorInvitedAsync(entry.EntryId, request, _actor, Token);

        // Assert
        Assert.False(failed.Succeeded);
        Assert.False(kept);
        Assert.True(sent.Succeeded, sent.Error);
        Assert.Contains("user.secret2", Assert.Single(_sent).Content.Text, StringComparison.Ordinal);
        Assert.True((await harness.EntryStore.FindByEntryIdAsync(entry.EntryId)).Administrator.IsSent);
    }

    [Fact]
    public async Task WithoutEmail_TheEarlierLinkIsLeftAlone()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var entry = await harness.AddChildAsync("north");
        harness.Emails.SetupGet(sender => sender.CanSend).Returns(false);
        var administrators = harness.Build().GetRequiredService<ChildTenantAdministratorService>();

        // Act
        var result = await administrators.InviteAsync(entry.EntryId, new ChildAdministratorRequest(Email, null), again: true, Token);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Empty(_invited);
        Assert.Empty(harness.AuditEvents);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nobody")]
    [InlineData("a@example.com, b@example.com")]
    public async Task AnInvalidAddress_IsRefused(string email)
    {
        // Arrange
        await using var harness = await CreateAsync();
        var entry = await harness.AddChildAsync("north");
        var administrators = harness.Build().GetRequiredService<ChildTenantAdministratorService>();

        // Act
        var result = await administrators.InviteAsync(entry.EntryId, new ChildAdministratorRequest(email, null), again: true, Token);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Empty(_invited);
    }

    [Fact]
    public async Task AChangedAddress_GetsANewLink_UntilTheInvitationIsAccepted()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var entry = await harness.AddChildAsync("north");
        var administrators = harness.Build().GetRequiredService<ChildTenantAdministratorService>();
        await administrators.InviteAsync(entry.EntryId, new ChildAdministratorRequest(Email, null), again: true, Token);

        // Act
        var changed = await administrators.InviteAsync(entry.EntryId, new ChildAdministratorRequest("sam@example.com", null), again: true, Token);
        _isAccepted = true;
        var tooLate = await administrators.InviteAsync(entry.EntryId, new ChildAdministratorRequest("kim@example.com", null), again: true, Token);
        var ensured = await administrators.InviteAsync(entry.EntryId, new ChildAdministratorRequest("kim@example.com", null), again: false, Token);

        // Assert
        var administrator = (await harness.EntryStore.FindByEntryIdAsync(entry.EntryId)).Administrator;

        Assert.True(changed.Succeeded, changed.Error);
        Assert.False(tooLate.Succeeded);
        Assert.True(ensured.Succeeded);
        Assert.Equal(["sam@example.com"], _sent.Skip(1).Select(sent => sent.Email.To));
        Assert.Equal("sam@example.com", administrator.Email);
        Assert.Equal(_now, administrator.AcceptedUtc);
    }

    [Fact]
    public async Task TheNames_InTheEmail_AreEncoded()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var entry = await harness.AddChildAsync("north");
        var administrators = harness.Build().GetRequiredService<ChildTenantAdministratorService>();

        // Act
        await administrators.InviteAsync(entry.EntryId, new ChildAdministratorRequest(Email, "<b>Pat</b>"), again: true, Token);

        // Assert
        Assert.DoesNotContain("<b>", Assert.Single(_sent).Content.Html, StringComparison.Ordinal);
    }

    private async Task<ParentToolHarness> CreateAsync()
    {
        var harness = await ParentToolHarness.CreateAsync();
        harness.Invite = (entryId, email) =>
        {
            if (_isAccepted)
            {
                return new ChildAdministratorInvitation { Result = TenantHierarchyResult.Success, UserId = "user", IsAccepted = true };
            }

            _invited.Add(email);

            return new ChildAdministratorInvitation
            {
                Result = TenantHierarchyResult.Success,
                UserId = "user",
                Url = $"https://north.firm.platform.com/site-administrator/user.secret{_invited.Count}",
                ExpiresUtc = _now.AddDays(7),
            };
        };
        harness.Emails.SetupGet(sender => sender.CanSend).Returns(true);
        harness.Emails
            .Setup(sender => sender.SendAsync(It.IsAny<TemplatedEmail>(), It.IsAny<Func<CancellationToken, Task<TemplatedEmailContent>>>(), It.IsAny<CancellationToken>()))
            .Returns(async (TemplatedEmail email, Func<CancellationToken, Task<TemplatedEmailContent>> build, CancellationToken token) =>
            {
                var content = await build(token);

                if (!_sendFails)
                {
                    _sent.Add((email, content));
                }

                return !_sendFails;
            });

        return harness;
    }
}
