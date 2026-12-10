using Xunit;

namespace Anserem.EmailRules.Tests;

public sealed class RecipientParsingTests
{
    private readonly CopyProcessor _processor = AssignmentRules.CreateProcessor();

    [Theory]
    [InlineData(" \t a.b+Tag@bank-1.example ; second@example.org \t ")]
    [InlineData(" \t a.b+Tag@bank-1.example ; second@example.org ; \t ")]
    public void AcceptsDotAtomsHyphenatedDnsLabelsAndOptionalTrailingSeparator(string copy)
    {
        var input = new EmailMessage(To: "\t u+tag@VTB.RU ; \t ", Copy: copy);

        var result = _processor.Process(input);

        Assert.Equal(
            new EmailMessage(
                To: "\t u+tag@VTB.RU ; \t ",
                Copy: "a.b+Tag@bank-1.example; second@example.org; a.aleksandrov@vtb.ru;"),
            result);
    }

    [Fact]
    public void AcceptsAsciiAtextPunctuationInLocalPart()
    {
        const string recipient = "az09!#$%&'*+-/=?^_\u0060{|}~@example.com";
        var input = new EmailMessage(To: "u@vtb.ru", Copy: recipient);

        var result = _processor.Process(input);

        Assert.Equal(input with { Copy = recipient + "; a.aleksandrov@vtb.ru;" }, result);
    }

    [Theory]
    [InlineData(";", 1)]
    [InlineData(";a@b.com", 1)]
    [InlineData("a@b.com;;c@d.com", 2)]
    [InlineData("a@b.com; \t ;", 2)]
    [InlineData("a@b.com;;", 2)]
    [InlineData(".a@b.com", 1)]
    [InlineData("a.@b.com", 1)]
    [InlineData("a..b@c.com", 1)]
    [InlineData("a@-b.com", 1)]
    [InlineData("a@b-.com", 1)]
    [InlineData("a@b_c.com", 1)]
    [InlineData("a@b..com", 1)]
    [InlineData("a@b.com.", 1)]
    [InlineData("Name <a@b.com>", 1)]
    [InlineData("\"a\"@b.com", 1)]
    [InlineData("a(comment)@b.com", 1)]
    [InlineData("a@b.com,c@d.com", 1)]
    [InlineData("a @b.com", 1)]
    [InlineData("a@@b.com", 1)]
    [InlineData("a@", 1)]
    [InlineData("é@b.com", 1)]
    [InlineData("a@é.com", 1)]
    [InlineData("\u00A0", 1)]
    [InlineData("\u00A0a@b.com", 1)]
    [InlineData("\ra@b.com", 1)]
    [InlineData("a@b.com\n", 1)]
    [InlineData("a@b.com; c\rd@e.com", 2)]
    [InlineData("a@b.com; c@d.com; e@f.com\n", 3)]
    public void RejectsInvalidAddressesAndLocatesTheErrorInEitherField(string value, int index)
    {
        AssertRecipientError(new EmailMessage(To: value, Copy: "u@vtb.ru"), nameof(EmailMessage.To), index);
        AssertRecipientError(new EmailMessage(To: "u@vtb.ru", Copy: value), nameof(EmailMessage.Copy), index);
    }

    [Fact]
    public void ValidatesRecipientsEvenWhenNoRulesAreConfigured()
    {
        var processor = new CopyProcessor([]);

        var error = Assert.Throws<RecipientFormatException>(
            () => processor.Process(new EmailMessage(To: "u@vtb.ru", Copy: "a@b.com;;c@d.com")));

        Assert.Equal(nameof(EmailMessage.Copy), error.FieldName);
        Assert.Equal(2, error.RecipientIndex);
    }

    [Fact]
    public void RejectsNullMessage()
    {
        Assert.Throws<ArgumentNullException>(() => _processor.Process(null!));
    }

    private void AssertRecipientError(EmailMessage input, string field, int index)
    {
        var original = input with { };

        var error = Assert.Throws<RecipientFormatException>(() => _processor.Process(input));

        Assert.Equal(field, error.FieldName);
        Assert.Equal(index, error.RecipientIndex);
        Assert.Equal(original, input);
    }
}
