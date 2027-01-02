using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// Pins what the site provisioning queue's Retry and Mark as Created actions moved into
/// <see cref="TenantProvisioningJobActions"/>: a retried job is due again with its attempts reset, and a job closed by hand
/// is a success with the site's address.
/// </summary>
public sealed class TenantProvisioningJobActionsTests
{
    private static readonly DateTime _now = new(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// A retried job is pending again, with no attempts counted and no back-off, and keeps its last error and site
    /// details.
    /// </summary>
    [Fact]
    public void PrepareRetry_MakesTheJobDueAgain()
    {
        // Arrange
        var job = new TenantProvisioningJob
        {
            Status = TenantProvisioningStatus.Abandoned,
            AttemptCount = 7,
            NextAttemptUtc = _now.AddHours(3),
            LastError = "The database was busy.",
            TenantName = "contoso",
            UpdatedUtc = _now.AddDays(-1),
        };

        // Act
        TenantProvisioningJobActions.PrepareRetry(job);

        // Assert
        Assert.Equal(TenantProvisioningStatus.Pending, job.Status);
        Assert.Equal(0, job.AttemptCount);
        Assert.Null(job.NextAttemptUtc);
        Assert.Equal("The database was busy.", job.LastError);
        Assert.Equal("contoso", job.TenantName);
        Assert.Equal(_now.AddDays(-1), job.UpdatedUtc);
    }

    /// <summary>
    /// A job needs its administrator password to be tried again, unless the administrator is invited by e-mail.
    /// </summary>
    [Theory]
    [InlineData(false, null, false)]
    [InlineData(false, "protected", true)]
    [InlineData(true, null, true)]
    public void CanRetry_NeedsAPassword_UnlessTheAdministratorIsInvited(bool invites, string password, bool canRetry)
    {
        var job = new TenantProvisioningJob { Status = TenantProvisioningStatus.Abandoned, InvitesAdministrator = invites, ProtectedAdminPassword = password };
        var unpaid = new TenantProvisioningJob { Status = TenantProvisioningStatus.AwaitingPayment, InvitesAdministrator = invites, ProtectedAdminPassword = password };

        Assert.Equal(canRetry, TenantProvisioningJobActions.CanRetry(job));
        Assert.Equal(canRetry, TenantProvisioningJobActions.CanReleasePaid(unpaid));
    }

    /// <summary>
    /// A job closed by hand succeeds now, with no next attempt and no error, and takes the trimmed site address.
    /// </summary>
    [Fact]
    public void MarkCreated_ClosesTheJobAsASuccess()
    {
        // Arrange
        var job = new TenantProvisioningJob
        {
            Status = TenantProvisioningStatus.Abandoned,
            AttemptCount = 7,
            NextAttemptUtc = _now.AddHours(3),
            LastError = "The database was busy.",
            SiteUrl = "https://old.example.com",
        };

        // Act
        TenantProvisioningJobActions.MarkCreated(job, " https://contoso.example.com ", _now);

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, job.Status);
        Assert.Equal(_now, job.CompletedUtc);
        Assert.Equal(_now, job.UpdatedUtc);
        Assert.Null(job.NextAttemptUtc);
        Assert.Null(job.LastError);
        Assert.Equal("https://contoso.example.com", job.SiteUrl);
        Assert.Equal(7, job.AttemptCount);
    }

    /// <summary>
    /// Without a site address, the stored one is kept.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void MarkCreated_WithoutAnAddress_KeepsTheStoredOne(string siteUrl)
    {
        // Arrange
        var job = new TenantProvisioningJob { Status = TenantProvisioningStatus.Abandoned, SiteUrl = "https://old.example.com" };

        // Act
        TenantProvisioningJobActions.MarkCreated(job, siteUrl, _now);

        // Assert
        Assert.Equal("https://old.example.com", job.SiteUrl);
        Assert.Equal(TenantProvisioningStatus.Succeeded, job.Status);
    }

    /// <summary>
    /// Only an abandoned job can be marked as created, so the page warns for any other.
    /// </summary>
    [Theory]
    [InlineData(TenantProvisioningStatus.Pending, false)]
    [InlineData(TenantProvisioningStatus.Running, false)]
    [InlineData(TenantProvisioningStatus.Succeeded, false)]
    [InlineData(TenantProvisioningStatus.Failed, false)]
    [InlineData(TenantProvisioningStatus.Abandoned, true)]
    public void CanMarkCreated_OnlyAnAbandonedJob(TenantProvisioningStatus status, bool expected)
    {
        // Arrange
        var job = new TenantProvisioningJob { Status = status };

        // Act
        var canMark = TenantProvisioningJobActions.CanMarkCreated(job);

        // Assert
        Assert.Equal(expected, canMark);
    }
}
