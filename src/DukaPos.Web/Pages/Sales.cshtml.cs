using DukaPos.Core;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DukaPos.Web.Pages;

public class SalesModel(Store store) : PageModel
{
    public DateOnly Day { get; private set; }

    public IReadOnlyList<Sale> Sales { get; private set; } = [];

    public void OnGet(DateOnly? day)
    {
        Day = day ?? store.Today;
        Sales = store.SalesOn(Day);
    }
}
