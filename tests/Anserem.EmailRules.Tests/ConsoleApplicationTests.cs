using System.Text.Json;
using Anserem.EmailRules.Console;
using Xunit;

namespace Anserem.EmailRules.Tests;

public sealed class ConsoleApplicationTests
{
    private const string ValidRules = """
        [
          {
            "Domain": "custom.org",
            "AdditionalAddresses": ["Target@Custom.org"],
            "Exceptions": []
          }
        ]
        """;

    [Fact]
    public void ReadsCaseInsensitiveJsonFromStdinAndFileWithOptionsInEitherOrder()
    {
        const string message =
            """
            {"tO":"User@custom.org","cOpY":" Keep@other.org ","tItLe":"Тема \u061Cالعربية","Body":"а\u200Dب\u200C \uD83D\uDE80"}
            """;
        var expected = new EmailMessage(
            To: "User@custom.org",
            Copy: "Keep@other.org; Target@Custom.org;",
            Title: "Тема \u061Cالعربية",
            Body: "а\u200Dب\u200C \U0001F680");
        var temp = Directory.CreateTempSubdirectory("anserem-tests-");
        try
        {
            var rulesPath = Path.Combine(temp.FullName, "rules.json");
            var messagePath = Path.Combine(temp.FullName, "message.json");
            File.WriteAllText(rulesPath, ValidRules);
            File.WriteAllText(messagePath, message);

            var fromStdin = Run(["--rules", rulesPath, "--input", "-"], message);
            var fromFile = Run(["--input", messagePath, "--rules", rulesPath]);

            AssertSuccessfulOutput(fromStdin, expected);
            AssertSuccessfulOutput(fromFile, expected);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    [Fact]
    public void ShipsTheExactAssignmentRulesBesideTheApplication()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "rules.json");
        var rules = JsonSerializer.Deserialize<DomainRule[]>(File.ReadAllText(path));

        Assert.NotNull(rules);
        Assert.Collection(
            rules,
            rule => AssertRule(
                rule,
                "tbank.ru",
                ["t.tbankovich@tbank.ru", "v.veronickovna@tbank.ru"],
                ["i.ivanov@tbank.ru"]),
            rule => AssertRule(
                rule,
                "alfa.com",
                ["v.vladislavovich@alfa.com"],
                ["s.sergeev@alfa.com", "a.andreev@alfa.com"]),
            rule => AssertRule(rule, "vtb.ru", ["a.aleksandrov@vtb.ru"], []));
    }

    [Fact]
    public void AppliesAllDefaultRulesWithoutAnExplicitRulesPath()
    {
        const string to = "u@vtb.ru; v@alfa.com; w@tbank.ru";
        const string message = """{"To":"u@vtb.ru; v@alfa.com; w@tbank.ru"}""";
        var expected = new EmailMessage(
            To: to,
            Copy: "t.tbankovich@tbank.ru; v.veronickovna@tbank.ru; v.vladislavovich@alfa.com; a.aleksandrov@vtb.ru;");

        AssertSuccessfulOutput(Run(["--input", "-"], message), expected);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("""{"\ud800":null}""")]
    [InlineData("""{"Body":"\ud800"}""")]
    [InlineData("""{"To":23}""")]
    [InlineData("""{"To":"u@custom.org","Unknown":null}""")]
    [InlineData("""{"To":"u@custom.org","To":null}""")]
    [InlineData("""{"To":"u@custom.org","tO":null}""")]
    public void RejectsInvalidMessageJsonWithoutWritingOutput(string message)
    {
        var result = RunWithRules(message);

        AssertFailure(result, 3);
    }

    [Fact]
    public void ReportsOnlyTheSourceAndPositionOfEmailJsonSyntaxErrors()
    {
        const string message = """
            {
              "Copy": nill, "BlindCopy": "qa-blind@fixture.org", "Body": "qa-body-marker"
            }
            """;

        var result = RunWithRules(message);

        AssertFailure(result, 3);
        Assert.Equal(
            $"Invalid email JSON: Invalid JSON syntax. Line 1, byte position 11 (zero-based).{Environment.NewLine}",
            result.Error);
    }

    [Fact]
    public void ReportsOnlyTheSourceAndPositionOfRulesJsonSyntaxErrors()
    {
        const string rules = """
            [
              {"Domain": nill, "AdditionalAddresses": ["qa-target@fixture.org"], "Exceptions": []}
            ]
            """;

        var result = RunWithRules("{}", rules);

        AssertFailure(result, 3);
        Assert.Equal(
            $"Invalid rules JSON: Invalid JSON syntax. Line 1, byte position 14 (zero-based).{Environment.NewLine}",
            result.Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("    ")]
    [InlineData("\n\n    ")]
    public void ReportsJsonTypeErrorsWithoutPropertyPathsOrValues(string prefix)
    {
        const string message = """{"To":"qa-recipient@fixture.org","Body":{"Note":"qa-body-marker"}}""";

        var result = RunWithRules(prefix + message);

        AssertFailure(result, 3);
        Assert.Equal(
            $"Invalid email JSON: Properties or values do not match the expected format.{Environment.NewLine}",
            result.Error);
    }

    [Fact]
    public void EscapesLineSeparatorsAndTerminalControlsInDuplicatePropertyDiagnostics()
    {
        const string message =
            """{"Фор\r\n\u001B\u2028\u2029Audit":null,"фОР\r\n\u001B\u2028\u2029audit":null}""";

        var result = RunWithRules(message);

        AssertFailure(result, 3);
        Assert.EndsWith(Environment.NewLine, result.Error, StringComparison.Ordinal);
        var diagnostic = result.Error[..^Environment.NewLine.Length];
        Assert.DoesNotContain(diagnostic, character => char.IsControl(character) || character is '\u2028' or '\u2029');
        Assert.Contains("duplicate", diagnostic, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Фор", diagnostic, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Audit", diagnostic, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EscapesAllBidiControlsAndPreservesMultilingualTextAndJoinersInDiagnostics()
    {
        const string message = """
            {
              "Пример العربية\u200D\u200C\u061C\u200E\u200F\u202A\u202B\u202C\u202D\u202E\u2066\u2067\u2068\u2069": null,
              "Пример العربية\u200D\u200C\u061C\u200E\u200F\u202A\u202B\u202C\u202D\u202E\u2066\u2067\u2068\u2069": null
            }
            """;

        var result = RunWithRules(message);

        AssertFailure(result, 3);
        const string expectedName = "Пример العربية\u200D\u200C" +
            @"\u061C\u200E\u200F\u202A\u202B\u202C\u202D\u202E\u2066\u2067\u2068\u2069";
        Assert.Equal(
            $"Invalid email JSON: Email has a duplicate property '{expectedName}'.{Environment.NewLine}",
            result.Error);
    }

    [Theory]
    [InlineData("[")]
    [InlineData("""[{"Domain":"custom.org","AdditionalAddresses":["u@another.org"],"Exceptions":[]}]""")]
    [InlineData("""[{"Domain":"wrong.org","domain":"custom.org","AdditionalAddresses":[],"Exceptions":[]}]""")]
    [InlineData("""[{"Domain":"custom.org","AdditionalAddresses":[],"Exceptions":[],"Unknown":null}]""")]
    public void RejectsInvalidRulesWithoutWritingOutput(string rules)
    {
        var result = RunWithRules("""{"To":"u@custom.org"}""", rules);

        AssertFailure(result, 3);
    }

    [Fact]
    public void ReportsRecipientErrorOnStderrAndDoesNotWritePartialJson()
    {
        var result = RunWithRules("""{"To":"u@custom.org","Copy":"a@b.com;;c@d.com"}""");

        AssertFailure(result, 3);
        Assert.Contains("Copy", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void ReportsMissingInputFileWithoutWritingOutput()
    {
        var temp = Directory.CreateTempSubdirectory("anserem-tests-");
        try
        {
            var result = Run(["--input", Path.Combine(temp.FullName, "missing.json")]);

            AssertFailure(result, 4);
        }
        finally
        {
            temp.Delete();
        }
    }

    [Fact]
    public void PrintsHelpToStdoutAndReturnsSuccess()
    {
        var result = Run(["--help"]);

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        Assert.Contains("--input", result.Output, StringComparison.Ordinal);
        Assert.Contains("--rules", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData()]
    [InlineData("--input")]
    [InlineData("--unknown")]
    [InlineData("--unknown", "-", "--input", "-")]
    [InlineData("--input", "-", "--input", "-")]
    [InlineData("--input", "-", "--rules", "rules.json", "--rules", "rules.json")]
    [InlineData("--input", "")]
    [InlineData("--rules", "", "--input", "-")]
    [InlineData("--input", "--help")]
    [InlineData("--input", "--input")]
    [InlineData("--input", "--rules")]
    [InlineData("--rules", "--help", "--input", "-")]
    [InlineData("--rules", "rules.json")]
    [InlineData("--help", "--input", "-")]
    [InlineData("--input", "-", "--help")]
    public void ReportsInvalidArgumentsOnStderr(params string[] arguments)
    {
        AssertFailure(Run(arguments), 2);
    }

    private static (int ExitCode, string Output, string Error) RunWithRules(
        string message,
        string rules = ValidRules)
    {
        var rulesPath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(rulesPath, rules);
            return Run(["--input", "-", "--rules", rulesPath], message);
        }
        finally
        {
            File.Delete(rulesPath);
        }
    }

    private static (int ExitCode, string Output, string Error) Run(string[] args, string input = "")
    {
        using var stdin = new StringReader(input);
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var exitCode = ConsoleApplication.Run(args, stdin, stdout, stderr);
        return (exitCode, stdout.ToString(), stderr.ToString());
    }

    private static void AssertRule(DomainRule rule, string domain, string[] targets, string[] exceptions)
    {
        Assert.Equal(domain, rule.Domain);
        Assert.Equal(targets, rule.AdditionalAddresses);
        Assert.Equal(exceptions, rule.Exceptions);
    }

    private static void AssertSuccessfulOutput(
        (int ExitCode, string Output, string Error) result,
        EmailMessage message)
    {
        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        using var document = JsonDocument.Parse(result.Output);
        var actual = document.RootElement.EnumerateObject()
            .Select(property => (property.Name, Value: property.Value.GetString()))
            .OrderBy(property => property.Name, StringComparer.Ordinal);
        (string Name, string? Value)[] expected =
        [
            ("BlindCopy", message.BlindCopy),
            ("Body", message.Body),
            ("Copy", message.Copy),
            ("From", message.From),
            ("Title", message.Title),
            ("To", message.To)
        ];

        Assert.Equal(expected, actual);
    }

    private static void AssertFailure((int ExitCode, string Output, string Error) result, int exitCode)
    {
        Assert.Equal(exitCode, result.ExitCode);
        Assert.Empty(result.Output);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }
}
