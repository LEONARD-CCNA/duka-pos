using System.Globalization;
using System.Security.Claims;
using DukaPos.Core;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DukaPos.Web.Pages;

public class LoginModel(Store store) : PageModel
{
    [BindProperty]
    public string? Name { get; set; }

    [BindProperty]
    public string? Pin { get; set; }

    public string? Error { get; private set; }

    public IActionResult OnGet() => store.HasUsers() ? Page() : RedirectToPage("/Setup");

    public async Task<IActionResult> OnPostAsync(string? returnUrl)
    {
        User user;
        try
        {
            user = store.SignIn(Name ?? "", Pin ?? "");
        }
        catch (PosException e)
        {
            Error = e.Message;
            return Page();
        }

        await SignInAsync(HttpContext, user);
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl : "/");
    }

    internal static Task SignInAsync(HttpContext http, User user)
    {
        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString(CultureInfo.InvariantCulture)),
                new Claim(ClaimTypes.Name, user.Name),
                new Claim(ClaimTypes.Role, user.Role.ToString()),
            ],
            CookieAuthenticationDefaults.AuthenticationScheme);
        return http.SignInAsync(new ClaimsPrincipal(identity));
    }
}
