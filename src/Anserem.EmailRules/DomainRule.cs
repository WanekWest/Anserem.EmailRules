namespace Anserem.EmailRules;

public sealed record DomainRule(
    string Domain,
    IReadOnlyList<string> AdditionalAddresses,
    IReadOnlyList<string> Exceptions);
