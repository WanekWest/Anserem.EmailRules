using Anserem.EmailRules.Console;

using var input = new StreamReader(
    Console.OpenStandardInput(),
    ConsoleApplication.JsonEncoding,
    detectEncodingFromByteOrderMarks: false);
return ConsoleApplication.Run(args, input, Console.Out, Console.Error);
