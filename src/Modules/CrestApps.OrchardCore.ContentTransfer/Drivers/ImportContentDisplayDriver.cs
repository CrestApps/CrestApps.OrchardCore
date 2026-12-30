using System.Security.Claims;
using CrestApps.OrchardCore.ContentTransfer.BackgroundTasks;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.ContentTransfer.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Entities;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.ContentTransfer.Drivers;

public sealed class ImportContentDisplayDriver : DisplayDriver<ImportContent>
{
    private static readonly LocalizationSource _fileSource = LocalizationSource.Create<ImportContentDisplayDriver>("File");
    private static readonly LocalizationSource _optionsSource = LocalizationSource.Create<ImportContentDisplayDriver>("Options");

    private readonly IReadOnlyList<IContentTransferFileFormatProvider> _formatProviders;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public ImportContentDisplayDriver(
        IEnumerable<IContentTransferFileFormatProvider> formatProviders,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<ImportContentDisplayDriver> stringLocalizer)
    {
        _formatProviders = formatProviders
            .OrderBy(provider => provider.FileExtension, StringComparer.OrdinalIgnoreCase)
            .ToList();
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> EditAsync(ImportContent model, BuildEditorContext context)
        => Task.FromResult<IDisplayResult>(Combine(
            Initialize<ContentImportViewModel>("ImportContentFile_Edit", viewModel => FillValues(viewModel, model))
                .Location(l => l.Zone("Content", "1").Card(_fileSource, "10")),
            Initialize<ContentImportViewModel>("ImportContentOptions_Edit", viewModel => FillValues(viewModel, model))
                .Location(l => l.Zone("Content", "2").Card(_optionsSource, "20"))
                .RenderWhen(() => Task.FromResult(model.IsContentType))));

    private void FillValues(ContentImportViewModel viewModel, ImportContent model)
    {
        var options = model.GetOrCreate<ImportContentOptionsPart>();

        viewModel.File = model.File;
        viewModel.PublishImportedContent = options.PublishImportedContent;
        viewModel.AcceptedFileTypes = string.Join(',', AllowedExtensions(model));
        viewModel.ShowContentOptions = model.IsContentType;
    }

    public override async Task<IDisplayResult> UpdateAsync(ImportContent model, UpdateEditorContext context)
    {
        var viewModel = new ContentImportViewModel();

        if (await context.Updater.TryUpdateModelAsync(viewModel, Prefix))
        {
            var allowedExtensions = AllowedExtensions(model);

            if (viewModel.File?.Length == 0)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(viewModel.File), S["File is required."]);
            }
            else if (allowedExtensions.Count == 0)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(viewModel.File), S["No import file formats are currently enabled."]);
            }
            else
            {
                var extension = Path.GetExtension(viewModel.File.FileName);

                if (!allowedExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
                {
                    context.Updater.ModelState.AddModelError(
                        Prefix,
                        nameof(viewModel.File),
                        S["Only the enabled file formats are supported: {0}.", string.Join(", ", allowedExtensions)]);
                }

                model.File = viewModel.File;
            }

            model.Alter<ImportContentOptionsPart>(options =>
            {
                options.PublishImportedContent = viewModel.PublishImportedContent;
            });

            // "Publish imported content" comes from the form, so it is accepted only from someone who may publish the
            // type; the background import checks each row again as it saves it (review 4).
            if (viewModel.PublishImportedContent && model.IsContentType && !await MayPublishAsync(model.ContentTypeName))
            {
                context.Updater.ModelState.AddModelError(
                    Prefix,
                    nameof(viewModel.PublishImportedContent),
                    S["You may not publish this content type. Clear \"Publish imported content\" to import the items as drafts."]);
            }
        }

        return await EditAsync(model, context);
    }

    private Task<bool> MayPublishAsync(string contentType)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        return user is null
            ? Task.FromResult(false)
            : ImportItemAuthorization.MayPublishTypeAsync(_authorizationService, user, contentType, user.FindFirstValue(ClaimTypes.NameIdentifier));
    }

    // A format may import some content types only, such as a package of questions.
    private List<string> AllowedExtensions(ImportContent model)
        => _formatProviders
            .Where(provider => string.IsNullOrEmpty(model.ContentTypeName) || provider.CanImport(model.ContentTypeName))
            .Select(provider => provider.FileExtension)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
}
