namespace Anserem.EmailRules;

public sealed class RecipientFormatException : FormatException
{
    public RecipientFormatException(string fieldName, int recipientIndex)
        : base($"Invalid recipient {recipientIndex} in the {fieldName} field.")
    {
        FieldName = fieldName;
        RecipientIndex = recipientIndex;
    }

    public string FieldName { get; }

    public int RecipientIndex { get; }
}
