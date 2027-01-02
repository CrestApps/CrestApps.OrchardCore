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
    private readonly IPayCodeManager _codes;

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
        IPayCodeManager codes,
        IStringLocalizer<PayRunInputService> stringLocalizer)
    {
        _inputs = inputs;
        _runs = runs;
        _codes = codes;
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

        // Who enters pay may not approve it. A call that is not a request of the person, such as one of a chat, has no
        // other trace of who it is.
        input.EnteredById = user?.FindFirstValue(ClaimTypes.NameIdentifier) ?? input.EnteredById;

        if (await FindErrorAsync(run, input, cancellationToken) is { } error)
        {
            return new PayRunInputResult { Error = error };
        }

        await _inputs.CreateAsync(input, cancellationToken);

        return await RecalculateAsync(run, input.StaffMemberId, user, cancellationToken);
    }

    /// <summary>
    /// Leaves someone's hours for a later run, so that the others can be paid now: it enters 0 hours for them.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <param name="staffMemberId">The staff member.</param>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What came of it.</returns>
    public async Task<PayRunInputResult> PayLaterAsync(PayRun run, string staffMemberId, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentException.ThrowIfNullOrEmpty(staffMemberId);

        if ((await ListByRunAsync(run, cancellationToken)).Any(other => other.StaffMemberId == staffMemberId && other.Hours is not null))
        {
            return new PayRunInputResult { Error = S["Hours are entered for this person on the run already. Remove them first."] };
        }

        var code = (await _codes.GetAllAsync(cancellationToken))
            .Where(item => item.Enabled && item.Class == PayCodeClass.Earning && item.Kind == PayCodeKinds.Regular)
            .OrderBy(item => item.Code, StringComparer.Ordinal)
            .FirstOrDefault();

        if (code is null)
        {
            return new PayRunInputResult { Error = S["There is no pay code for regular hours."] };
        }

        var input = await NewAsync(cancellationToken);
        input.StaffMemberId = staffMemberId;
        input.PayCodeId = code.ItemId;
        input.Hours = 0;
        input.Origin = S["Paid in a later run"];

        return await AddAsync(run, input, user, cancellationToken);
    }

    /// <summary>
    /// Says that someone's hours of earlier runs were paid another way, so that no run pays them any more.
    /// </summary>
    /// <param name="run">The run that would pay them.</param>
    /// <param name="staffMemberId">The staff member.</param>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What came of it.</returns>
    public async Task<PayRunInputResult> SettleLeftHoursAsync(PayRun run, string staffMemberId, string leftByRunId, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentException.ThrowIfNullOrEmpty(staffMemberId);

        var settled = await _runs.SettleLeftHoursAsync(run, staffMemberId, leftByRunId, user, cancellationToken);

        return settled.Succeeded
            ? await RecalculateAsync(run, staffMemberId, user, cancellationToken)
            : new PayRunInputResult { Error = string.Join(" ", settled.Errors) };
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

        return await RecalculateAsync(run, input.StaffMemberId, user, cancellationToken);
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

        if (!string.IsNullOrEmpty(input.StaffMemberId) && !await _runs.PaysAsync(run, input.StaffMemberId, cancellationToken))
        {
            return S["This pay run doesn't pay that person: they are not among its people, or on another pay schedule, or their pay profile is not active."];
        }

        var validation = await _inputs.ValidateAsync(input, cancellationToken);

        return validation.Succeeded ? null : string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));
    }

    private async Task<PayRunInputResult> RecalculateAsync(PayRun run, string staffMemberId, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        // An approval is for one calculation, and calculating again takes it back.
        if (run.Status == PayRunStatus.Draft)
        {
            return new PayRunInputResult();
        }

        var calculated = await _runs.CalculateAsync(run, user, [staffMemberId], cancellationToken);

        return new PayRunInputResult { NeedsCalculation = !calculated.Succeeded, Warnings = [.. calculated.Errors] };
    }
}
