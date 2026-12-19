using System.Text.RegularExpressions;

namespace DukaPos.Core;

/// <summary>M-Pesa transaction codes, as printed on the customer's confirmation SMS: ten capital letters and digits.</summary>
public static partial class Mpesa
{
    [GeneratedRegex("^[A-Z0-9]{10}$")]
    private static partial Regex CodePattern();

    public static string Normalise(string? code) => (code ?? "").Trim().ToUpperInvariant();

    public static bool IsValidCode(string? code) => CodePattern().IsMatch(Normalise(code));
}
