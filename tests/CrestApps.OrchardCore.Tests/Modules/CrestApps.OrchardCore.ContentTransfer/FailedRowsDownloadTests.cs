using System.Text;
using CrestApps.OrchardCore.ContentTransfer.Controllers;
using CrestApps.OrchardCore.ContentTransfer.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Tests.Modules.ContentTransfer;

/// <summary>
/// The file with an import's failed rows is read again from the file it imported, under the limits the site has now (#1800).
/// </summary>
public sealed class FailedRowsDownloadTests
{
    [Fact]
    public async Task TheFailedRows_AreDownloadedWithTheirErrors()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var notifier = new Mock<INotifier>();

        // Act
        var result = await DownloadAsync(harness, notifier.Object);

        // Assert
        var file = Assert.IsType<FileStreamResult>(result);
        using var reader = new StreamReader(file.FileStream, Encoding.UTF8);
        Assert.Equal(["Row 02,It failed"], (await reader.ReadToEndAsync(TestContext.Current.CancellationToken)).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Skip(1));
        notifier.VerifyNoOtherCalls();
    }

    // A column of the file's own may have the same name.
    [Fact]
    public async Task TheErrors_HaveAColumnOfTheirOwn()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync(header: "Title,Errors", rows: ["Row 01,Theirs", "Row 02,Theirs"]);

        // Act
        var result = await DownloadAsync(harness, Mock.Of<INotifier>());

        // Assert
        using var reader = new StreamReader(Assert.IsType<FileStreamResult>(result).FileStream, Encoding.UTF8);
        Assert.Equal(["Title,Errors,Errors", "Row 02,Theirs,It failed"], (await reader.ReadToEndAsync(TestContext.Current.CancellationToken)).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    [Fact]
    public async Task AFileOverALimitTheSiteHasNow_IsExplained_InsteadOfFailingTheRequest()
    {
        // Arrange: the file was imported when the site allowed its three rows.
        await using var harness = await CreateHarnessAsync(options => options.MaxCsvRows = 2);
        var notifier = new Mock<INotifier>();

        // Act
        var result = await DownloadAsync(harness, notifier.Object);

        // Assert
        Assert.Equal(nameof(AdminController.List), Assert.IsType<RedirectToActionResult>(result).ActionName);
        notifier.Verify(notifier => notifier.AddAsync(NotifyType.Error, It.Is<LocalizedHtmlString>(message => message.Value.Contains("The failed rows can't be read", StringComparison.Ordinal))), Times.Once);
    }

    private static Task<ImportRunHarness> CreateHarnessAsync(Action<ContentImportOptions> configure = null, string header = "Title", string[] rows = null)
        => ImportRunHarness.CreateAsync(
            rows ?? ["Row 01", "Row 02", "Row 03"],
            batchSize: 10,
            services => services.Configure<ContentImportOptions>(options => configure?.Invoke(options)),
            part =>
            {
                part.Errors = [2];
                part.ErrorMessages = new Dictionary<int, string> { [2] = "It failed" };
            },
            header);

    private static Task<IActionResult> DownloadAsync(ImportRunHarness harness, INotifier notifier)
        => harness.InScopeAsync(services =>
        {
            var authorization = new Mock<IAuthorizationService>();
            authorization
                .Setup(service => service.AuthorizeAsync(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
                .ReturnsAsync(AuthorizationResult.Success());
            var localizer = new Mock<IHtmlLocalizer<AdminController>>();
            localizer
                .Setup(html => html[It.IsAny<string>()])
                .Returns((string name) => new LocalizedHtmlString(name, name));

            // The action uses only these and what the import does; the controller's other services stay empty.
            object[] given = [authorization.Object, localizer.Object, notifier];
            var arguments = typeof(AdminController).GetConstructors().Single().GetParameters()
                .Select(parameter => given.FirstOrDefault(parameter.ParameterType.IsInstanceOfType)
                    ?? services.GetService(parameter.ParameterType)
                    ?? ((Mock)Activator.CreateInstance(typeof(Mock<>).MakeGenericType(parameter.ParameterType))).Object)
                .ToArray();
            var controller = (AdminController)Activator.CreateInstance(typeof(AdminController), arguments);
            controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = services } };
            controller.Url = Mock.Of<IUrlHelper>();

            return controller.DownloadErrors(ImportRunHarness.EntryId);
        });
}
