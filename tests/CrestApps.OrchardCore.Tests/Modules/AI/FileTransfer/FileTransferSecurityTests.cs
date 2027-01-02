using CrestApps.Core.AI.Ftp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.FileTransfer.Core;
using CrestApps.OrchardCore.AI.FileTransfer.Core.Drivers;
using CrestApps.OrchardCore.AI.FileTransfer.Core.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;

namespace CrestApps.OrchardCore.Tests.Modules.AI.FileTransfer;

/// <summary>
/// SEC-A19: SFTP connections trusted any host key, and an FTP connection could accept any server certificate. The host
/// key check is CrestApps.Core's <c>SftpHostKeys</c>, and the fingerprint field is checked against it in
/// <see cref="SftpHostKeyFingerprintsTests"/>.
/// </summary>
public sealed class FileTransferSecurityTests
{
    [Fact]
    public async Task FtpEditor_RefusesAcceptingAnyCertificate_UnlessTheHostAllowsIt()
    {
        var refused = await ApplyAsync(allowAnyCertificate: false);
        var allowed = await ApplyAsync(allowAnyCertificate: true);

        Assert.False(refused.ModelState.IsValid);
        Assert.True(allowed.ModelState.IsValid);
    }

    private static async Task<TestUpdater> ApplyAsync(bool allowAnyCertificate)
    {
        var updater = new TestUpdater();
        var driver = new TestFtpDriver(Options.Create(new FileTransferHostOptions { AllowAnyFtpCertificate = allowAnyCertificate }));
        var context = new UpdateEditorContext(Mock.Of<global::OrchardCore.DisplayManagement.IShape>(), string.Empty, false, string.Empty, Mock.Of<global::OrchardCore.DisplayManagement.IShapeFactory>(), null, updater);

        await driver.ApplyForTestAsync(context, new FtpConnectionFieldsViewModel { Host = "ftp.example.com", Port = 21, ValidateAnyCertificate = true });

        return updater;
    }

    private sealed class TestFtpDriver : FtpConnectionDisplayDriverBase<FileSource>
    {
        public TestFtpDriver(IOptions<FileTransferHostOptions> hostOptions)
            : base(SecretServices.Create(new EphemeralDataProtectionProvider()), new PassThroughLocalizer(), hostOptions)
        {
        }

        public Task<FtpConnectionMetadata> ApplyForTestAsync(UpdateEditorContext context, FtpConnectionFieldsViewModel model)
            => ApplyConnectionFieldsAsync(context, model, new FileSource(), existing: null);
    }

    private sealed class TestUpdater : IUpdateModel
    {
        public Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary ModelState { get; } = new();

        public Task<bool> TryUpdateModelAsync<TModel>(TModel model) where TModel : class => Task.FromResult(true);

        public Task<bool> TryUpdateModelAsync<TModel>(TModel model, string prefix) where TModel : class => Task.FromResult(true);

        public Task<bool> TryUpdateModelAsync<TModel>(TModel model, string prefix, params System.Linq.Expressions.Expression<Func<TModel, object>>[] includeExpressions) where TModel : class => Task.FromResult(true);

        public bool TryValidateModel(object model) => true;

        public bool TryValidateModel(object model, string prefix) => true;
    }

    private sealed class PassThroughLocalizer : IStringLocalizer
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
