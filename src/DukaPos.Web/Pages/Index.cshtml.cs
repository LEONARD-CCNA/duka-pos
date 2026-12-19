using DukaPos.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DukaPos.Web.Pages;

public class TillModel(Store store) : PageModel
{
    public Sale? Sale { get; private set; }

    public string? Error { get; private set; }

    public string? Cash { get; private set; }

    public string? Mpesa { get; private set; }

    public string? MpesaCode { get; private set; }

    private User Me => User.CurrentUser(store);

    public void OnGet() => Sale = store.OpenSale(Me);

    public IActionResult OnPostScan(string? barcode, int? quantity) =>
        Act(() => store.Scan(Me, barcode ?? "", quantity ?? 1));

    public IActionResult OnPostQuantity(long productId, int quantity) =>
        Act(() => store.SetQuantity(Me, productId, quantity));

    public IActionResult OnPostVoid() => Act(() => store.VoidSale(Me));

    public IActionResult OnPostPay(string? cash, string? mpesa, string? mpesaCode)
    {
        Cash = cash;
        Mpesa = mpesa;
        MpesaCode = mpesaCode;
        decimal cashAmount = 0, mpesaAmount = 0;
        if ((!string.IsNullOrWhiteSpace(cash) && !Money.TryParse(cash, out cashAmount))
            || (!string.IsNullOrWhiteSpace(mpesa) && !Money.TryParse(mpesa, out mpesaAmount)))
        {
            return Fail("Enter amounts in shillings and cents, like 500 or 99.50.");
        }

        try
        {
            Sale done = store.Pay(Me, new Store.Tender(cashAmount, mpesaAmount, mpesaCode));
            TempData["Message"] = done.Change > 0 ? $"Paid. Give {Money.Kes(done.Change)} change." : "Paid.";
            return RedirectToPage("/Receipt", new { number = done.Number });
        }
        catch (PosException e)
        {
            return Fail(e.Message);
        }
    }

    /// <summary>Post, redirect, get: a refresh never repeats a scan.</summary>
    private IActionResult Act(Func<Sale> action)
    {
        try
        {
            action();
            return RedirectToPage();
        }
        catch (PosException e)
        {
            return Fail(e.Message);
        }
    }

    private PageResult Fail(string message)
    {
        Error = message;
        Sale = store.OpenSale(Me);
        Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
        return Page();
    }
}
