using CrestApps.OrchardCore.Core.Models;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Core.AdminLists;

/// <summary>
/// What an admin list page shows around its rows: the pager and the filters of its toolbar. A controller takes this one
/// service instead of the shape factory and the pager options.
/// </summary>
public sealed class AdminListShapes
{
    private readonly IShapeFactory _shapeFactory;
    private readonly PagerOptions _pagerOptions;

    public AdminListShapes(IShapeFactory shapeFactory, IOptions<PagerOptions> pagerOptions)
    {
        _shapeFactory = shapeFactory;
        _pagerOptions = pagerOptions.Value;
    }

    /// <summary>
    /// Reads the page and the page size asked for, within the site's pager settings.
    /// </summary>
    /// <param name="parameters">What the request asks for.</param>
    public Pager CreatePager(PagerParameters parameters)
        => new(parameters, _pagerOptions);

    /// <summary>
    /// Creates the pager shape.
    /// </summary>
    /// <param name="pager">The pager.</param>
    /// <param name="count">How many rows all the pages have.</param>
    /// <param name="routeData">The filters to keep on the links to the other pages.</param>
    public async Task<IShape> PagerAsync(Pager pager, int count, RouteData routeData)
        => await _shapeFactory.PagerAsync(pager, count, routeData);

    /// <summary>
    /// Creates the filters at the end of the list's toolbar.
    /// </summary>
    /// <param name="listName">The list's name, which names the shape's alternate.</param>
    /// <param name="formId">The id of the form the filters submit.</param>
    /// <param name="filters">The filters, in the order they're shown.</param>
    public async Task<IShape> FiltersAsync(string listName, string formId, params AdminListFilter[] filters)
        => await _shapeFactory.CreateAdminListFiltersAsync(listName, formId, filters);
}
