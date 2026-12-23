namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// The file header record (type 1): who sends the file to whom, and when.
/// </summary>
public sealed class AchFileHeader
{
    /// <summary>
    /// Gets or sets the priority code, always 01.
    /// </summary>
    public string PriorityCode { get; set; } = "01";

    /// <summary>
    /// Gets or sets the routing number of the bank that receives the file, nine digits.
    /// </summary>
    public string ImmediateDestination { get; set; }

    /// <summary>
    /// Gets or sets the origin the bank gave the originator, ten characters.
    /// </summary>
    public string ImmediateOrigin { get; set; }

    /// <summary>
    /// Gets or sets the date the file was made.
    /// </summary>
    public DateOnly CreationDate { get; set; }

    /// <summary>
    /// Gets or sets the time the file was made, or <see langword="null"/> when the file does not give one.
    /// </summary>
    public TimeOnly? CreationTime { get; set; }

    /// <summary>
    /// Gets or sets the file id modifier, which tells apart the files of one day.
    /// </summary>
    public char FileIdModifier { get; set; } = 'A';

    /// <summary>
    /// Gets or sets the name of the bank that receives the file.
    /// </summary>
    public string ImmediateDestinationName { get; set; }

    /// <summary>
    /// Gets or sets the origin's name.
    /// </summary>
    public string ImmediateOriginName { get; set; }

    /// <summary>
    /// Gets or sets the reference code of the file.
    /// </summary>
    public string ReferenceCode { get; set; }
}
