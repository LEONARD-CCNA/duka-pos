using DukaPos.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DukaPos.Web.Pages;

public class ProductModel(Store store) : PageModel
{
    public Product? Product { get; private set; }

    public IReadOnlyList<Store.StockMove> History { get; private set; } = [];

    public string? Error { get; private set; }

    public static string VatName(VatClass vat) => vat switch
    {
        VatClass.Standard => "VAT 16%",
        VatClass.ZeroRated => "Zero-rated",
        _ => "Exempt",
    };

    public IActionResult OnGet(long id) => Load(id) ? Page() : NotFound();

    public IActionResult OnPostPrice(long id, string? price) => Manage(id, me =>
    {
        if (!Money.TryParse(price, out decimal amount))
        {
            throw new PosException("Enter the price in shillings, like 120 or 89.50.");
        }

        Product p = store.ChangePrice(me, id, amount);
        return $"{p.Name} now costs {Money.Kes(p.Price)}.";
    });

    public IActionResult OnPostReceive(long id, int quantity, string? note) => Manage(id, me =>
    {
        Product p = store.ReceiveStock(me, id, quantity, note);
        return $"Added {quantity}. {p.Stock} {p.Name} in stock.";
    });

    public IActionResult OnPostCount(long id, int counted, string? reason) => Manage(id, me =>
    {
        Product p = store.CountStock(me, id, counted, reason ?? "");
        return $"Stock of {p.Name} set to {p.Stock}.";
    });

    private IActionResult Manage(long id, Func<User, string> action)
    {
        if (!User.IsManager())
        {
            return Forbid();
        }

        try
        {
            TempData["Message"] = action(User.CurrentUser(store));
            return RedirectToPage(new { id });
        }
        catch (PosException e)
        {
            Error = e.Message;
            if (!Load(id))
            {
                return NotFound();
            }

            Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            return Page();
        }
    }

    private bool Load(long id)
    {
        Product = store.FindProduct(id);
        if (Product is null)
        {
            return false;
        }

        History = store.StockHistory(id);
        return true;
    }
}
