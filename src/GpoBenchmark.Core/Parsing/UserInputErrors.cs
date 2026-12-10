using System.Text.Json;
using System.Xml;

namespace GpoBenchmark.Core.Parsing;

/// <summary>
/// Classifies exceptions that mean "the user's input file/folder/option is bad" (as opposed to a program bug),
/// so the CLI can print a one-line error and a non-zero exit code instead of a stack trace.
/// </summary>
public static class UserInputErrors
{
    public static bool IsUserInputError(Exception ex) =>
        ex is IOException            // FileNotFound, DirectoryNotFound, PathTooLong, ...
            or UnauthorizedAccessException
            or InvalidDataException  // bad PReg header, unusable report JSON
            or InvalidOperationException // "Unrecognized input", "No GPO backup found", unsupported output extension
            or JsonException
            or XmlException;
}
