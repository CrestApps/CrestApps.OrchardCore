namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// What a Nacha file holds, for <see cref="Services.IAchFileWriter"/>: who sends it to whom, when, and its batches.
/// </summary>
public sealed class AchFileRequest
{
    /// <summary>
    /// Gets or sets the routing number of the bank that receives the file, nine digits; usually the originating bank.
    /// </summary>
    public string ImmediateDestination { get; set; }

    /// <summary>
    /// Gets or sets the name of the bank that receives the file, twenty-three characters at most.
    /// </summary>
    public string ImmediateDestinationName { get; set; }

    /// <summary>
    /// Gets or sets the origin the bank gave the originator, ten characters at most, often its tax id with a leading 1.
    /// </summary>
    public string ImmediateOrigin { get; set; }

    /// <summary>
    /// Gets or sets the origin's name, twenty-three characters at most.
    /// </summary>
    public string ImmediateOriginName { get; set; }

    /// <summary>
    /// Gets or sets when the file is made, in the originator's time zone.
    /// </summary>
    public DateTime CreatedLocal { get; set; }

    /// <summary>
    /// Gets or sets the file id modifier: A for the first file of the day, B for the second, and so on
    /// (<see cref="AchFormat.FileIdModifier(int)"/>).
    /// </summary>
    public char FileIdModifier { get; set; } = 'A';

    /// <summary>
    /// Gets or sets the reference code the originator gives the file, eight characters at most; usually empty.
    /// </summary>
    public string ReferenceCode { get; set; }

    /// <summary>
    /// Gets or sets the batches, numbered from 1 in this order.
    /// </summary>
    public IList<AchBatchRequest> Batches { get; set; } = [];

    /// <summary>
    /// Gets or sets the sequence numbers the trace numbers use, in the order of the entries, one per entry and offset
    /// entry, from a series kept per originating bank so no two files reuse one. Fewer than the file needs are refused.
    /// Empty numbers the entries by their position in the file from 1, which is only for a file that is never sent.
    /// </summary>
    public IList<long> TraceSequences { get; set; } = [];
}
