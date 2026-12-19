using DukaPos.Core;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DukaPos.Web.Pages;

public class AuditModel(Store store) : PageModel
{
    public IReadOnlyList<Store.AuditEntry> Entries { get; private set; } = [];

    public void OnGet() => Entries = store.AuditLog(200);
}
