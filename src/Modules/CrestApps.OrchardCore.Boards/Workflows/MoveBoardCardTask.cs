using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Boards.Workflows;

/// <summary>
/// Moves a card to a column of a board, as the person the workflow runs for, exactly as a drag on the board does: the
/// board's source moves the record through its own rules, and only a record that person may change moves. Its fields
/// are Liquid expressions.
/// </summary>
public sealed class MoveBoardCardTask : TaskActivity<MoveBoardCardTask>
{
    private readonly IBoardService _boards;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoveBoardCardTask"/> class.
    /// </summary>
    public MoveBoardCardTask(
        IBoardService boards,
        IHttpContextAccessor httpContextAccessor,
        IWorkflowExpressionEvaluator expressionEvaluator,
        IStringLocalizer<MoveBoardCardTask> stringLocalizer)
    {
        _boards = boards;
        _httpContextAccessor = httpContextAccessor;
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Move Board Card"];

    /// <inheritdoc />
    public override LocalizedString Category => S["Boards"];

    /// <summary>
    /// Gets or sets the board's id (Liquid).
    /// </summary>
    public string BoardId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the record's id in the board's source (Liquid).
    /// </summary>
    public string CardId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the column's id or name (Liquid).
    /// </summary>
    public string Column
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the status to move to when the column has several; empty takes the column's default (Liquid).
    /// </summary>
    public string StatusId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc />
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Unchanged"]), new Outcome(S["Failed"])];

    /// <inheritdoc />
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        if (user is null
            || await EvaluateAsync(BoardId, workflowContext) is not { } boardId
            || await _boards.FindVisibleAsync(user, boardId) is not { } board)
        {
            workflowContext.LastResult = S["The board wasn't found, or the person the workflow runs for may not open it."].Value;

            return Outcome("Failed");
        }

        var columnText = await EvaluateAsync(Column, workflowContext);
        var column = board.Columns.FirstOrDefault(item => string.Equals(item.Id, columnText, StringComparison.Ordinal))
            ?? board.Columns.FirstOrDefault(item => string.Equals(item.Name, columnText, StringComparison.OrdinalIgnoreCase));

        if (column is null)
        {
            workflowContext.LastResult = S["The board {0} has no column {1}.", board.Name, columnText ?? string.Empty].Value;

            return Outcome("Failed");
        }

        var result = await _boards.MoveAsync(user, board, new BoardMove
        {
            CardId = await EvaluateAsync(CardId, workflowContext),
            ColumnId = column.Id,
            StatusId = await EvaluateAsync(StatusId, workflowContext),
        });

        if (result.NeedsChoice)
        {
            workflowContext.LastResult = S["The column {0} has several statuses and no default; give the status to move to.", column.Name].Value;

            return Outcome("Failed");
        }

        if (!result.Succeeded)
        {
            workflowContext.LastResult = string.Join(" ", result.Errors);

            return Outcome("Failed");
        }

        workflowContext.LastResult = string.Join(" ", result.Warnings);

        return Outcome(result.Changed ? "Done" : "Unchanged");
    }

    private async Task<string> EvaluateAsync(string expression, WorkflowExecutionContext workflowContext)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return null;
        }

        var value = (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(expression), workflowContext, null))?.Trim();

        return string.IsNullOrEmpty(value) ? null : value;
    }
}

/// <summary>
/// The editor of <see cref="MoveBoardCardTask"/>.
/// </summary>
public sealed class MoveBoardCardTaskDisplayDriver : ActivityDisplayDriver<MoveBoardCardTask, MoveBoardCardTaskViewModel>
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<MoveBoardCardTaskDisplayDriver>("Settings");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoveBoardCardTaskDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MoveBoardCardTaskDisplayDriver(IStringLocalizer<MoveBoardCardTaskDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(MoveBoardCardTask activity, BuildEditorContext context)
        => Initialize<MoveBoardCardTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc />
    protected override void EditActivity(MoveBoardCardTask activity, MoveBoardCardTaskViewModel model)
    {
        model.BoardId = activity.BoardId;
        model.CardId = activity.CardId;
        model.Column = activity.Column;
        model.StatusId = activity.StatusId;
    }

    /// <inheritdoc />
    protected override void UpdateActivity(MoveBoardCardTaskViewModel model, MoveBoardCardTask activity)
    {
        activity.BoardId = model.BoardId?.Trim();
        activity.CardId = model.CardId?.Trim();
        activity.Column = model.Column?.Trim();
        activity.StatusId = model.StatusId?.Trim();
    }
}

/// <summary>
/// The Liquid fields of <see cref="MoveBoardCardTask"/>.
/// </summary>
public class MoveBoardCardTaskViewModel
{
    /// <summary>
    /// Gets or sets the board's id.
    /// </summary>
    public string BoardId { get; set; }

    /// <summary>
    /// Gets or sets the record's id.
    /// </summary>
    public string CardId { get; set; }

    /// <summary>
    /// Gets or sets the column's id or name.
    /// </summary>
    public string Column { get; set; }

    /// <summary>
    /// Gets or sets the status.
    /// </summary>
    public string StatusId { get; set; }
}
