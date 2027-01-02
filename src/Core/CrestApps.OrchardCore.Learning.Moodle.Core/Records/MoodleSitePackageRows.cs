using System.Buffers;
using System.IO.Pipelines;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Records;

/// <summary>
/// Reads a file of a package that has one row a line.
/// </summary>
internal static class MoodleSitePackageRows
{
    private const string Id = "id";

    /// <summary>
    /// Reads the rows one after the other.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="path">The file.</param>
    /// <param name="maxRowSize">The largest size of a row.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The rows.</returns>
    public static async IAsyncEnumerable<MoodleRecord> ReadAsync(string table, string path, int maxRowSize, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1, FileOptions.SequentialScan | FileOptions.Asynchronous);
        var reader = PipeReader.Create(file, new StreamPipeReaderOptions(bufferSize: 64 * 1024));
        var number = 0L;

        while (true)
        {
            var read = await reader.ReadAsync(cancellationToken);
            var buffer = read.Buffer;

            while (buffer.PositionOf((byte)'\n') is { } end)
            {
                number++;

                yield return Parse(table, buffer.Slice(0, end), number);

                buffer = buffer.Slice(buffer.GetPosition(1, end));
            }

            if (read.IsCompleted)
            {
                if (!buffer.IsEmpty)
                {
                    throw Invalid(table, number + 1);
                }

                break;
            }

            if (buffer.Length > maxRowSize)
            {
                throw Invalid(table, number + 1);
            }

            reader.AdvanceTo(buffer.Start, buffer.End);
        }

        await reader.CompleteAsync();
    }

    private static MoodleRecord Parse(string table, ReadOnlySequence<byte> line, long number)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        string id = null;

        try
        {
            var json = new Utf8JsonReader(line);

            if (!json.Read() || json.TokenType != JsonTokenType.StartObject)
            {
                throw Invalid(table, number);
            }

            while (json.Read() && json.TokenType == JsonTokenType.PropertyName)
            {
                var name = json.GetString();

                if (!json.Read() || json.TokenType is not (JsonTokenType.String or JsonTokenType.Null))
                {
                    throw Invalid(table, number);
                }

                if (name == Id)
                {
                    id = json.GetString();
                }
                else
                {
                    values[name] = json.GetString();
                }
            }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            throw Invalid(table, number);
        }

        return string.IsNullOrEmpty(id) ? throw Invalid(table, number) : new MoodleRecord(table, id, values);
    }

    private static InvalidDataException Invalid(string table, long number)
        => new($"Row {number} of the table '{table}' in the package can't be read.");
}
