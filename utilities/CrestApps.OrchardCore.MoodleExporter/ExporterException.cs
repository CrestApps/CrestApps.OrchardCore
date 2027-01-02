namespace CrestApps.OrchardCore.MoodleExporter;

/// <summary>
/// Stops the exporter with a message for the person who runs it.
/// </summary>
/// <param name="message">What is wrong, and what to do.</param>
internal sealed class ExporterException(string message) : Exception(message);
