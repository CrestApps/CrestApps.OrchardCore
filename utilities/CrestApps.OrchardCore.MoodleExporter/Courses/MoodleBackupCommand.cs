using System.Diagnostics;

namespace CrestApps.OrchardCore.MoodleExporter.Courses;

/// <summary>
/// Runs Moodle's own backup command for a course.
/// </summary>
internal sealed class MoodleBackupCommand
{
    private const int KeptOutput = 2_000;

    private readonly List<string> _php;
    private readonly string _script;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleBackupCommand"/> class.
    /// </summary>
    /// <param name="php">The command that runs PHP, such as <c>/opt/php8.3/bin/php</c>.</param>
    /// <param name="moodle">The folder of Moodle.</param>
    public MoodleBackupCommand(string php, string moodle)
    {
        _php = Split(php);
        _script = Path.Combine(moodle, "admin", "cli", "backup.php");

        if (!File.Exists(_script))
        {
            throw new ExporterException($"There is no {_script}. Give the folder of Moodle with --moodle, or use --backups with course backups made on Moodle's pages.");
        }
    }

    /// <summary>
    /// Makes the backup of a course.
    /// </summary>
    /// <param name="courseId">The course.</param>
    /// <param name="folder">An empty folder for the backup.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The file, or why there is none.</returns>
    public async Task<(string Path, string Failure)> RunAsync(string courseId, string folder, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(_php[0])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
        };

        foreach (var argument in (IEnumerable<string>)[.. _php.Skip(1), _script, $"--courseid={courseId}", $"--destination={folder}"])
        {
            start.ArgumentList.Add(argument);
        }

        // Moodle doesn't need to know either.
        start.Environment.Remove("MOODLE_EXPORT_PASSPHRASE");
        start.Environment.Remove("MOODLE_DB_PASSWORD");

        using var process = Start(start);
        process.StandardInput.Close();
        var output = ReadEndAsync(process.StandardOutput, cancellationToken);
        var errors = ReadEndAsync(process.StandardError, cancellationToken);

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);

            throw;
        }

        var text = $"{await errors}\n{await output}".Trim();
        var files = Directory.GetFiles(folder, "*.mbz");

        // The command says with its output and not with its exit code when it could not write the file.
        return process.ExitCode == 0 && files.Length == 1
            ? (files[0], null)
            : (null, text.Length == 0 ? $"The backup command ended with {process.ExitCode} and wrote no file." : text);
    }

    private static Process Start(ProcessStartInfo start)
    {
        try
        {
            return Process.Start(start);
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new ExporterException($"'{start.FileName}' can't be started: {exception.Message}. Say how to run Moodle's PHP with --php.");
        }
    }

    private static async Task<string> ReadEndAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        var end = string.Empty;
        var buffer = new char[4096];
        int read;

        while ((read = await reader.ReadAsync(buffer, cancellationToken)) > 0)
        {
            end += new string(buffer, 0, read);
            end = end.Length > KeptOutput ? end[^KeptOutput..] : end;
        }

        return end;
    }

    // Words, where quotes keep a path with spaces together.
    private static List<string> Split(string command)
    {
        var words = new List<string>();
        var word = string.Empty;
        var isQuoted = false;

        foreach (var character in command)
        {
            if (character == '"')
            {
                isQuoted = !isQuoted;
            }
            else if (character == ' ' && !isQuoted)
            {
                words.Add(word);
                word = string.Empty;
            }
            else
            {
                word += character;
            }
        }

        words.Add(word);
        words.RemoveAll(string.IsNullOrEmpty);

        return words.Count > 0 ? words : throw new ExporterException("--php needs a command.");
    }
}
