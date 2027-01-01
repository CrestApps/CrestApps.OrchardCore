namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// A picture of a starter design, chosen from the media library.
/// </summary>
/// <param name="Id">The identifier of the field.</param>
/// <param name="Name">The name the field is posted with.</param>
/// <param name="Path">The path of the picture, if any.</param>
public sealed record StarterDesignPictureViewModel(string Id, string Name, string Path);
