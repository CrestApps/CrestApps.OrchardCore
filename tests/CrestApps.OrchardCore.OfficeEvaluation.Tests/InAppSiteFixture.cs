using System.Text.Json.Nodes;
using CrestApps.OrchardCore.OfficeEvaluation.Running;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tests;

/// <summary>
/// A site whose office assistant chats with a model that answers from a script.
/// </summary>
public sealed class InAppSiteFixture : IAsyncLifetime
{
    private ScriptedModel _scripted;

    /// <summary>
    /// Gets or sets what the model answers.
    /// </summary>
    public Func<JsonObject, ScriptedAnswer> Script { get; set; } = _ => new ScriptedAnswer("Nothing to do.");

    /// <summary>
    /// Gets the site.
    /// </summary>
    public OfficeSite Site { get; private set; }

    /// <summary>
    /// Gets the model as the site is told about it.
    /// </summary>
    public OfficeModel Model { get; private set; }

    /// <summary>
    /// Gets the address of the model.
    /// </summary>
    public string ModelAddress => _scripted.Endpoint.ToString().TrimEnd('/');

    /// <summary>
    /// Gets what the site asked the model, in order.
    /// </summary>
    public IReadOnlyList<JsonObject> Requests => _scripted.Requests;

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        // The tests that need the site skip themselves there.
        if (TestDatabase.IsSqlServer)
        {
            return;
        }

        _scripted = await ScriptedModel.StartAsync(request => Script(request));
        Model = new OfficeModel
        {
            Name = "scripted",
            Steps = _scripted.CreateRecipeSteps(),
            Features = ["CrestApps.OrchardCore.OpenAI"],
            Hosts = [_scripted.Endpoint.Authority],
            AnswersAs = [ScriptedModel.ModelName],
        };
        Site = await OfficeSite.StartAsync(typeof(InAppSiteFixture).Assembly, model: Model);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Site is not null)
        {
            await Site.DisposeAsync();
        }

        if (_scripted is not null)
        {
            await _scripted.DisposeAsync();
        }
    }
}
