using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Chat.ViewModels;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Chat.Drivers;

/// <summary>
/// Display driver for the AI profile template post session shape.
/// </summary>
public sealed class AIProfileTemplatePostSessionDisplayDriver : DisplayDriver<AIProfileTemplate>
{
    private static readonly LocalizationSource _dataProcessingAndMetricsSource = LocalizationSource.Create<AIProfileTemplatePostSessionDisplayDriver>("Data processing and metrics");
    private static readonly LocalizationSource _postSessionProcessingSource = LocalizationSource.Create<AIProfileTemplatePostSessionDisplayDriver>("Post-session processing");

    private readonly AIToolDefinitionOptions _toolDefinitions;
    private readonly IAIToolAccessEvaluator _toolAccessEvaluator;

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAIToolInstanceAccessor _instanceAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileTemplatePostSessionDisplayDriver"/> class.
    /// </summary>
    /// <param name="toolDefinitions">The tool definitions.</param>
    /// <param name="toolAccessEvaluator">The evaluator used to check tool access permissions.</param>
    /// <param name="httpContextAccessor">The http context accessor.</param>
    /// <param name="instanceAccessor">The accessor used to resolve the tool instances the current user may assign.</param>
    /// <param name="authorizationService">The authorization service, to tell who may remove unavailable tools.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfileTemplatePostSessionDisplayDriver(
        IOptions<AIToolDefinitionOptions> toolDefinitions,
        IAIToolAccessEvaluator toolAccessEvaluator,
        IHttpContextAccessor httpContextAccessor,
        IAIToolInstanceAccessor instanceAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<AIProfileTemplatePostSessionDisplayDriver> stringLocalizer)
    {
        _toolDefinitions = toolDefinitions.Value;
        _toolAccessEvaluator = toolAccessEvaluator;
        _httpContextAccessor = httpContextAccessor;
        _instanceAccessor = instanceAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(AIProfileTemplate template, BuildEditorContext context)
    {
        var user = _httpContextAccessor.HttpContext?.User;
        var accessibleTools = await _toolAccessEvaluator.GetPickableToolsAsync(user, _toolDefinitions);
        var accessibleInstances = await _instanceAccessor.GetAccessibleInstancesAsync();
        var instanceNames = await _instanceAccessor.GetInstanceNamesAsync();
        var canRemoveUnavailable = await _authorizationService.MayRemoveUnavailableToolsAsync(user);

        return Initialize<AIProfilePostSessionViewModel>("AIProfilePostSession_Edit", model =>
        {
            var settings = template.GetOrCreate<AIProfilePostSessionSettings>();

            model.EnablePostSessionProcessing = settings.EnablePostSessionProcessing;
            model.Tasks = settings.PostSessionTasks
            .Select(t => new PostSessionTaskViewModel
            {
                Name = t.Name,
                Type = t.Type,
                Instructions = t.Instructions,
                AllowMultipleValues = t.AllowMultipleValues,
                Options = t.Options
            .Select(o => new PostSessionTaskOptionViewModel
            {
                Value = o.Value,
                Description = o.Description,
            })
        .ToList(),
            })
            .ToList();

            if (accessibleTools.Count > 0)
            {
                var selectedToolNames = AIToolPickerSelection.GetTicked(settings.ToolNames, _toolDefinitions);

                model.PostSessionTools = accessibleTools
                    .GroupBy(tool => tool.Value.Category ?? S["Miscellaneous"])
                    .OrderBy(group => group.Key)
                    .ToDictionary(group => group.Key, group => group.Select(entry => new PostSessionToolEntry
                    {
                        ItemId = entry.Key,
                        DisplayText = entry.Value.Title,
                        Description = entry.Value.Description,
                        IsSelected = selectedToolNames.Contains(entry.Key),
                    }).OrderBy(entry => entry.DisplayText).ToArray());
            }

            if (accessibleInstances.Count > 0)
            {
                var selectedInstanceNames = settings.ToolInstanceNames ?? [];

                model.PostSessionToolInstances = accessibleInstances
                    .Select(instance => new PostSessionToolInstanceEntry
                    {
                        Name = instance.Name,
                        Description = instance.Description,
                        IsSelected = selectedInstanceNames.Contains(instance.Name, StringComparer.OrdinalIgnoreCase),
                    })
                    .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                    .ToArray();
            }

            // The tools and instances someone with more access chose are shown, and the user can't change them.
            model.KeptTools = AIToolPickerSelection.GetKeptEntries(
                settings.ToolNames,
                accessibleTools.Keys,
                _toolDefinitions.GetSelectableToolNames(),
                _toolDefinitions);
            model.KeptToolInstanceNames = AIToolPickerSelection.GetKept(
                settings.ToolInstanceNames,
                accessibleInstances.Select(instance => instance.Name),
                instanceNames);
            model.UnavailableToolNames = AIToolPickerSelection.GetUnavailableTools(settings.ToolNames, _toolDefinitions);
            model.CanRemoveUnavailableTools = canRemoveUnavailable;
        }).Location(l => l.Zone("Content", "10").Tab(_dataProcessingAndMetricsSource, "10").Card(_postSessionProcessingSource, "10"))
        .RenderWhen(() => Task.FromResult(template.Source == AITemplateSources.Profile));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProfileTemplate template, UpdateEditorContext context)
    {
        if (template.Source != AITemplateSources.Profile)
        {
            return null;
        }

        var model = new AIProfilePostSessionViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var tasks = model.Tasks?.Where(t => !string.IsNullOrWhiteSpace(t.Name)).ToList() ?? [];

        if (model.EnablePostSessionProcessing)
        {
            if (tasks.Count == 0)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.Tasks), S["At least one post-session task is required when post-session processing is enabled."]);
            }

            var duplicateNames = tasks
                .GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            foreach (var duplicate in duplicateNames)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.Tasks), S["Duplicate task name: '{0}'. Names must be unique.", duplicate]);
            }

            foreach (var task in tasks)
            {
                if (!IsValidKey(task.Name))
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(model.Tasks), S["Task name '{0}' is invalid. Only alphanumeric characters and underscores are allowed.", task.Name]);
                }

                task.Options = task.Options?.Where(o => !string.IsNullOrWhiteSpace(o.Value)).ToList() ?? [];

                if (task.Type == PostSessionTaskType.PredefinedOptions)
                {
                    if (task.Options.Count == 0)
                    {
                        context.Updater.ModelState.AddModelError(Prefix, nameof(model.Tasks), S["Task '{0}' requires at least one option when using 'Predefined options' type.", task.Name]);
                    }

                    var duplicateOptions = task.Options
                        .GroupBy(o => o.Value, StringComparer.OrdinalIgnoreCase)
                        .Where(g => g.Count() > 1)
                        .Select(g => g.Key)
                        .ToList();

                    foreach (var duplicate in duplicateOptions)
                    {
                        context.Updater.ModelState.AddModelError(Prefix, nameof(model.Tasks), S["Duplicate option value '{0}' in task '{1}'. Option values must be unique.", duplicate, task.Name]);
                    }
                }
            }
        }

        var postSessionSettings = template.GetOrCreate<AIProfilePostSessionSettings>();

        // A user changes only the tools they may pick; the ones someone with more access chose stay.
        var user = _httpContextAccessor.HttpContext?.User;
        var toolNames = AIToolPickerSelection.MergeTools(
            model.GetSelectedPostSessionToolNames(),
            postSessionSettings.ToolNames,
            (await _toolAccessEvaluator.GetPickableToolsAsync(user, _toolDefinitions)).Keys,
            _toolDefinitions,
            await _authorizationService.MayRemoveUnavailableToolsAsync(user));
        var toolInstanceNames = await GetSelectedInstanceNamesAsync(model, postSessionSettings.ToolInstanceNames);
        postSessionSettings.EnablePostSessionProcessing = model.EnablePostSessionProcessing;
        postSessionSettings.ToolNames = toolNames;
        postSessionSettings.ToolInstanceNames = toolInstanceNames;
        postSessionSettings.PostSessionTasks = tasks.Select(t => new PostSessionTask
        {
            Name = t.Name,
            Type = t.Type,
            Instructions = t.Instructions,
            AllowMultipleValues = t.AllowMultipleValues,
            Options = t.Type == PostSessionTaskType.PredefinedOptions
            ? t.Options.Select(o => new PostSessionTaskOption
            {
                Value = o.Value,
                Description = o.Description,
            }).ToList()
            : [],
        }).ToList();

        template.Put(postSessionSettings);

        return await EditAsync(template, context);
    }

    // A user changes only the instances they may pick; the ones someone with more access chose stay.
    private async Task<string[]> GetSelectedInstanceNamesAsync(AIProfilePostSessionViewModel model, string[] saved)
    {
        var selectedNames = model.PostSessionToolInstances?
            .Where(entry => entry.IsSelected)
            .Select(entry => entry.Name);

        var accessibleInstances = await _instanceAccessor.GetAccessibleInstancesAsync();

        return AIToolPickerSelection.Merge(
            selectedNames,
            saved,
            accessibleInstances.Select(instance => instance.Name),
            await _instanceAccessor.GetInstanceNamesAsync());
    }


    private static bool IsValidKey(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        foreach (var c in name)
        {
            if (!char.IsLetterOrDigit(c) && c != '_')
            {
                return false;
            }
        }

        return true;
    }
}
