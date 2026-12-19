using DukaPos.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DukaPos.Web.Pages;

public class ProductsModel(Store store) : PageModel
{
    public sealed record NewProduct(string? Barcode, string? Name, string? Price, VatClass Vat = VatClass.Standard, int Stock = 0, int Reorder = 5);

    public string? Query { get; private set; }

    public IReadOnlyList<Product> Products { get; private set; } = [];

    public IReadOnlyList<Product> Low { get; private set; } = [];

    public NewProduct Form { get; private set; } = new(null, null, null);

    public string? Error { get; private set; }

    public void OnGet(string? q) => Load(q);

    public IActionResult OnPostAdd(NewProduct form)
    {
        ArgumentNullException.ThrowIfNull(form);
        if (!User.IsManager())
        {
            return Forbid();
        }

        try
        {
            if (!Money.TryParse(form.Price, out decimal price))
            {
                throw new PosException("Enter the price in shillings, like 120 or 89.50.");
            }

            Product p = store.AddProduct(User.CurrentUser(store), form.Barcode ?? "", form.Name ?? "", price, form.Vat, form.Stock, form.Reorder);
            TempData["Message"] = $"Added {p.Name}.";
            return RedirectToPage();
        }
        catch (PosException e)
        {
            Error = e.Message;
            Form = form;
            Load(null);
            Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            return Page();
        }
    }

    private void Load(string? q)
    {
        Query = q;
        Products = store.Products(q);
        Low = store.LowStock();
    }
}
