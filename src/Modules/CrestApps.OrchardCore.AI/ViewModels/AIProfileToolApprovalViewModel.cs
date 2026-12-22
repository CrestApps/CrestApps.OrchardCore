using CrestApps.Core.AI.Tooling;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.ViewModels;

/// <summary>
/// The view model of the notice that a profile runs some kinds of tools without asking.
/// </summary>
public class AIProfileToolApprovalViewModel
{
    /// <summary>
    /// Gets or sets a value indicating whether those tools ask before each call again.
    /// </summary>
    public bool AskAgain { get; set; }

    /// <summary>
    /// Gets or sets the kinds of tools that run without asking.
    /// </summary>
    [BindNever]
    public IReadOnlyList<AIToolKind> Kinds { get; set; } = [];
}
