namespace CrestApps.OrchardCore.Records;

/// <summary>
/// Names a record of another system: the system, the kind of record there and its id in that system. It is the one key
/// for "this outside record is that record here", whether an import made the record or a person decided that the two are
/// the same.
/// </summary>
/// <param name="Source">The other system, including which one when a site can have several, such as <c>Moodle/7f3a</c>.</param>
/// <param name="Kind">The kind of record as the other system names it, such as <c>user</c>.</param>
/// <param name="Id">The record's id in the other system. It is compared exactly, upper and lower case included.</param>
public readonly record struct ExternalRecordKey(string Source, string Kind, string Id)
{
    /// <summary>
    /// The longest <see cref="Source"/> that can be stored.
    /// </summary>
    public const int MaxSourceLength = 128;

    /// <summary>
    /// The longest <see cref="Kind"/> that can be stored.
    /// </summary>
    public const int MaxKindLength = 64;

    /// <summary>
    /// The longest <see cref="Id"/> that can be stored.
    /// </summary>
    public const int MaxIdLength = 255;

    /// <summary>
    /// Gets whether the key names no record.
    /// </summary>
    public bool IsEmpty => string.IsNullOrEmpty(Source) || string.IsNullOrEmpty(Kind) || string.IsNullOrEmpty(Id);

    /// <summary>
    /// Formats the key for a log or a message.
    /// </summary>
    /// <returns>The source, the kind and the id.</returns>
    public override string ToString()
        => IsEmpty ? string.Empty : $"{Source} {Kind} {Id}";
}
