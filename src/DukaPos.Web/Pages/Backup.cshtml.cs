using System.Globalization;
using DukaPos.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DukaPos.Web.Pages;

public class BackupModel(Store store) : PageModel
{
    public void OnGet()
    {
    }

    public IActionResult OnPost()
    {
        string path = Path.Combine(Path.GetTempPath(), $"duka-backup-{Guid.NewGuid():N}.db");
        try
        {
            store.BackUp(User.CurrentUser(store), path);
            // The temporary file goes away by itself once the download ends, however it ends.
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None, 81920, FileOptions.DeleteOnClose);
            return File(stream, "application/vnd.sqlite3", $"duka-{store.Now.ToString("yyyy-MM-dd-HHmm", CultureInfo.InvariantCulture)}.db");
        }
        catch
        {
            System.IO.File.Delete(path);
            throw;
        }
    }
}
