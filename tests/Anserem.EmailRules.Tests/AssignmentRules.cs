namespace Anserem.EmailRules.Tests;

internal static class AssignmentRules
{
    public static CopyProcessor CreateProcessor() => new(
    [
        new("tbank.ru", ["t.tbankovich@tbank.ru", "v.veronickovna@tbank.ru"], ["i.ivanov@tbank.ru"]),
        new("alfa.com", ["v.vladislavovich@alfa.com"], ["s.sergeev@alfa.com", "a.andreev@alfa.com"]),
        new("vtb.ru", ["a.aleksandrov@vtb.ru"], [])
    ]);
}
