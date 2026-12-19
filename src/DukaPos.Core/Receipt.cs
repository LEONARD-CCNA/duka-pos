using System.Globalization;
using System.Text;

namespace DukaPos.Core;

/// <summary>A plain-text receipt, 40 characters wide, the width of an 80mm thermal printer.</summary>
public static class Receipt
{
    public const int Width = 40;

    private static readonly Dictionary<VatClass, (string Code, string Label)> VatCodes = new()
    {
        [VatClass.Standard] = ("A", "16%"),
        [VatClass.ZeroRated] = ("Z", "0%"),
        [VatClass.Exempt] = ("E", "exempt"),
    };

    public static string Render(Sale sale, ShopInfo shop)
    {
        ArgumentNullException.ThrowIfNull(sale);
        ArgumentNullException.ThrowIfNull(shop);
        var sb = new StringBuilder();
        void Line(string text = "") => sb.Append(text).Append('\n');
        void Rule() => Line(new string('-', Width));
        void Centre(string text) => Line(Fit(text).PadLeft((Width + Fit(text).Length) / 2));
        void Pair(string left, string right) => Line(Two(left, right));

        Centre(shop.Name);
        Centre(shop.Address);
        if (!string.IsNullOrWhiteSpace(shop.Phone))
        {
            Centre("Tel " + shop.Phone);
        }

        if (!string.IsNullOrWhiteSpace(shop.KraPin))
        {
            Centre("KRA PIN " + shop.KraPin);
        }

        Rule();
        DateTimeOffset when = sale.CompletedAt ?? sale.OpenedAt;
        Pair(sale.Number is null ? "Sale in progress" : "Sale " + sale.Number, when.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture));
        Line("Served by " + sale.CashierName);
        Rule();
        foreach (SaleLine l in sale.Lines)
        {
            Line(Fit(l.Name));
            Pair($"  {l.Quantity} x {Money.Format(l.UnitPrice)}", Money.Format(l.Total) + " " + VatCodes[l.Vat].Code);
        }

        Rule();
        Pair("TOTAL", Money.Kes(sale.Total));
        Line($"{sale.ItemCount} item{(sale.ItemCount == 1 ? "" : "s")}");
        foreach (Payment p in sale.Payments.Where(p => p.Method == PaymentMethod.Mpesa))
        {
            Pair("M-Pesa " + p.Reference, Money.Format(p.Amount));
        }

        if (sale.CashTendered > 0)
        {
            Pair("Cash", Money.Format(sale.CashTendered));
            Pair("Change", Money.Format(sale.Change));
        }

        Rule();
        foreach (VatLine v in sale.VatBreakdown)
        {
            (string code, string label) = VatCodes[v.Vat];
            Pair($"{code} {label} on {Money.Format(v.Gross)}", "VAT " + Money.Format(v.VatAmount));
        }

        Rule();
        if (sale.Status == SaleStatus.Refunded)
        {
            Centre("*** REFUNDED ***");
            if (sale.RefundedAt is { } at)
            {
                Centre(at.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture));
            }
        }

        Centre(shop.Footer);
        return sb.ToString();
    }

    private static string Fit(string text) => text.Length <= Width ? text : text[..(Width - 1)] + "~";

    private static string Two(string left, string right)
    {
        int room = Width - right.Length - 1;
        string l = left.Length > room ? left[..Math.Max(0, room)] : left;
        return l + new string(' ', Width - l.Length - right.Length) + right;
    }
}
