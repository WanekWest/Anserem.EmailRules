using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Anserem.EmailRules.Console;
using Xunit;

namespace Anserem.EmailRules.Tests;

public sealed class ConsoleProcessTests : IDisposable
{
    private readonly DirectoryInfo _workingDirectory = Directory.CreateTempSubdirectory("anserem-process-");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RejectsInvalidUtf8InsideTheMessageBody(bool readStdin)
    {
        byte[] invalidUtf8 = [.. "{\"Body\":\""u8, 0xFF, .. "\"}"u8];

        var result = await RunMessageAsync(invalidUtf8, readStdin);

        AssertInvalidUtf8(result);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task ReadsValidUtf8WithOrWithoutBom(bool readStdin, bool includeBom)
    {
        const string message = """
            {
              "From": "Отправитель",
              "To": " u@alfa.com ; ",
              "Copy": " Keep@other.org ",
              "Title": "Письмо",
              "Body": "Текст 🚀"
            }
            """;
        var utf8 = Encoding.UTF8.GetBytes(message);
        byte[] input = includeBom ? [0xEF, 0xBB, 0xBF, .. utf8] : utf8;

        var result = await RunMessageAsync(input, readStdin);

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        using var document = JsonDocument.Parse(result.Output);
        string[] expectedNames = ["BlindCopy", "Body", "Copy", "From", "Title", "To"];
        Assert.Equal(
            expectedNames,
            document.RootElement.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.Equal(
            new EmailMessage(
                From: "Отправитель",
                To: " u@alfa.com ; ",
                Copy: "Keep@other.org; v.vladislavovich@alfa.com;",
                Title: "Письмо",
                Body: "Текст 🚀"),
            document.RootElement.Deserialize<EmailMessage>());
    }

    [Fact]
    public async Task RejectsInvalidUtf8InTheRulesFile()
    {
        var path = Path.Combine(_workingDirectory.FullName, "rules.json");
        byte[] invalidRules =
        [
            .. "[{\"Domain\":\"custom"u8,
            0xFF,
            .. ".org\",\"AdditionalAddresses\":[],\"Exceptions\":[]}]"u8
        ];
        await File.WriteAllBytesAsync(path, invalidRules, TestContext.Current.CancellationToken);

        var result = await RunAsync(["--input", "-", "--rules", path], "{}"u8.ToArray());

        AssertInvalidUtf8(result);
    }

    public void Dispose() => _workingDirectory.Delete(recursive: true);

    private async Task<(int ExitCode, string Output, string Error)> RunMessageAsync(byte[] input, bool readStdin)
    {
        if (readStdin)
        {
            return await RunAsync(["--input", "-"], input);
        }

        var path = Path.Combine(_workingDirectory.FullName, "message.json");
        await File.WriteAllBytesAsync(path, input, TestContext.Current.CancellationToken);
        return await RunAsync(["--input", path]);
    }

    private async Task<(int ExitCode, string Output, string Error)> RunAsync(string[] args, byte[]? input = null)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = FindDotnetHost(),
            WorkingDirectory = _workingDirectory.FullName,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        startInfo.ArgumentList.Add(typeof(ConsoleApplication).Assembly.Location);
        foreach (var argument in args)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("The console did not start.");
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = process.StandardError.ReadToEndAsync(timeout.Token);
            if (input is not null)
            {
                await process.StandardInput.BaseStream.WriteAsync(input, timeout.Token);
            }

            process.StandardInput.Close();
            await process.WaitForExitAsync(timeout.Token);
            return (process.ExitCode, await output, await error);
        }
        catch (OperationCanceledException exception) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("The console did not finish within 30 seconds.", exception);
        }
        finally
        {
            if (!process.HasExited)
            {
                using var cleanupTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                try
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync(cleanupTimeout.Token);
                }
                catch (InvalidOperationException) when (process.HasExited)
                {
                    // The process exited after the check.
                }
                catch (OperationCanceledException) when (cleanupTimeout.IsCancellationRequested)
                {
                    // Preserve the original execution failure if cleanup also times out.
                }
            }
        }
    }

    private static string FindDotnetHost()
    {
        if (Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host)
        {
            return host;
        }

        if (Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } root)
        {
            var path = Path.Combine(root, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
            if (File.Exists(path))
            {
                return path;
            }
        }

        return "dotnet";
    }

    private static void AssertInvalidUtf8((int ExitCode, string Output, string Error) result)
    {
        Assert.Equal(3, result.ExitCode);
        Assert.Empty(result.Output);
        Assert.Equal($"Invalid UTF-8 in JSON.{Environment.NewLine}", result.Error);
    }
}
