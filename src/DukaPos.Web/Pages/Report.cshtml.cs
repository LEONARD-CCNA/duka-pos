using DukaPos.Core;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DukaPos.Web.Pages;

public class ReportModel(Store store) : PageModel
{
    public Store.DayReport? Report { get; private set; }

    public void OnGet(DateOnly? day) => Report = store.Day(day ?? store.Today);
}
