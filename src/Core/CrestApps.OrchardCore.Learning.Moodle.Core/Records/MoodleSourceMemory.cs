using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Records;

/// <summary>
/// Keeps what was read from a source for as long as the source is open, so what every batch of a run needs, such as who
/// shares an email, is read once.
/// </summary>
public static class MoodleSourceMemory
{
    private static readonly ConditionalWeakTable<IMoodleRecordSource, ConcurrentDictionary<string, Lazy<Task<object>>>> _memories = [];

    /// <summary>
    /// Returns what was read before, or reads it.
    /// </summary>
    /// <typeparam name="T">The kind of thing.</typeparam>
    /// <param name="source">The source.</param>
    /// <param name="key">The name it is kept under.</param>
    /// <param name="read">Reads it.</param>
    /// <returns>What was read.</returns>
    public static async Task<T> RememberAsync<T>(this IMoodleRecordSource source, string key, Func<IMoodleRecordSource, Task<T>> read)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(read);

        var memory = _memories.GetValue(source, _ => new ConcurrentDictionary<string, Lazy<Task<object>>>(StringComparer.Ordinal));
        var entry = memory.GetOrAdd(key, _ => new Lazy<Task<object>>(async () => await read(source)));

        try
        {
            return (T)await entry.Value;
        }
        catch
        {
            // The next reader tries again.
            memory.TryRemove(key, out _);

            throw;
        }
    }
}
