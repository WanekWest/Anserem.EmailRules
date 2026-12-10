namespace Anserem.EmailRules;

internal readonly record struct Recipient(string Address, string Domain);

internal static class RecipientParser
{
    private const string AtomPunctuation = "!#$%&'*+-/=?^_`{|}~";

    internal static List<Recipient> Parse(string? field, string fieldName)
    {
        var recipients = new List<Recipient>();
        var remaining = field.AsSpan();

        while (!remaining.IsEmpty)
        {
            var separatorIndex = remaining.IndexOf(';');
            var token = (separatorIndex < 0 ? remaining : remaining[..separatorIndex]).Trim(" \t".AsSpan());

            if (token.IsEmpty && separatorIndex < 0)
            {
                break;
            }

            if (!TryGetDomain(token, out var domain))
            {
                throw new RecipientFormatException(fieldName, recipients.Count + 1);
            }

            recipients.Add(new Recipient(token.ToString(), domain.ToString()));

            if (separatorIndex < 0)
            {
                break;
            }

            remaining = remaining[(separatorIndex + 1)..];
        }

        return recipients;
    }

    internal static bool TryGetDomain(ReadOnlySpan<char> address, out ReadOnlySpan<char> domain)
    {
        var atIndex = address.IndexOf('@');
        if (atIndex <= 0 || !IsLocalPart(address[..atIndex]))
        {
            domain = default;
            return false;
        }

        domain = address[(atIndex + 1)..];
        return IsDomain(domain);
    }

    internal static bool IsDomain(ReadOnlySpan<char> domain)
    {
        while (!domain.IsEmpty)
        {
            var dotIndex = domain.IndexOf('.');
            var label = dotIndex < 0 ? domain : domain[..dotIndex];

            if (label.IsEmpty || !char.IsAsciiLetterOrDigit(label[0]) || !char.IsAsciiLetterOrDigit(label[^1]))
            {
                return false;
            }

            foreach (var character in label)
            {
                if (!char.IsAsciiLetterOrDigit(character) && character != '-')
                {
                    return false;
                }
            }

            if (dotIndex < 0)
            {
                return true;
            }

            domain = domain[(dotIndex + 1)..];
        }

        return false;
    }

    private static bool IsLocalPart(ReadOnlySpan<char> localPart)
    {
        var atomIsEmpty = true;
        foreach (var character in localPart)
        {
            if (character == '.')
            {
                if (atomIsEmpty)
                {
                    return false;
                }

                atomIsEmpty = true;
            }
            else if (char.IsAsciiLetterOrDigit(character) || AtomPunctuation.Contains(character))
            {
                atomIsEmpty = false;
            }
            else
            {
                return false;
            }
        }

        return !atomIsEmpty;
    }
}
