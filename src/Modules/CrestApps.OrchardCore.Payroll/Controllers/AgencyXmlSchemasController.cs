using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Controllers;

/// <summary>
/// Payroll &gt; Management &gt; File schemas: the XSD files of Service Canada and the CRA an administrator downloaded
/// from them. With one, a file made for the agency is checked before it can be downloaded.
/// </summary>
[Admin]
[Feature(PayrollConstants.Features.Canada)]
public sealed class AgencyXmlSchemasController : Controller
{
    private const int MostFiles = 30;
    private const long LargestFile = 2 * 1024 * 1024;

    private readonly IAgencyXmlSchemaService _schemas;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    public AgencyXmlSchemasController(IAgencyXmlSchemaService schemas, IAuthorizationService authorizationService, INotifier notifier, IHtmlLocalizer<AgencyXmlSchemasController> htmlLocalizer)
    {
        _schemas = schemas;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    [Admin("payroll/file-schemas", "PayrollAgencyXmlSchemas")]
    public async Task<IActionResult> Index()
    {
        if (!await _authorizationService.AuthorizeAsync(User, PayrollPermissions.ManagePayrollSettings))
        {
            return Forbid();
        }

        return View(new AgencyXmlSchemasViewModel
        {
            RoeNames = [.. (await _schemas.GetAsync(AgencyXmlSchemaKinds.RecordOfEmployment, HttpContext.RequestAborted)).Select(file => file.Name)],
            T4Names = [.. (await _schemas.GetAsync(AgencyXmlSchemaKinds.T4, HttpContext.RequestAborted)).Select(file => file.Name)],
        });
    }

    [HttpPost]
    [ActionName(nameof(Index))]
    [Admin("payroll/file-schemas", "PayrollAgencyXmlSchemas")]
    public async Task<IActionResult> IndexPost(AgencyXmlSchemasViewModel model, string remove)
    {
        if (!await _authorizationService.AuthorizeAsync(User, PayrollPermissions.ManagePayrollSettings))
        {
            return Forbid();
        }

        if (remove is AgencyXmlSchemaKinds.RecordOfEmployment or AgencyXmlSchemaKinds.T4)
        {
            await _schemas.SetAsync(remove, [], HttpContext.RequestAborted);
            await _notifier.SuccessAsync(H["The schema has been removed. Files are made without checking them."]);

            return RedirectToAction(nameof(Index));
        }

        if (model.RoeFiles is not { Count: > 0 } && model.T4Files is not { Count: > 0 })
        {
            await _notifier.WarningAsync(H["Choose the .xsd files to keep first."]);

            return RedirectToAction(nameof(Index));
        }

        await KeepAsync(AgencyXmlSchemaKinds.RecordOfEmployment, model.RoeFiles);
        await KeepAsync(AgencyXmlSchemaKinds.T4, model.T4Files);

        return RedirectToAction(nameof(Index));
    }

    private async Task KeepAsync(string kind, IFormFileCollection files)
    {
        if (files is not { Count: > 0 })
        {
            return;
        }

        if (files.Count > MostFiles || files.Any(file => file.Length > LargestFile || !file.FileName.EndsWith(".xsd", StringComparison.OrdinalIgnoreCase)))
        {
            await _notifier.ErrorAsync(H["Choose up to {0} files of the type .xsd, each smaller than 2 MB.", MostFiles]);

            return;
        }

        var kept = new List<AgencyXmlSchemaFile>();

        foreach (var file in files)
        {
            using var reader = new StreamReader(file.OpenReadStream());

            kept.Add(new AgencyXmlSchemaFile { Name = Path.GetFileName(file.FileName), Content = await reader.ReadToEndAsync(HttpContext.RequestAborted) });
        }

        if (await _schemas.SetAsync(kind, kept, HttpContext.RequestAborted) is { Count: > 0 } problems)
        {
            await _notifier.ErrorAsync(H["The files aren't a schema that works, so nothing was kept: {0}", problems[0]]);

            return;
        }

        await _notifier.SuccessAsync(H["The schema has been kept. Files made from now on are checked against it."]);
    }
}
