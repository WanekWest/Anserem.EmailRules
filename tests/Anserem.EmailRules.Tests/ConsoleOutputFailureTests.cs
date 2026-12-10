using System.Diagnostics.CodeAnalysis;
using Anserem.EmailRules.Console;
using Xunit;

namespace Anserem.EmailRules.Tests;

public sealed class ConsoleOutputFailureTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [SuppressMessage(
        "Usage",
        "CA2208:Instantiate argument exceptions correctly",
        Justification = "Constructs the exception reported by TextWriter for a file size limit.")]
    public void ReturnsIoErrorWhenWritingHelpOrJsonFails(bool help, bool fileSizeLimit)
    {
        Exception failure = fileSizeLimit
            ? new ArgumentOutOfRangeException("value", "File size limit exceeded.")
            : new IOException("Cannot write stdout.");
        using var input = new StringReader("""{"Copy":" u@outside.org ; "}""");
        using var output = new FailingWriter(failure);
        using var error = new StringWriter();

        var exitCode = ConsoleApplication.Run(help ? ["--help"] : ["--input", "-"], input, output, error);

        Assert.Equal(4, exitCode);
        Assert.True(output.AttemptedWrite);
        Assert.False(string.IsNullOrWhiteSpace(error.ToString()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReturnsIoErrorWhenBufferedHelpOrJsonCannotFlush(bool help)
    {
        using var input = new StringReader("""{"Copy":" u@outside.org ; "}""");
        using var output = new FailingWriter(new IOException("Cannot flush stdout."), failOnFlush: true);
        using var error = new StringWriter();

        var exitCode = ConsoleApplication.Run(help ? ["--help"] : ["--input", "-"], input, output, error);

        Assert.Equal(4, exitCode);
        Assert.NotEmpty(output.ToString());
        Assert.True(output.AttemptedFlush);
        Assert.False(string.IsNullOrWhiteSpace(error.ToString()));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void ReturnsIoErrorWithoutUsingStdoutWhenDiagnosticCannotBeWritten(
        bool invalidArguments,
        bool failOnFlush)
    {
        using var input = new StringReader("{");
        using var output = new StringWriter();
        using var error = new FailingWriter(new IOException("Cannot write stderr."), failOnFlush);

        var exitCode = ConsoleApplication.Run(invalidArguments ? ["--unknown"] : ["--input", "-"], input, output, error);

        Assert.Equal(4, exitCode);
        Assert.Empty(output.ToString());
        Assert.True(error.AttemptedWrite);
        if (failOnFlush)
        {
            Assert.True(error.AttemptedFlush);
        }
    }

    private sealed class FailingWriter(Exception failure, bool failOnFlush = false) : StringWriter
    {
        public bool AttemptedWrite { get; private set; }

        public bool AttemptedFlush { get; private set; }

        public override void WriteLine(string? value)
        {
            AttemptedWrite = true;
            if (!failOnFlush)
            {
                throw failure;
            }

            base.WriteLine(value);
        }

        public override void Flush()
        {
            AttemptedFlush = true;
            if (failOnFlush)
            {
                throw failure;
            }

            base.Flush();
        }
    }
}
