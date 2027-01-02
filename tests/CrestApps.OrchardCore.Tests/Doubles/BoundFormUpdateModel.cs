using System.Globalization;
using System.Linq.Expressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;

namespace CrestApps.OrchardCore.Tests.Doubles;

/// <summary>
/// Binds an editor's view models from posted fields with MVC's own model binding, so a test sees what a field's name
/// does. <see cref="PostedFormUpdateModel"/> copies a prepared view model instead, which hides two fields that are
/// posted under one name.
/// </summary>
internal sealed class BoundFormUpdateModel : IUpdateModel
{
    private readonly FormController _controller;
    private readonly FormValueProvider _valueProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="BoundFormUpdateModel"/> class.
    /// </summary>
    /// <param name="fields">The posted fields, in the order the page renders them. A name may come more than once.</param>
    public BoundFormUpdateModel(params (string Name, string Value)[] fields)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMvcCore().AddDataAnnotations();

        _controller = new FormController
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() },
            },
        };

        var form = fields
            .GroupBy(field => field.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => new StringValues([.. group.Select(field => field.Value)]), StringComparer.OrdinalIgnoreCase);

        _valueProvider = new FormValueProvider(BindingSource.Form, new FormCollection(form), CultureInfo.InvariantCulture);
    }

    public ModelStateDictionary ModelState => _controller.ModelState;

    /// <summary>
    /// Builds the context a driver updates in, posting <paramref name="fields"/>.
    /// </summary>
    /// <param name="fields">The posted fields, in the order the page renders them.</param>
    /// <returns>The update context.</returns>
    public static UpdateEditorContext CreateContext(params (string Name, string Value)[] fields)
        => new(
            Mock.Of<IShape>(),
            groupId: string.Empty,
            isNew: false,
            htmlFieldPrefix: string.Empty,
            Mock.Of<IShapeFactory>(),
            layout: null,
            new BoundFormUpdateModel(fields));

    /// <summary>
    /// Builds the context a driver updates a new record in, posting <paramref name="fields"/>.
    /// </summary>
    /// <param name="fields">The posted fields, in the order the page renders them.</param>
    /// <returns>The update context.</returns>
    public static UpdateEditorContext CreateNewContext(params (string Name, string Value)[] fields)
        => new(
            Mock.Of<IShape>(),
            groupId: string.Empty,
            isNew: true,
            htmlFieldPrefix: string.Empty,
            Mock.Of<IShapeFactory>(),
            layout: null,
            new BoundFormUpdateModel(fields));

    public Task<bool> TryUpdateModelAsync<TModel>(TModel model)
        where TModel : class
        => TryUpdateModelAsync(model, string.Empty);

    public Task<bool> TryUpdateModelAsync<TModel>(TModel model, string prefix)
        where TModel : class
        => _controller.TryUpdateModelAsync(model, prefix, _valueProvider);

    public Task<bool> TryUpdateModelAsync<TModel>(TModel model, string prefix, params Expression<Func<TModel, object>>[] includeExpressions)
        where TModel : class
        => _controller.TryUpdateModelAsync(model, prefix, _valueProvider, includeExpressions);

    public bool TryValidateModel(object model)
        => _controller.TryValidateModel(model);

    public bool TryValidateModel(object model, string prefix)
        => _controller.TryValidateModel(model, prefix);

    private sealed class FormController : ControllerBase
    {
    }
}
