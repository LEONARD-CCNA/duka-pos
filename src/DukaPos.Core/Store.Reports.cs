namespace DukaPos.Core;

public sealed partial class Store
{
    public sealed record DayReport(
        DateOnly Day,
        int SalesCount,
        int ItemsSold,
        decimal Gross,
        decimal Cash,
        decimal Mpesa,
        int RefundCount,
        decimal Refunds,
        IReadOnlyList<VatLine> Vat,
        IReadOnlyList<(string Cashier, int Sales, decimal Total)> ByCashier,
        IReadOnlyList<(string Product, int Quantity, decimal Total)> TopProducts)
    {
        /// <summary>What should be in the drawer and the M-Pesa till after refunds, which are paid in cash.</summary>
        public decimal Net => Gross - Refunds;

        public decimal CashExpected => Cash - Refunds;
    }

    /// <summary>
    /// The end-of-day report: sales finished that day, how they were paid, the VAT in them, and refunds given that day
    /// (which may be for sales from earlier days). Refunds are paid out in cash, so they come off the cash expected.
    /// </summary>
    public DayReport Day(DateOnly day)
    {
        IReadOnlyList<Sale> sales = SalesOn(day);
        List<Sale> refunds = RefundsOn(day);
        var lines = sales.SelectMany(s => s.Lines).ToList();
        // VAT is worked out per sale, as on each receipt, then added up, so the report matches the receipts to the cent.
        var vat = sales.SelectMany(s => s.VatBreakdown).GroupBy(v => v.Vat).OrderBy(g => g.Key)
            .Select(g => new VatLine(g.Key, g.Sum(v => v.Gross), g.Sum(v => v.VatAmount)))
            .ToList();
        return new DayReport(
            day,
            sales.Count,
            lines.Sum(l => l.Quantity),
            sales.Sum(s => s.Total),
            sales.SelectMany(s => s.Payments).Where(p => p.Method == PaymentMethod.Cash).Sum(p => p.Amount),
            sales.SelectMany(s => s.Payments).Where(p => p.Method == PaymentMethod.Mpesa).Sum(p => p.Amount),
            refunds.Count,
            refunds.Sum(s => s.Total),
            vat,
            sales.GroupBy(s => s.CashierName).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => (g.Key, g.Count(), g.Sum(s => s.Total))).ToList(),
            lines.GroupBy(l => l.Name).Select(g => (g.Key, g.Sum(l => l.Quantity), g.Sum(l => l.Total)))
                .OrderByDescending(t => t.Item3).ThenBy(t => t.Key, StringComparer.Ordinal).Take(5).ToList());
    }

    private List<Sale> RefundsOn(DateOnly day) => ReadOnly(c =>
    {
        (string from, string to) = DayRange(day);
        using var cmd = Database.Command(c, null,
            "SELECT id FROM sales WHERE refunded_at >= $f AND refunded_at < $t ORDER BY refunded_at", ("$f", from), ("$t", to));
        var ids = new List<long>();
        using (var r = cmd.ExecuteReader())
        {
            while (r.Read())
            {
                ids.Add(r.GetInt64(0));
            }
        }

        return ids.Select(id => LoadSale(c, null, id)!).ToList();
    });
}
