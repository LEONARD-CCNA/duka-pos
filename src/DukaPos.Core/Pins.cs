using System.Security.Cryptography;

namespace DukaPos.Core;

/// <summary>Staff sign in with a name and a 4 to 6 digit PIN. PINs are stored only as salted PBKDF2 hashes.</summary>
public static class Pins
{
    private const int Iterations = 100_000;
    private const int SaltBytes = 16;
    private const int HashBytes = 32;

    /// <summary>Explains what's wrong with a new PIN, or returns null if it's acceptable.</summary>
    public static string? Problem(string? pin)
    {
        if (pin is null || pin.Length < 4 || pin.Length > 6 || !pin.All(char.IsAsciiDigit))
        {
            return "A PIN is 4 to 6 digits.";
        }

        if (pin.Distinct().Count() == 1)
        {
            return "A PIN can't be the same digit repeated.";
        }

        bool up = true, down = true;
        for (int i = 1; i < pin.Length; i++)
        {
            up &= pin[i] == pin[i - 1] + 1;
            down &= pin[i] == pin[i - 1] - 1;
        }

        return up || down ? "A PIN can't be a run of digits like 1234." : null;
    }

    public static string Hash(string pin)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltBytes);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(pin, salt, Iterations, HashAlgorithmName.SHA256, HashBytes);
        return $"pbkdf2-sha256${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string pin, string stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        string[] parts = stored.Split('$');
        if (parts.Length != 4 || parts[0] != "pbkdf2-sha256" || !int.TryParse(parts[1], out int iterations))
        {
            return false;
        }

        byte[] salt = Convert.FromBase64String(parts[2]);
        byte[] expected = Convert.FromBase64String(parts[3]);
        byte[] actual = Rfc2898DeriveBytes.Pbkdf2(pin, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}
