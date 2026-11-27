namespace BeerHere.Domain.SharedKernel;

internal static class Guard
{
    public static string NotBlank(string? value, string name, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new DomainException($"{name} får inte vara tomt.");
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
            throw new DomainException($"{name} får vara högst {maxLength} tecken.");
        return trimmed;
    }
}
