using DukaPos.Core;

namespace DukaPos.Tests;

public class RulesTests
{
    [Theory]
    [InlineData("2468", null)]
    [InlineData("905172", null)]
    [InlineData("123", "A PIN is 4 to 6 digits.")]
    [InlineData("1234567", "A PIN is 4 to 6 digits.")]
    [InlineData("12a4", "A PIN is 4 to 6 digits.")]
    [InlineData("0000", "A PIN can't be the same digit repeated.")]
    [InlineData("1234", "A PIN can't be a run of digits like 1234.")]
    [InlineData("98765", "A PIN can't be a run of digits like 1234.")]
    public void Pins_reject_guessable_ones(string pin, string? problem) => Assert.Equal(problem, Pins.Problem(pin));

    [Fact]
    public void Pins_are_salted_hashes_that_verify()
    {
        string a = Pins.Hash("2468"), b = Pins.Hash("2468");
        Assert.NotEqual(a, b);
        Assert.DoesNotContain("2468", a, StringComparison.Ordinal);
        Assert.True(Pins.Verify("2468", a));
        Assert.False(Pins.Verify("2469", a));
        Assert.False(Pins.Verify("2468", "garbage"));
    }

    [Theory]
    [InlineData("5000112637922", true)]
    [InlineData("5000112637923", false)]
    [InlineData("96385074", true)]
    [InlineData("036000291452", true)]
    public void Barcode_check_digits(string code, bool ok) => Assert.Equal(ok, Barcodes.CheckDigitOk(code));

    [Theory]
    [InlineData("5000112637922", null)]
    [InlineData("101", null)]
    [InlineData("12", "A shop code needs at least 3 digits.")]
    [InlineData("12AB", "A barcode is up to 14 digits.")]
    [InlineData("", "A barcode is up to 14 digits.")]
    public void Barcode_problems(string code, string? problem) => Assert.Equal(problem, Barcodes.Problem(code));

    [Fact]
    public void Shop_labels_get_a_check_digit() => Assert.Equal("2000000000015", Barcodes.WithCheckDigit("200000000001"));

    [Theory]
    [InlineData(116, VatClass.Standard, 16)]
    [InlineData(380, VatClass.Standard, 52.41)]
    [InlineData(210, VatClass.ZeroRated, 0)]
    [InlineData(65, VatClass.Exempt, 0)]
    public void Vat_is_taken_out_of_inclusive_prices(decimal gross, VatClass vat, decimal expected) =>
        Assert.Equal(expected, Money.VatIn(gross, vat));

    [Theory]
    [InlineData("1,250", 1250)]
    [InlineData("99.5", 99.5)]
    [InlineData("KES 300", 300)]
    [InlineData(" 40 ", 40)]
    public void Typed_amounts_are_read(string text, decimal expected)
    {
        Assert.True(Money.TryParse(text, out decimal amount));
        Assert.Equal(expected, amount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-5")]
    [InlineData("1.005")]
    public void Bad_amounts_are_refused(string text) => Assert.False(Money.TryParse(text, out _));

    [Fact]
    public void Amounts_are_formatted_with_thousands() => Assert.Equal("KES 12,345.50", Money.Kes(12345.5m));

    [Theory]
    [InlineData("TLK3Q9XB2M", true)]
    [InlineData(" tlk3q9xb2m ", true)]
    [InlineData("TLK3Q9XB2", false)]
    [InlineData("TLK3Q9-B2M", false)]
    public void Mpesa_codes(string code, bool ok) => Assert.Equal(ok, Mpesa.IsValidCode(code));
}
