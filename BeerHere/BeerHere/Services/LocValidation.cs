using System.ComponentModel.DataAnnotations;

namespace BeerHere.Services;

// Validation attributes whose Swedish message is translated into the visitor's language when it is shown.

public sealed class LocRequiredAttribute : RequiredAttribute
{
    public override string FormatErrorMessage(string name) => Loc.Translate(ErrorMessageString);
}

public sealed class LocEmailAddressAttribute : DataTypeAttribute
{
    private static readonly EmailAddressAttribute Inner = new();
    public LocEmailAddressAttribute() : base(DataType.EmailAddress) { }
    public override bool IsValid(object? value) => Inner.IsValid(value);
    public override string FormatErrorMessage(string name) => Loc.Translate(ErrorMessageString);
}

public sealed class LocMinLengthAttribute(int length) : MinLengthAttribute(length)
{
    public override string FormatErrorMessage(string name) => Loc.Translate(ErrorMessageString);
}

public sealed class LocStringLengthAttribute(int max) : StringLengthAttribute(max)
{
    public override string FormatErrorMessage(string name) => Loc.Translate(ErrorMessageString);
}
