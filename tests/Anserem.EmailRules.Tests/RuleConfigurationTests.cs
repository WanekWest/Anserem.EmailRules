using Xunit;

namespace Anserem.EmailRules.Tests;

public sealed class RuleConfigurationTests
{
    [Fact]
    public void RejectsNullRuleCollection()
    {
        Assert.ThrowsAny<ArgumentException>(() => new CopyProcessor(null!));
    }

    [Fact]
    public void RejectsNullRuleElement()
    {
        Assert.ThrowsAny<ArgumentException>(() => new CopyProcessor([null!]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" example.com")]
    [InlineData("-example.com")]
    [InlineData("sub..example.com")]
    [InlineData("user@example.com")]
    [InlineData("exámple.com")]
    public void RejectsInvalidRuleDomains(string? domain)
    {
        Assert.ThrowsAny<ArgumentException>(() => new CopyProcessor([new(domain!, [], [])]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RejectsNullAddressLists(bool exceptionList)
    {
        var rule = exceptionList
            ? new DomainRule("example.com", [], null!)
            : new DomainRule("example.com", null!, []);

        Assert.ThrowsAny<ArgumentException>(() => new CopyProcessor([rule]));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(null, true)]
    [InlineData("", false)]
    [InlineData("", true)]
    [InlineData("bad..atom@example.com", false)]
    [InlineData("bad..atom@example.com", true)]
    [InlineData("name@another.com", false)]
    [InlineData("name@another.com", true)]
    [InlineData("name@sub.example.com", false)]
    [InlineData("name@sub.example.com", true)]
    public void RejectsInvalidAddressesInEitherRuleList(string? address, bool exceptionList)
    {
        var rule = exceptionList
            ? new DomainRule("example.com", [], [address!])
            : new DomainRule("example.com", [address!], []);

        Assert.ThrowsAny<ArgumentException>(() => new CopyProcessor([rule]));
    }

    [Fact]
    public void RejectsDuplicateDomainsAcrossCasing()
    {
        DomainRule[] rules = [new("example.com", [], []), new("EXAMPLE.COM", [], [])];

        Assert.ThrowsAny<ArgumentException>(() => new CopyProcessor(rules));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RejectsDuplicateAddressesAcrossCasingInEitherRuleList(bool exceptionList)
    {
        string[] duplicates = ["Target@example.com", "target@EXAMPLE.COM"];
        var rule = exceptionList
            ? new DomainRule("example.com", [], duplicates)
            : new DomainRule("example.com", duplicates, []);

        Assert.ThrowsAny<ArgumentException>(() => new CopyProcessor([rule]));
    }

    [Fact]
    public void RejectsOverlapBetweenTargetsAndExceptionsAcrossCasing()
    {
        var rule = new DomainRule("example.com", ["Target@example.com"], ["target@EXAMPLE.COM"]);

        Assert.ThrowsAny<ArgumentException>(() => new CopyProcessor([rule]));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("\t  ", "")]
    [InlineData("\t v@EXAMPLE.COM ; ", "v@EXAMPLE.COM")]
    [InlineData("v@EXAMPLE.COM;v@example.com ", "v@EXAMPLE.COM; v@example.com;")]
    public void CanonicalizesCopyWithEmptyRuleCollectionAndEmptyAddressLists(string? copy, string? expectedCopy)
    {
        var noRules = new CopyProcessor([]);
        var emptyRule = new CopyProcessor([new("EXAMPLE.COM", [], [])]);
        var input = new EmailMessage(To: " u@example.com ; ", Copy: copy);
        var expected = input with { Copy = expectedCopy };
        var original = input with { };

        Assert.Equal(expected, noRules.Process(input));
        Assert.Equal(expected, emptyRule.Process(input));
        Assert.Equal(original, input);
    }

    [Fact]
    public void CopiesRuleCollectionAndBothAddressListsAtConstruction()
    {
        var targets = new List<string> { "Original@example.com" };
        var exceptions = new List<string> { "Exception@example.com" };
        var rules = new List<DomainRule> { new("example.com", targets, exceptions) };
        var processor = new CopyProcessor(rules);
        var addition = new EmailMessage(To: "u@example.com");
        var removal = new EmailMessage(To: "Exception@example.com", Copy: "Original@example.com");

        targets[0] = "Replacement@example.com";
        exceptions[0] = "Other@example.com";
        rules[0] = new DomainRule("example.com", ["Changed@example.com"], []);

        Assert.Equal(new EmailMessage(To: "u@example.com", Copy: "Original@example.com"), processor.Process(addition));
        Assert.Equal(new EmailMessage(To: "Exception@example.com", Copy: ""), processor.Process(removal));
    }
}
