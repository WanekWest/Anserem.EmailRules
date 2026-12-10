namespace Anserem.EmailRules;

public sealed class CopyProcessor
{
    private static readonly StringComparer AddressComparer = StringComparer.OrdinalIgnoreCase;

    private readonly ConfiguredRule[] _rules;

    public CopyProcessor(IEnumerable<DomainRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        var copiedRules = new List<ConfiguredRule>();
        var domains = new HashSet<string>(AddressComparer);

        foreach (var rule in rules)
        {
            var ruleIndex = copiedRules.Count + 1;
            if (rule is null || !RecipientParser.IsDomain(rule.Domain.AsSpan()))
            {
                throw new ArgumentException($"Rule {ruleIndex} must specify a valid domain.", nameof(rules));
            }

            if (!domains.Add(rule.Domain))
            {
                throw new ArgumentException($"Rule {ruleIndex} repeats domain '{rule.Domain}'.", nameof(rules));
            }

            var additions = CopyAddresses(
                rule.AdditionalAddresses, rule.Domain, nameof(DomainRule.AdditionalAddresses), nameof(rules));
            var exceptions = CopyAddresses(
                rule.Exceptions, rule.Domain, nameof(DomainRule.Exceptions), nameof(rules)).ToHashSet(AddressComparer);

            if (exceptions.Overlaps(additions))
            {
                throw new ArgumentException($"Rule for '{rule.Domain}' lists the same address as an addition and an exception.", nameof(rules));
            }

            copiedRules.Add(new ConfiguredRule(rule.Domain, additions, exceptions));
        }

        _rules = copiedRules.ToArray();
    }

    public EmailMessage Process(EmailMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        var to = RecipientParser.Parse(message.To, nameof(EmailMessage.To));
        var copy = RecipientParser.Parse(message.Copy, nameof(EmailMessage.Copy));
        var originalAddresses = new HashSet<string>(AddressComparer);
        var originalDomains = new HashSet<string>(AddressComparer);
        IndexRecipients(to, originalAddresses, originalDomains);
        IndexRecipients(copy, originalAddresses, originalDomains);

        HashSet<string>? removals = null;
        var additions = new List<string>();
        foreach (var rule in _rules)
        {
            if (rule.AdditionalAddresses.Length == 0 || !originalDomains.Contains(rule.Domain))
            {
                continue;
            }

            // Overlaps enumerates its argument, so pass the smaller set.
            var hasException = rule.Exceptions.Count != 0
                && (originalAddresses.Count < rule.Exceptions.Count
                    ? rule.Exceptions.Overlaps(originalAddresses)
                    : originalAddresses.Overlaps(rule.Exceptions));
            if (hasException)
            {
                if (copy.Count != 0)
                {
                    foreach (var additionalAddress in rule.AdditionalAddresses)
                    {
                        if (originalAddresses.Contains(additionalAddress))
                        {
                            (removals ??= new HashSet<string>(AddressComparer)).Add(additionalAddress);
                        }
                    }
                }

                continue;
            }

            foreach (var additionalAddress in rule.AdditionalAddresses)
            {
                if (!originalAddresses.Contains(additionalAddress))
                {
                    additions.Add(additionalAddress);
                }
            }
        }

        var removedCount = 0;
        if (removals is not null)
        {
            // Keep the predicate's closure inside the removal branch.
            var addressesToRemove = removals;
            removedCount = copy.RemoveAll(recipient => addressesToRemove.Contains(recipient.Address));
        }

        if (removedCount == 0 && additions.Count == 0 && IsCanonicalCopy(message.Copy, copy))
        {
            return message;
        }

        return message with { Copy = FormatCopy(copy, additions) };
    }

    private static void IndexRecipients(
        List<Recipient> recipients, HashSet<string> addresses, HashSet<string> domains)
    {
        foreach (var recipient in recipients)
        {
            addresses.Add(recipient.Address);
            domains.Add(recipient.Domain);
        }
    }

    private static bool IsCanonicalCopy(string? value, List<Recipient> recipients)
    {
        if (recipients.Count == 0)
        {
            return string.IsNullOrEmpty(value);
        }

        if (recipients.Count == 1)
        {
            return string.Equals(value, recipients[0].Address, StringComparison.Ordinal);
        }

        var remaining = value.AsSpan();
        for (var index = 0; index < recipients.Count; index++)
        {
            var address = recipients[index].Address;
            if (!remaining.StartsWith(address, StringComparison.Ordinal))
            {
                return false;
            }

            remaining = remaining[address.Length..];
            var separator = index == recipients.Count - 1 ? ";" : "; ";
            if (!remaining.StartsWith(separator, StringComparison.Ordinal))
            {
                return false;
            }

            remaining = remaining[separator.Length..];
        }

        return remaining.IsEmpty;
    }

    private static string FormatCopy(List<Recipient> copy, List<string> additions)
    {
        var count = checked(copy.Count + additions.Count);
        if (count == 0)
        {
            return string.Empty;
        }

        if (count == 1)
        {
            return copy.Count == 1 ? copy[0].Address : additions[0];
        }

        var length = checked((count - 1) * "; ".Length + ";".Length);
        foreach (var recipient in copy)
        {
            length = checked(length + recipient.Address.Length);
        }

        foreach (var address in additions)
        {
            length = checked(length + address.Length);
        }

        return string.Create(length, (Copy: copy, Additions: additions), static (remaining, state) =>
        {
            foreach (var recipient in state.Copy)
            {
                remaining = WriteAddress(remaining, recipient.Address);
            }

            foreach (var address in state.Additions)
            {
                remaining = WriteAddress(remaining, address);
            }
        });
    }

    private static Span<char> WriteAddress(Span<char> remaining, string address)
    {
        address.AsSpan().CopyTo(remaining);
        remaining = remaining[address.Length..];
        remaining[0] = ';';
        if (remaining.Length == 1)
        {
            return Span<char>.Empty;
        }

        remaining[1] = ' ';
        return remaining[2..];
    }

    private static string[] CopyAddresses(
        IReadOnlyList<string> addresses, string domain, string listName, string rulesParameterName)
    {
        if (addresses is null)
        {
            throw new ArgumentException($"{listName} for '{domain}' must be a list.", rulesParameterName);
        }

        var copy = new string[addresses.Count];
        var seen = new HashSet<string>(AddressComparer);
        for (var index = 0; index < copy.Length; index++)
        {
            var address = addresses[index];
            if (!RecipientParser.TryGetDomain(address.AsSpan(), out var addressDomain)
                || !addressDomain.Equals(domain.AsSpan(), StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    $"Address {index + 1} in {listName} must be a valid address in '{domain}'.", rulesParameterName);
            }

            if (!seen.Add(address))
            {
                throw new ArgumentException(
                    $"Address {index + 1} in {listName} repeats an address for '{domain}'.", rulesParameterName);
            }

            copy[index] = address;
        }

        return copy;
    }

    private sealed record ConfiguredRule(string Domain, string[] AdditionalAddresses, HashSet<string> Exceptions);
}
