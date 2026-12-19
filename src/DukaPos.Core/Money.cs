using System.Globalization;

namespace DukaPos.Core;

/// <summary>Kenya shilling amounts. Kept as decimal in code and whole cents in the database, never as floating point.</summary>
public static class Money
{
    public const decimal VatRate = 0.16m;

    public static decimal Round(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    public static long ToCents(decimal amount) => (long)Round(amount * 100);

    public static decimal FromCents(long cents) => cents / 100m;

    /// <summary>The VAT included in a VAT-inclusive amount: 16/116 of it at the standard rate.</summary>
    public static decimal VatIn(decimal gross, VatClass vat) =>
        vat == VatClass.Standard ? Round(gross * VatRate / (1 + VatRate)) : 0m;

    public static string Format(decimal amount) => amount.ToString("#,##0.00", CultureInfo.InvariantCulture);

    public static string Kes(decimal amount) => "KES " + Format(amount);

    /// <summary>Reads what a person typed: "1,250", "1250.5" or "KES 300".</summary>
    public static bool TryParse(string? text, out decimal amount)
    {
        amount = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string cleaned = text.Trim();
        if (cleaned.StartsWith("KES", StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned[3..].Trim();
        }

        cleaned = cleaned.Replace(",", "", StringComparison.Ordinal);
        if (!decimal.TryParse(cleaned, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal parsed))
        {
            return false;
        }

        if (decimal.Round(parsed, 2) != parsed)
        {
            return false;
        }

        amount = parsed;
        return true;
    }
}
