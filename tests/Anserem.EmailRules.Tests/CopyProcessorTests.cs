using System.Globalization;
using Xunit;

namespace Anserem.EmailRules.Tests;

public sealed class CopyProcessorTests
{
    private readonly CopyProcessor _processor = AssignmentRules.CreateProcessor();

    [Theory]
    [InlineData(
        "q.qweshnikov@batut.com; w.petrov@alfa.com;",
        "f.patit@buisness.com",
        "f.patit@buisness.com; v.vladislavovich@alfa.com;")]
    [InlineData("t.kogni@acl.com", "i.ivanov@tbank.ru", "i.ivanov@tbank.ru")]
    [InlineData(
        "t.kogni@acl.com; i.ivanov@tbank.ru",
        "e.gras@tbank.ru; t.tbankovich@tbank.ru; v.veronickovna@tbank.ru",
        "e.gras@tbank.ru")]
    [InlineData("z.xcy@email.com", "p.rivet@email.com", "p.rivet@email.com")]
    public void MatchesAssignmentExamplesExactly(string to, string copy, string expectedCopy)
    {
        AssertTransformation(_processor, CreateMessage(to, copy), expectedCopy);
    }

    [Theory]
    [InlineData("u@TBANK.RU", null, "t.tbankovich@tbank.ru; v.veronickovna@tbank.ru;")]
    [InlineData(null, "u@TBANK.RU", "u@TBANK.RU; t.tbankovich@tbank.ru; v.veronickovna@tbank.ru;")]
    [InlineData("u@ALFA.COM", null, "v.vladislavovich@alfa.com")]
    [InlineData(null, "u@ALFA.COM", "u@ALFA.COM; v.vladislavovich@alfa.com;")]
    [InlineData("u@VTB.RU", null, "a.aleksandrov@vtb.ru")]
    [InlineData(null, "u@VTB.RU", "u@VTB.RU; a.aleksandrov@vtb.ru;")]
    public void TriggersEachDomainFromEitherRecipientField(string? to, string? copy, string expectedCopy)
    {
        AssertTransformation(_processor, CreateMessage(to, copy), expectedCopy);
    }

    [Fact]
    public void SameRecipientInBothFieldsTriggersTheRuleOnce()
    {
        AssertTransformation(
            _processor,
            CreateMessage("u@tbank.ru", "u@tbank.ru"),
            "u@tbank.ru; t.tbankovich@tbank.ru; v.veronickovna@tbank.ru;");
    }

    [Fact]
    public void AddressesOutsideToAndCopyDoNotActivateOrSuppressRules()
    {
        var input = new EmailMessage(
            From: "u@vtb.ru",
            To: "u@alfa.com",
            Copy: "u@example.org",
            BlindCopy: "s.sergeev@alfa.com; u@tbank.ru",
            Title: "u@tbank.ru",
            Body: "a.andreev@alfa.com");

        AssertTransformation(_processor, input, "u@example.org; v.vladislavovich@alfa.com;");
    }

    [Theory]
    [InlineData("u@sub.tbank.ru", "u@nottbank.ru")]
    [InlineData("u@sub.alfa.com", "u@notalfa.com")]
    [InlineData("u@sub.vtb.ru", "u@notvtb.ru")]
    public void DoesNotMatchSubdomainsOrTrailingTextWithinOtherDomains(string to, string copy)
    {
        AssertTransformation(_processor, CreateMessage(to, copy), copy);
    }

    [Theory]
    [InlineData(
        "I.IVANOV@TBANK.RU; t.tbankovich@tbank.ru; u@vtb.ru",
        "T.TBankovich@tbank.ru; v.veronickovna@tbank.ru; t.tbankovich@TBANK.RU; V.VERONICKOVNA@TBANK.RU",
        "a.aleksandrov@vtb.ru")]
    [InlineData(
        "t.tbankovich@tbank.ru; u@vtb.ru",
        "T.TBankovich@tbank.ru; I.IVANOV@TBANK.RU; v.veronickovna@tbank.ru; t.tbankovich@TBANK.RU; V.VERONICKOVNA@TBANK.RU",
        "I.IVANOV@TBANK.RU; a.aleksandrov@vtb.ru;")]
    [InlineData(
        "S.SERGEEV@ALFA.COM; v.vladislavovich@alfa.com; u@vtb.ru",
        "v.vladislavovich@alfa.com; V.VLADISLAVOVICH@ALFA.COM",
        "a.aleksandrov@vtb.ru")]
    [InlineData(
        "v.vladislavovich@alfa.com; u@vtb.ru",
        "v.vladislavovich@alfa.com; S.SERGEEV@ALFA.COM; V.VLADISLAVOVICH@ALFA.COM",
        "S.SERGEEV@ALFA.COM; a.aleksandrov@vtb.ru;")]
    [InlineData(
        "A.ANDREEV@ALFA.COM; v.vladislavovich@alfa.com; u@vtb.ru",
        "v.vladislavovich@alfa.com; V.VLADISLAVOVICH@ALFA.COM",
        "a.aleksandrov@vtb.ru")]
    [InlineData(
        "v.vladislavovich@alfa.com; u@vtb.ru",
        "v.vladislavovich@alfa.com; A.ANDREEV@ALFA.COM; V.VLADISLAVOVICH@ALFA.COM",
        "A.ANDREEV@ALFA.COM; a.aleksandrov@vtb.ru;")]
    public void EachExceptionRemovesEveryTargetFromCopyForItsDomainOnly(
        string to,
        string copy,
        string expectedCopy)
    {
        AssertTransformation(_processor, CreateMessage(to, copy), expectedCopy);
    }

    [Fact]
    public void SimultaneousExceptionsRemoveAllTargetsForBothDomains()
    {
        var input = CreateMessage(
            " I.IVANOV@TBANK.RU; s.sergeev@alfa.com; t.tbankovich@tbank.ru; ",
            "T.TBANKOVICH@TBANK.RU; Keep@example.org; v.vladislavovich@alfa.com; " +
            "v.veronickovna@tbank.ru; V.VLADISLAVOVICH@ALFA.COM; Keep@example.org");

        AssertTransformation(_processor, input, "Keep@example.org; Keep@example.org;");
    }

    [Fact]
    public void ReturnsEmptyStringWhenAnExceptionRemovesAllCopyRecipients()
    {
        AssertTransformation(
            _processor,
            CreateMessage("i.ivanov@tbank.ru", "\t T.TBANKOVICH@tbank.ru; V.VERONICKOVNA@tbank.ru; "),
            string.Empty);
    }

    [Fact]
    public void AppendsTargetsInRuleOrderAndPreservesExistingRecipientOrderCaseAndDuplicates()
    {
        var processor = new CopyProcessor(
        [
            new("vtb.ru", ["First@VTB.RU"], []),
            new("tbank.ru", ["Second@TBANK.RU", "Third@TBank.Ru"], []),
            new("alfa.com", ["Fourth@Alfa.Com"], [])
        ]);

        AssertTransformation(
            processor,
            CreateMessage("u@alfa.com; u@tbank.ru; u@vtb.ru", " \t A@Other.Com ; b@other.com; a@other.com \t "),
            "A@Other.Com; b@other.com; a@other.com; First@VTB.RU; Second@TBANK.RU; Third@TBank.Ru; Fourth@Alfa.Com;");
    }

    [Fact]
    public void DoesNotAddTargetsAlreadyPresentInToOrCopy()
    {
        AssertTransformation(
            _processor,
            CreateMessage(
                "T.TBANKOVICH@TBANK.RU; u@alfa.com",
                "V.VERONICKOVNA@TBANK.RU; Outside@example.com; v.veronickovna@tbank.ru"),
            "V.VERONICKOVNA@TBANK.RU; Outside@example.com; v.veronickovna@tbank.ru; v.vladislavovich@alfa.com;");
    }

    [Theory]
    [InlineData("T.TBANKOVICH@TBANK.RU", null, "v.veronickovna@tbank.ru")]
    [InlineData(null, "T.TBANKOVICH@TBANK.RU", "T.TBANKOVICH@TBANK.RU; v.veronickovna@tbank.ru;")]
    public void ATargetAloneActivatesItsDomain(string? to, string? copy, string expectedCopy)
    {
        AssertTransformation(_processor, CreateMessage(to, copy), expectedCopy);
    }

    [Fact]
    public void PlusAliasIsNeitherTheTargetNorTheException()
    {
        AssertTransformation(
            _processor,
            CreateMessage("i.ivanov+tag@tbank.ru", "t.tbankovich+tag@tbank.ru"),
            "t.tbankovich+tag@tbank.ru; t.tbankovich@tbank.ru; v.veronickovna@tbank.ru;");
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("", "", "")]
    [InlineData(" \t ", "\t  \t", "")]
    [InlineData(null, "\t A@example.org ; \t", "A@example.org")]
    [InlineData(null, " \t A@example.org ; b@example.org; A@example.org ; \t ", "A@example.org; b@example.org; A@example.org;")]
    [InlineData(null, "A@example.org;a@EXAMPLE.ORG", "A@example.org; a@EXAMPLE.ORG;")]
    [InlineData("V.VLADISLAVOVICH@ALFA.COM", "\t u@Alfa.Com \t ", "u@Alfa.Com")]
    [InlineData("i.ivanov@tbank.ru", "\t u@Tbank.Ru \t ", "u@Tbank.Ru")]
    public void CanonicalizesCopyWhenRecipientMembershipDoesNotChange(string? to, string? copy, string? expectedCopy)
    {
        AssertTransformation(_processor, CreateMessage(to, copy), expectedCopy);
    }

    [Theory]
    [InlineData("BLOCK@example.COM", "TARGET@EXAMPLE.COM", "")]
    [InlineData("block@sub.example.com; u@example.com", null, "Target@example.com")]
    [InlineData(
        "u@example.com; a@other.org; b@other.org; c@other.org",
        "Keep@other.org; TARGET@EXAMPLE.COM; SECOND@EXAMPLE.COM",
        "Keep@other.org; SECOND@EXAMPLE.COM;")]
    [InlineData(
        "u@example.com; a@other.org; b@other.org; block@other.org",
        "Keep@other.org",
        "Keep@other.org; Target@example.com;")]
    public void AppliesExceptionsWhenEitherTheRecipientsOrExceptionsSetIsSmaller(
        string to,
        string? copy,
        string expectedCopy)
    {
        var processor = new CopyProcessor(
        [
            new("EXAMPLE.COM", ["Target@example.com"], ["block@example.com", "second@example.com", "third@example.com"])
        ]);

        AssertTransformation(processor, CreateMessage(to, copy), expectedCopy);
    }

    [Fact]
    public void ComparesDomainsTargetsAndExceptionsIndependentlyOfTurkishCulture()
    {
        var previousCulture = CultureInfo.CurrentCulture;
        var previousUICulture = CultureInfo.CurrentUICulture;
        try
        {
            var turkish = CultureInfo.GetCultureInfo("tr-TR");
            CultureInfo.CurrentCulture = turkish;
            CultureInfo.CurrentUICulture = turkish;
            var processor = new CopyProcessor(
            [
                new("MIXI.TEST", ["add.i@mixi.test", "Second.I@MIXI.TEST"], ["EXCEPT.I@MIXI.TEST"])
            ]);

            AssertTransformation(
                processor,
                CreateMessage("ADD.I@mixi.test", "u@mixi.test"),
                "u@mixi.test; Second.I@MIXI.TEST;");
            AssertTransformation(
                processor,
                CreateMessage("except.i@mixi.test", "ADD.I@MIXI.TEST; second.i@mixi.test"),
                string.Empty);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUICulture;
        }
    }

    public static TheoryData<string?, string?> RecipientCombinations
    {
        get
        {
            string?[] toValues =
            [
                null,
                " \t ",
                "u@TBANK.RU; u@alfa.com; u@vtb.ru;",
                "i.ivanov@tbank.ru; u@vtb.ru",
                "a.andreev@alfa.com; v.veronickovna@tbank.ru",
                "u@sub.tbank.ru"
            ];
            string?[] copyValues =
            [
                null,
                "\t ",
                " \t u@ALFA.COM; u@vtb.ru ; \t",
                "t.tbankovich@tbank.ru; V.VERONICKOVNA@TBANK.RU; t.tbankovich@tbank.ru",
                "S.SERGEEV@ALFA.COM; v.vladislavovich@alfa.com; u@tbank.ru",
                "I.IVANOV@TBANK.RU; T.TBANKOVICH@TBANK.RU; Pass@other.com; pass@other.com;"
            ];
            var combinations = new TheoryData<string?, string?>();
            foreach (var to in toValues)
            {
                foreach (var copy in copyValues)
                {
                    combinations.Add(to, copy);
                }
            }

            return combinations;
        }
    }

    [Theory]
    [MemberData(nameof(RecipientCombinations))]
    public void ProcessingPreservesOtherFieldsAndIsIdempotent(string? to, string? copy)
    {
        var input = CreateMessage(to, copy);
        var original = input with { };
        var first = _processor.Process(input);
        var afterFirst = first with { };
        var second = _processor.Process(first);

        Assert.Equal(original, input);
        Assert.Equal(original, afterFirst with { Copy = copy });
        Assert.Equal(afterFirst, first);
        Assert.Equal(afterFirst, second);
    }

    private static EmailMessage CreateMessage(string? to, string? copy) =>
        new(
            From: "Unparsed sender",
            To: to,
            Copy: copy,
            BlindCopy: "Unparsed blind copy",
            Title: " \t Тема письма ",
            Body: "Строка 1\r\nСтрока 2");

    private static void AssertTransformation(CopyProcessor processor, EmailMessage input, string? expectedCopy)
    {
        var original = input with { };
        var expected = original with { Copy = expectedCopy };

        var result = processor.Process(input);

        Assert.Equal(expected, result);
        Assert.Equal(original, input);
    }
}
