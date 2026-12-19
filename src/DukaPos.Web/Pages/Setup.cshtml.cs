using DukaPos.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DukaPos.Web.Pages;

public class SetupModel(Store store) : PageModel
{
    [BindProperty]
    public string? Name { get; set; }

    [BindProperty]
    public string? Pin { get; set; }

    public string? Error { get; private set; }

    public IActionResult OnGet() => store.HasUsers() ? RedirectToPage("/Login") : Page();

    public async Task<IActionResult> OnPostAsync()
    {
        try
        {
            User manager = store.CreateFirstManager(Name ?? "", Pin ?? "");
            await LoginModel.SignInAsync(HttpContext, manager);
            TempData["Message"] = $"Welcome, {manager.Name}. Add your products next.";
            return RedirectToPage("/Products");
        }
        catch (PosException e)
        {
            Error = e.Message;
            return Page();
        }
    }
}
