using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;

namespace CrestApps.OrchardCore.Core.AdminLists;

/// <summary>
/// The editor the display drivers of <typeparamref name="TModel"/> build, bound to the request. A controller takes this
/// one service instead of the display manager and the update model accessor.
/// </summary>
/// <typeparam name="TModel">The model the drivers edit.</typeparam>
public sealed class ModelEditor<TModel>
    where TModel : class
{
    private readonly IDisplayManager<TModel> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;

    public ModelEditor(IDisplayManager<TModel> displayManager, IUpdateModelAccessor updateModelAccessor)
    {
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
    }

    /// <summary>
    /// Gets what binds the request and keeps its errors, for the rules checked after the editor was read.
    /// </summary>
    public IUpdateModel Updater
        => _updateModelAccessor.ModelUpdater;

    /// <summary>
    /// Builds the editor of the model.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <param name="isNew">Whether the record is being added.</param>
    public async Task<IShape> BuildAsync(TModel model, bool isNew)
        => await _displayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew);

    /// <summary>
    /// Reads the posted editor into the model, and builds it again with what was posted and its errors.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <param name="isNew">Whether the record is being added.</param>
    public async Task<IShape> UpdateAsync(TModel model, bool isNew)
        => await _displayManager.UpdateEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew);
}
