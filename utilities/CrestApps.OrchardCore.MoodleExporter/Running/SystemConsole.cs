using System.Text;

namespace CrestApps.OrchardCore.MoodleExporter.Running;

/// <summary>
/// The terminal.
/// </summary>
internal sealed class SystemConsole : IExporterConsole
{
    /// <inheritdoc />
    public bool CanAsk => !Console.IsInputRedirected;

    /// <inheritdoc />
    public void Write(string text)
        => Console.Out.WriteLine(text);

    /// <inheritdoc />
    public string Ask(string question, bool isSecret = false)
    {
        Console.Out.Write(question + " ");

        return isSecret ? ReadSecret() : Console.ReadLine()?.Trim();
    }

    private static string ReadSecret()
    {
        var secret = new StringBuilder();

        while (true)
        {
            var key = Console.ReadKey(intercept: true);

            if (key.Key == ConsoleKey.Enter)
            {
                Console.Out.WriteLine();

                return secret.ToString();
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                secret.Length = Math.Max(0, secret.Length - 1);
            }
            else if (!char.IsControl(key.KeyChar))
            {
                secret.Append(key.KeyChar);
            }
        }
    }
}
