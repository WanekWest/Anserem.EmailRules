namespace Anserem.EmailRules;

public sealed record EmailMessage(
    string? From = null,
    string? To = null,
    string? Copy = null,
    string? BlindCopy = null,
    string? Title = null,
    string? Body = null);
