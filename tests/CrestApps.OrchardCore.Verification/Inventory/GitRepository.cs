using System.Diagnostics;
using System.Text;

namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// Runs git commands in a checkout. The tool itself only asks for ones that read.
/// </summary>
internal sealed class GitRepository
{
    private readonly string _directory;

    /// <summary>
    /// Initializes a new instance of the <see cref="GitRepository"/> class.
    /// </summary>
    /// <param name="directory">A folder inside the checkout.</param>
    public GitRepository(string directory)
    {
        _directory = directory;

        // git reads paths such as "src" from the folder it runs in, so a subfolder would find nothing.
        _directory = Run("rev-parse", "--show-toplevel").TrimEnd('\r', '\n');
    }

    /// <summary>
    /// Runs a command and returns its output as text.
    /// </summary>
    /// <param name="arguments">The arguments of git.</param>
    public string Run(params string[] arguments)
    {
        return Encoding.UTF8.GetString(Run(null, arguments));
    }

    /// <summary>
    /// Runs a command that reads lines and returns its raw output.
    /// </summary>
    /// <param name="input">The lines to send, or <see langword="null"/> for none.</param>
    /// <param name="arguments">The arguments of git.</param>
    public byte[] Run(
        IEnumerable<string> input,
        string[] arguments)
    {
        var startInfo = new ProcessStartInfo("git")
        {
            WorkingDirectory = _directory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo);

        // All three streams move at once: git blocks when one of its pipes is full.
        var error = process.StandardError.ReadToEndAsync();
        var writing = Task.Run(async () =>
        {
            foreach (var line in input ?? [])
            {
                await process.StandardInput.WriteAsync(line + "\n");
            }

            process.StandardInput.Close();
        });

        using var output = new MemoryStream();
        process.StandardOutput.BaseStream.CopyTo(output);
        process.WaitForExit();

        if (process.ExitCode != 0)
        {
            // Writing to a git that has already stopped fails too; its own message says why it stopped.
            _ = writing.ContinueWith(task => task.Exception, TaskScheduler.Default);

            throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed: {error.GetAwaiter().GetResult().Trim()}");
        }

        writing.GetAwaiter().GetResult();

        return output.ToArray();
    }
}
