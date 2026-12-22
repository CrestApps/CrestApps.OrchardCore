using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Banking.AchOrigination;
using CrestApps.OrchardCore.Banking.AchOrigination.Controllers;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;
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
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// The pages of ACH files.
/// </summary>
public sealed class AchFilesControllerTests
{
    [Theory]
    [InlineData("pat", 1)]
    [InlineData("lee", 0)]
    public async Task Of_ABatchWhoseFileWasRejected_OpensThatFile_AndSaysWhyToWhoMaySeeIt(string userName, int notices)
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync(sent: false);
        await test.Context.FileService.RejectAsync(test.File.ItemId, "Wrong company id", cancellationToken: TestContext.Current.CancellationToken);
        var notifier = new RecordingNotifier();
        var controller = Controller(test.Context, userName, notifier);

        // Act
        var redirect = Assert.IsType<RedirectToActionResult>(await controller.Of(test.File.OwnerKind, "group-1"));

        // Assert
        Assert.Equal(nameof(AchFilesController.Details), redirect.ActionName);
        Assert.Equal(test.File.ItemId, redirect.RouteValues!["id"]);
        Assert.Equal(notices, notifier.Entries.Count);
        Assert.All(notifier.Entries, entry =>
        {
            using var writer = new StringWriter();

            entry.Message.WriteTo(writer, HtmlEncoder.Default);
            Assert.Contains("Wrong company id", writer.ToString(), StringComparison.Ordinal);
        });
    }

    private static AchFilesController Controller(AchOriginationTestContext context, string userName, RecordingNotifier notifier)
        => new(
            context.FileService,
            context.Files,
            context.Entries,
            context.Profiles,
            context.Transports,
            new SourceAccessService([new FixedSourceAccess(AchReturnTest.Source, new Dictionary<string, SourceAccessScope> { ["pat"] = SourceAccessScope.All })]),
            TestSecurity.Granting(AchOriginationPermissions.ViewAchFiles),
            Mock.Of<IUpdateModelAccessor>(),
            Mock.Of<IDisplayManager<AchOriginatedFile>>(),
            Mock.Of<IDisplayManager<AchFileRejectViewModel>>(),
            notifier,
            Mock.Of<IClock>(),
            new EchoHtmlLocalizer<AchFilesController>(),
            RecipeRoundTrip.Localizer<AchFilesController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User(userName) } },
        };
}
