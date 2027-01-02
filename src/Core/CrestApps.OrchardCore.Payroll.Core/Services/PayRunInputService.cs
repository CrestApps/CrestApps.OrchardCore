using System.Security.Claims;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Adds and removes what a person enters on a pay run, by the same rules on the run's page and in the assistant. Who may do
/// it is checked before: the permission to prepare the employer's pay runs, and
/// <see cref="IPayProfileService.MayChangePayOfAsync"/> for the person it pays.
/// </summary>
public sealed class PayRunInputService
{
    private readonly IPayRunInputManager _inputs;
    private readonly IPayRunService _runs;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayRunInputService"/> class.
    /// </summary>
    /// <param name="inputs">The inputs.</param>
    /// <param name="runs">The pay run service, which calculates.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PayRunInputService(
        IPayRunInputManager inputs,
        IPayRunService runs,
        IStringLocalizer<PayRunInputService> stringLocalizer)
    {
        _inputs = inputs;
        _runs = runs;
        S = stringLocalizer;
    }

    /// <summary>
    /// Starts an input, to fill in and add to a run.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The input.</returns>
    public async Task<PayRunInput> NewAsync(CancellationToken cancellationToken = default)
        => await _inputs.NewAsync(cancellationToken: cancellationToken);

    /// <summary>
    /// Finds an input of a run.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <param name="inputId">The id of the input.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The input, or <see langword="null"/> when the run has none with the id.</returns>
    public async Task<PayRunInput> FindAsync(PayRun run, string inputId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);

        return !string.IsNullOrEmpty(inputId) && await _inputs.FindByIdAsync(inputId, cancellationToken) is { } input && input.RunId == run.ItemId ? input : null;
    }

    /// <summary>
    /// Lists the inputs of a run.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The inputs.</returns>
    public async Task<IReadOnlyCollection<PayRunInput>> ListByRunAsync(PayRun run, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);

        return await _inputs.ListByRunAsync(run.ItemId, cancellationToken);
    }

    /// <summary>
    /// Adds an input to a run. A run that was calculated is calculated again for the person.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <param name="input">The input, from <see cref="IPayRunInputManager"/>.</param>
    /// <param name="user">Who adds it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why it was not added, or what the new calculation reported.</returns>
    public async Task<PayRunInputResult> AddAsync(PayRun run, PayRunInput input, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(input);

        input.RunId = run.ItemId;

        if (await FindErrorAsync(run, input, cancellationToken) is { } error)
        {
            return new PayRunInputResult { Error = error };
        }

        await _inputs.CreateAsync(input, cancellationToken);

        return new PayRunInputResult { Warnings = await RecalculateAsync(run, input.StaffMemberId, user, cancellationToken) };
    }

    /// <summary>
    /// Removes an input from a run. A run that was calculated is calculated again for the person.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <param name="input">The input.</param>
    /// <param name="user">Who removes it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why it was not removed, or what the new calculation reported.</returns>
    public async Task<PayRunInputResult> RemoveAsync(PayRun run, PayRunInput input, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(input);

        if (!run.IsOpen)
        {
            return new PayRunInputResult { Error = S["The pay run was processed or cancelled; its inputs are kept as they were."] };
        }

        await _inputs.DeleteAsync(input, cancellationToken);

        return new PayRunInputResult { Warnings = await RecalculateAsync(run, input.StaffMemberId, user, cancellationToken) };
    }

    private async Task<string> FindErrorAsync(PayRun run, PayRunInput input, CancellationToken cancellationToken)
    {
        if (!run.IsOpen)
        {
            return S["The pay run was processed or cancelled; it takes no more inputs."];
        }

        if ((input.EarnedFrom is null) != (input.EarnedTo is null) || input.EarnedTo < input.EarnedFrom || input.EarnedTo >= run.PeriodStart)
        {
            return S["Give both days of the weeks the amount was earned in, before the run's period, or neither."];
        }

        if (input.IsNet && input.Amount is not > 0)
        {
            return S["A take-home amount is an amount: the gross is worked out from it."];
        }

        var validation = await _inputs.ValidateAsync(input, cancellationToken);

        return validation.Succeeded ? null : string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));
    }

    private async Task<IReadOnlyList<string>> RecalculateAsync(PayRun run, string staffMemberId, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        // An approval is for one calculation, and calculating again takes it back.
        return run.Status == PayRunStatus.Draft
            ? []
            : [.. (await _runs.CalculateAsync(run, user, [staffMemberId], cancellationToken)).Errors];
    }
}
