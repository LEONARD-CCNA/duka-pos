namespace DukaPos.Core;

/// <summary>How VAT applies to a product under Kenya's VAT Act. Shelf prices include VAT.</summary>
public enum VatClass
{
    /// <summary>16%, most goods.</summary>
    Standard,

    /// <summary>0%: taxable, but at a rate of zero.</summary>
    ZeroRated,

    /// <summary>Outside VAT altogether.</summary>
    Exempt,
}

public enum Role
{
    Cashier,
    Manager,
}

public enum PaymentMethod
{
    Cash,
    Mpesa,
}

public enum SaleStatus
{
    Open,
    Completed,
    Refunded,
}

public sealed record User(long Id, string Name, Role Role);

public sealed record Product(
    long Id,
    string Barcode,
    string Name,
    decimal Price,
    VatClass Vat,
    int Stock,
    int ReorderLevel)
{
    public bool IsLow => Stock <= ReorderLevel;
}

public sealed record SaleLine(long ProductId, string Barcode, string Name, int Quantity, decimal UnitPrice, VatClass Vat)
{
    public decimal Total => UnitPrice * Quantity;
}

public sealed record Payment(PaymentMethod Method, decimal Amount, string? Reference);

public sealed record Sale(
    long Id,
    string? Number,
    long CashierId,
    string CashierName,
    SaleStatus Status,
    DateTimeOffset OpenedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<SaleLine> Lines,
    IReadOnlyList<Payment> Payments,
    decimal CashTendered,
    decimal Change,
    DateTimeOffset? RefundedAt,
    string? RefundReason)
{
    public decimal Total => Lines.Sum(l => l.Total);

    public int ItemCount => Lines.Sum(l => l.Quantity);

    /// <summary>VAT contained in the total, by class. Prices include VAT, so it is taken out of the price, not added.</summary>
    public IReadOnlyList<VatLine> VatBreakdown =>
        Lines.GroupBy(l => l.Vat)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                decimal gross = g.Sum(l => l.Total);
                return new VatLine(g.Key, gross, Money.VatIn(gross, g.Key));
            })
            .ToList();
}

public sealed record VatLine(VatClass Vat, decimal Gross, decimal VatAmount)
{
    public decimal Net => Gross - VatAmount;
}

/// <summary>What goes at the top of receipts. Set in appsettings.json under "Shop".</summary>
public sealed record ShopInfo(string Name, string Address, string? KraPin = null, string? Phone = null, string Footer = "Asante kwa kununua!")
{
    public static ShopInfo Demo { get; } = new("DUKA LA AMANI", "Thika Road, Roysambu, Nairobi", null, null, "Asante kwa kununua!");
}
