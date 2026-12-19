namespace DukaPos.Core;

/// <summary>Sample staff and products, so the till can be tried straight away. Only used when the database is empty.</summary>
public static class Demo
{
    public const string ManagerName = "Amani";
    public const string ManagerPin = "2468";
    public const string CashierName = "Brian";
    public const string CashierPin = "1357";

    public static void Seed(Store store)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (store.HasUsers())
        {
            return;
        }

        User manager = store.CreateFirstManager(ManagerName, ManagerPin);
        store.AddUser(manager, CashierName, Role.Cashier, CashierPin);
        (string Name, decimal Price, VatClass Vat, int Stock, int Reorder)[] items =
        [
            ("Maize flour 2kg", 210m, VatClass.ZeroRated, 40, 10),
            ("Cooking oil 1L", 380m, VatClass.Standard, 24, 6),
            ("White bread 400g", 65m, VatClass.ZeroRated, 30, 10),
            ("Sugar 1kg", 190m, VatClass.Standard, 35, 10),
            ("Fresh milk 500ml", 65m, VatClass.Exempt, 48, 12),
            ("Tomatoes 1kg", 120m, VatClass.Exempt, 15, 5),
            ("Rice 2kg", 420m, VatClass.Standard, 18, 5),
            ("Bar soap 800g", 250m, VatClass.Standard, 4, 6),
            ("Eggs, tray of 30", 480m, VatClass.Exempt, 10, 3),
            ("Drinking water 1.5L", 80m, VatClass.Standard, 0, 12),
        ];
        for (int i = 0; i < items.Length; i++)
        {
            var (name, price, vat, stock, reorder) = items[i];
            // Prefix 20 is GS1's range for codes used only inside one shop, so these never clash with a real product.
            string code = Barcodes.WithCheckDigit($"2000000000{i:00}");
            store.AddProduct(manager, code, name, price, vat, stock, reorder);
        }
    }
}
