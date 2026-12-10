using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Anserem.EmailRules.Console;

public static class ConsoleApplication
{
    private const string Usage = "Usage: Anserem.EmailRules.Console --input <file|-> [--rules <file>]";
    private const int UsageError = 2;
    private const int InvalidData = 3;
    private const int IoError = 4;

    internal static readonly Encoding JsonEncoding = new UTF8Encoding(
        encoderShouldEmitUTF8Identifier: true,
        throwOnInvalidBytes: true);

    private static readonly JsonSerializerOptions InputOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static int Run(string[] args, TextReader input, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        if (args is ["--help"])
        {
            string help = string.Join(
                Environment.NewLine,
                Usage,
                "Use --input - to read one JSON email from standard input.",
                "Omit --rules to use the rules.json file next to the application.",
                "Use --help by itself to show this message.");
            return WriteOutput(output, error, help);
        }

        if (!TryReadArguments(args, out string? inputPath, out string? rulesPath))
        {
            string usage = $"{Usage}{Environment.NewLine}Use --help for more information.";
            return TryWriteLine(error, usage, out _) ? UsageError : IoError;
        }

        string result;
        try
        {
            var rules = ReadRules(rulesPath ?? Path.Combine(AppContext.BaseDirectory, "rules.json"));
            CopyProcessor processor;
            try
            {
                processor = new CopyProcessor(rules);
            }
            catch (ArgumentException exception)
            {
                return WriteDiagnostic(error, InvalidData, $"Invalid rules: {exception.Message}");
            }

            var message = ReadMessage(inputPath == "-" ? input.ReadToEnd() : ReadFile(inputPath));
            result = JsonSerializer.Serialize(processor.Process(message));
        }
        catch (RecipientFormatException exception)
        {
            return WriteDiagnostic(error, InvalidData, exception.Message);
        }
        catch (JsonInputException exception)
        {
            return WriteDiagnostic(error, InvalidData, exception.Message);
        }
        catch (DecoderFallbackException)
        {
            return WriteDiagnostic(error, InvalidData, "Invalid UTF-8 in JSON.");
        }
        catch (IOException exception)
        {
            return WriteDiagnostic(error, IoError, exception.Message);
        }
        catch (UnauthorizedAccessException exception)
        {
            return WriteDiagnostic(error, IoError, exception.Message);
        }

        return WriteOutput(output, error, result);
    }

    private static int WriteOutput(TextWriter output, TextWriter error, string message)
    {
        return TryWriteLine(output, message, out string? failure) ? 0 : WriteDiagnostic(error, IoError, failure);
    }

    private static int WriteDiagnostic(TextWriter error, int exitCode, string message)
    {
        return TryWriteLine(error, EscapeDiagnostic(message), out _) ? exitCode : IoError;
    }

    private static bool TryWriteLine(TextWriter writer, string message, [NotNullWhen(false)] out string? failure)
    {
        try
        {
            writer.WriteLine(message);
            writer.Flush();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                          ObjectDisposedException or ArgumentOutOfRangeException)
        {
            // ConsolePal can report a file size limit as ArgumentOutOfRangeException.
            failure = exception.Message;
            return false;
        }

        failure = null;
        return true;
    }

    private static string EscapeDiagnostic(string message)
    {
        var escaped = new StringBuilder(message.Length);
        foreach (char character in message)
        {
            if (char.IsControl(character) || character is
                '\u2028' or '\u2029' or '\u061C' or '\u200E' or '\u200F' or
                >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069')
            {
                escaped.Append(@"\u");
                escaped.Append(((int)character).ToString("X4", CultureInfo.InvariantCulture));
            }
            else
            {
                escaped.Append(character);
            }
        }

        return escaped.ToString();
    }

    private static bool TryReadArguments(
        string[] args,
        [NotNullWhen(true)] out string? inputPath,
        out string? rulesPath)
    {
        inputPath = null;
        rulesPath = null;

        for (int index = 0; index < args.Length; index += 2)
        {
            if (index + 1 == args.Length || args[index + 1] is "" or "--input" or "--rules" or "--help")
            {
                return false;
            }

            switch (args[index])
            {
                case "--input" when inputPath is null:
                    inputPath = args[index + 1];
                    break;
                case "--rules" when rulesPath is null:
                    rulesPath = args[index + 1];
                    break;
                default:
                    return false;
            }
        }

        return inputPath is not null;
    }

    private static DomainRule[] ReadRules(string path)
    {
        const string source = "rules";
        using var document = ParseDocument(ReadFile(path), source);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new JsonInputException(source, "Expected an array of rule objects.");
        }

        int index = 0;
        foreach (var rule in document.RootElement.EnumerateArray())
        {
            ValidateObject(rule, source, $"Rule #{++index}");
        }

        return DeserializeDocument<DomainRule[]>(document, source);
    }

    private static EmailMessage ReadMessage(string json)
    {
        const string source = "email";
        using var document = ParseDocument(json, source);
        ValidateObject(document.RootElement, source, "Email");
        return DeserializeDocument<EmailMessage>(document, source);
    }

    private static JsonDocument ParseDocument(string json, string source)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            throw CreateJsonSyntaxException(source, exception);
        }
    }

    private static T DeserializeDocument<T>(JsonDocument document, string source)
        where T : class
    {
        try
        {
            return document.RootElement.Deserialize<T>(InputOptions)!;
        }
        catch (JsonException)
        {
            // Deserialization coordinates are relative to the root element.
            throw new JsonInputException(source, "Properties or values do not match the expected format.");
        }
    }

    private static JsonInputException CreateJsonSyntaxException(string source, JsonException exception)
    {
        string message = "Invalid JSON syntax.";
        // Framework messages and paths can include fragments of the input.
        if (exception.LineNumber is long line && exception.BytePositionInLine is long position)
        {
            message += string.Create(CultureInfo.InvariantCulture, $" Line {line}, byte position {position} (zero-based).");
        }

        return new JsonInputException(source, message);
    }

    private static void ValidateObject(JsonElement element, string source, string name)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new JsonInputException(source, $"{name} must be a JSON object.");
        }

        var propertyNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in element.EnumerateObject())
        {
            string propertyName;
            try
            {
                propertyName = property.Name;
            }
            catch (InvalidOperationException)
            {
                throw new JsonInputException(source, $"{name} contains an invalid property name.");
            }

            if (!propertyNames.Add(propertyName))
            {
                throw new JsonInputException(source, $"{name} has a duplicate property '{propertyName}'.");
            }
        }
    }

    private static string ReadFile(string path)
    {
        StreamReader reader;
        try
        {
            reader = new StreamReader(path, JsonEncoding, detectEncodingFromByteOrderMarks: false);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            throw new IOException($"Cannot read '{path}': {exception.Message}", exception);
        }

        using (reader)
        {
            return reader.ReadToEnd();
        }
    }

    private sealed class JsonInputException(string source, string message) : Exception($"Invalid {source} JSON: {message}");
}
