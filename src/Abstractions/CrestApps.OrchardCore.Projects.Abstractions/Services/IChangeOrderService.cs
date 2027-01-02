using System.Security.Claims;
using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// The life cycle of change orders: submitted to Approvals, approved or rejected, and applied to the budget once.
/// </summary>
/// <remarks>
/// Nobody decides their own figures: <see cref="ApproveAsync"/> and <see cref="RejectAsync"/> refuse the person who wrote
/// the change order, who last changed its effort or amount, or who submitted it. The rule lives here, so every caller (a
/// page, the customer's portal, Approvals, an API) is held to it, provided it passes the id of the person who decides. The
/// service doesn't check permissions: a caller checks first that the person may decide change orders of the project.
/// </remarks>
public interface IChangeOrderService
{
    /// <summary>
    /// Creates a change order of a project.
    /// </summary>
    /// <param name="changeOrder">The new change order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change order, or why it was refused.</returns>
    Task<ProjectResult<ChangeOrder>> CreateAsync(ChangeOrder changeOrder, CancellationToken cancellationToken = default);

    /// <summary>
    /// Submits a draft change order for approval. It is refused, and stays a draft, while an
    /// <see cref="IChangeOrderSubmitCheck"/> holds it, such as when its approval policy leaves nobody to decide it.
    /// </summary>
    /// <param name="changeOrderId">The change order.</param>
    /// <param name="requester">Who submits it, who then never decides it, or <see langword="null"/> when a workflow does.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change order, or why it was refused.</returns>
    Task<ProjectResult<ChangeOrder>> SubmitAsync(string changeOrderId, ClaimsPrincipal requester, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds why a submitted change order can't be decided by a person now: something else decides it first, such as a
    /// pending approval request, or the person wrote it, last changed its figures or submitted it. A page asks before it
    /// offers the decision; <see cref="ApproveAsync"/> and <see cref="RejectAsync"/> refuse for the same reasons.
    /// </summary>
    /// <param name="changeOrder">The change order.</param>
    /// <param name="userId">The person, or <see langword="null"/> when nobody is asking for themselves.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why, or <see langword="null"/> when nothing holds the decision.</returns>
    Task<string> GetDecisionBlockerAsync(ChangeOrder changeOrder, string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes a submitted change order back to a draft, such as when its approval request is withdrawn.
    /// </summary>
    /// <param name="changeOrderId">The change order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change order, or why it was refused.</returns>
    Task<ProjectResult<ChangeOrder>> WithdrawAsync(string changeOrderId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Approves a submitted change order and applies it to the project's budget. Refused while something else decides it,
    /// and to the person who wrote it, last changed its figures or submitted it.
    /// </summary>
    /// <param name="changeOrderId">The change order.</param>
    /// <param name="userId">The user id of the person who approves it. Pass <see langword="null"/> only when no person
    /// does, such as a workflow: the rule against approving one's own figures can't be checked then.</param>
    /// <param name="actor">The name kept as who approved it.</param>
    /// <param name="note">The approver's note.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change order, or why it was refused.</returns>
    Task<ProjectResult<ChangeOrder>> ApproveAsync(string changeOrderId, string userId, string actor, string note, CancellationToken cancellationToken = default);

    /// <summary>
    /// Rejects a submitted change order. Refused as <see cref="ApproveAsync"/> is.
    /// </summary>
    /// <param name="changeOrderId">The change order.</param>
    /// <param name="userId">The user id of the person who rejects it, or <see langword="null"/> only when no person
    /// does, such as a workflow.</param>
    /// <param name="actor">The name kept as who rejected it.</param>
    /// <param name="note">Why.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change order, or why it was refused.</returns>
    Task<ProjectResult<ChangeOrder>> RejectAsync(string changeOrderId, string userId, string actor, string note, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the change orders of a project, newest first.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change orders.</returns>
    Task<IReadOnlyList<ChangeOrder>> ListAsync(string projectId, CancellationToken cancellationToken = default);
}
