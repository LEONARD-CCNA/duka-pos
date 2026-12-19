using DukaPos.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DukaPos.Web.Pages;

public class StaffModel(Store store) : PageModel
{
    public IReadOnlyList<User> Staff { get; private set; } = [];

    public string? Error { get; private set; }

    public void OnGet() => Staff = store.Users();

    public IActionResult OnPost(string? name, Role role, string? pin)
    {
        try
        {
            User added = store.AddUser(User.CurrentUser(store), name ?? "", role, pin ?? "");
            TempData["Message"] = $"Added {added.Name}.";
            return RedirectToPage();
        }
        catch (PosException e)
        {
            Error = e.Message;
            Staff = store.Users();
            Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            return Page();
        }
    }
}
