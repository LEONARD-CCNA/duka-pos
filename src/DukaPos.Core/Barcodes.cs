namespace DukaPos.Core;

/// <summary>Barcode rules. Manufacturer codes (EAN-8, UPC-A, EAN-13) carry a check digit; short shop codes don't.</summary>
public static class Barcodes
{
    public static string? Problem(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length > 14 || !code.All(char.IsAsciiDigit))
        {
            return "A barcode is up to 14 digits.";
        }

        if (code.Length < 3)
        {
            return "A shop code needs at least 3 digits.";
        }

        if (code.Length is 8 or 12 or 13 && !CheckDigitOk(code))
        {
            return "That barcode's last digit doesn't match the rest. Scan it again or check for a typing mistake.";
        }

        return null;
    }

    /// <summary>Adds the check digit to a code, for printing the shop's own EAN-13 labels from a 12-digit number.</summary>
    public static string WithCheckDigit(string digits)
    {
        ArgumentNullException.ThrowIfNull(digits);
        for (int d = 0; d <= 9; d++)
        {
            string candidate = digits + (char)('0' + d);
            if (CheckDigitOk(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("Unreachable: one of ten digits always fits.");
    }

    /// <summary>The GS1 check: from the right, digits are weighted 3, 1, 3, 1... and the total must end in 0.</summary>
    public static bool CheckDigitOk(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        int sum = 0;
        for (int i = 0; i < code.Length; i++)
        {
            int digit = code[code.Length - 1 - i] - '0';
            sum += i % 2 == 1 ? digit * 3 : digit;
        }

        return sum % 10 == 0;
    }
}
