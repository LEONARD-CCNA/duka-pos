using DukaPos.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DukaPos.Web.Pages;

public class ReceiptModel(Store store, ShopInfo shop) : PageModel
{
    public Sale Sale { get; private set; } = null!;

    public ShopInfo Shop => shop;

    public string? Error { get; private set; }

    public IActionResult OnGet(string? number)
    {
        Sale? sale = store.FindSale(number ?? "");
        if (sale is null)
        {
            return NotFound();
        }

        Sale = sale;
        return Page();
    }

    public IActionResult OnPostRefund(string? number, string? reason)
    {
        if (!User.IsManager())
        {
            return Forbid();
        }

        try
        {
            Sale done = store.Refund(User.CurrentUser(store), number ?? "", reason ?? "");
            TempData["Message"] = $"Refunded. Give the customer {Money.Kes(done.Total)}.";
            return RedirectToPage(new { number = done.Number });
        }
        catch (PosException e)
        {
            Error = e.Message;
            Sale = store.FindSale(number ?? "") ?? throw new InvalidOperationException("Sale vanished", e);
            Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            return Page();
        }
    }
}
