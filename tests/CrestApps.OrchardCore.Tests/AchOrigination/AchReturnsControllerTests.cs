using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Banking;
using CrestApps.OrchardCore.Banking.AchOrigination;
using CrestApps.OrchardCore.Banking.AchOrigination.Controllers;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Core.SourceAccess;
using CrestApps.OrchardCore.SourceAccess;
using CrestApps.OrchardCore.Tests.Checks;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// The pages of ACH returns.
/// </summary>
public sealed class AchReturnsControllerTests
{
    [Theory]
    [InlineData(BankAccountStatus.Verified, false, "It is still verified.")]
    [InlineData(BankAccountStatus.Verified, true, "still verified for debits")]
    [InlineData(BankAccountStatus.Unverified, true, "It is unverified now")]
    [InlineData(BankAccountStatus.VerificationSent, true, "It is not verified")]
    public async Task Apply_SaysWhichStatusTheCorrectedAccountHas(BankAccountStatus status, bool needsCheck, string expected)
    {
        // Arrange
        var notifier = new RecordingNotifier();
        var returns = new Mock<IAchReturnService>();

        returns
            .Setup(service => service.ApplyNoticeAsync("notice-1", It.IsAny<SourceAccessFilter>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AchReturnItem { Status = AchReturnItemStatus.Applied, AccountStatus = status, NeedsAccountCheck = needsCheck });

        // Act
        await Controller(returns.Object, notifier).Apply("notice-1");

        // Assert
        using var writer = new StringWriter();

        Assert.Single(notifier.Entries).Message.WriteTo(writer, HtmlEncoder.Default);
        Assert.Contains(expected, writer.ToString(), StringComparison.Ordinal);
    }

    private static AchReturnsController Controller(IAchReturnService returns, RecordingNotifier notifier)
        => new(
            returns,
            Mock.Of<IAchReturnItemStore>(),
            new SourceAccessService([]),
            TestSecurity.Granting(AchOriginationPermissions.ManageAchReturns, BankingPermissions.ManageBankAccounts),
            Mock.Of<IUpdateModelAccessor>(),
            Mock.Of<IDisplayManager<AchReturnsImportViewModel>>(),
            Mock.Of<IDisplayManager<AchReturnReviewViewModel>>(),
            Mock.Of<IDisplayManager<AchReturnPaymentViewModel>>(),
            notifier,
            new EchoHtmlLocalizer<AchReturnsController>(),
            RecipeRoundTrip.Localizer<AchReturnsController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("pat") } },
        };
}
