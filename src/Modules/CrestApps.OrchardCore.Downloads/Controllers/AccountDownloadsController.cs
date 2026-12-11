using System.Security.Claims;
using CrestApps.OrchardCore.Downloads.Models;
using CrestApps.OrchardCore.Downloads.Services;
using CrestApps.OrchardCore.Downloads.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Downloads.Controllers;

/// <summary>
/// Everything the signed-in customer can download, from all their paid orders, on the storefront account
/// (<see cref="AccountDownloadService"/>). The list is the <c>AccountDownloads</c> shape, so a theme can override it.
/// </summary>
[Authorize]
public sealed class AccountDownloadsController : Controller
{
    private readonly AccountDownloadService _accountDownloads;
    private readonly DownloadService _downloads;
    private readonly IShapeFactory _shapeFactory;

    public AccountDownloadsController(AccountDownloadService accountDownloads, DownloadService downloads, IShapeFactory shapeFactory)
    {
        _accountDownloads = accountDownloads;
        _downloads = downloads;
        _shapeFactory = shapeFactory;
    }

    [HttpGet("account/downloads", Name = "AccountDownloads")]
    public async Task<IActionResult> Index()
    {
        var downloads = new List<AccountDownloadViewModel>();

        foreach (var download in await _accountDownloads.ListAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted))
        {
            downloads.Add(new AccountDownloadViewModel
            {
                Order = download.Order,
                Entitlement = download.Entitlement,
                Problem = download.Problem,

                // Only a link that works is shown, to the customer the page belongs to.
                Url = download.Problem == DownloadProblem.None ? await _downloads.CreateUrlAsync(download.Entitlement) : null,
            });
        }

        return View(await _shapeFactory.CreateAsync<AccountDownloadsViewModel>("AccountDownloads", model =>
        {
            model.Downloads = downloads;
        }));
    }
}
