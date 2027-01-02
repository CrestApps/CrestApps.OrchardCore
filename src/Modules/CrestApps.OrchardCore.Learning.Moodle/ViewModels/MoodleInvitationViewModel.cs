using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Invitations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// The page that writes a wave of invitations.
/// </summary>
public class MoodleInvitationViewModel
{
    /// <summary>
    /// Gets or sets the move.
    /// </summary>
    public MoodleSource Source { get; set; }

    /// <summary>
    /// Gets or sets what the site can do for the people.
    /// </summary>
    public MoodleInvitationState State { get; set; }

    /// <summary>
    /// Gets or sets the editor.
    /// </summary>
    [BindNever]
    public IShape Editor { get; set; }
}
