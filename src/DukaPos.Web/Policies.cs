using System.Security.Claims;
using DukaPos.Core;

namespace DukaPos.Web;

public static class Policies
{
    public const string Manager = "Manager";

    /// <summary>The signed-in member of staff, as the store knows them.</summary>
    public static User CurrentUser(this ClaimsPrincipal principal, Store store)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(store);
        long id = long.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!, System.Globalization.CultureInfo.InvariantCulture);
        return store.FindUser(id) ?? throw new InvalidOperationException("Signed-in user no longer exists.");
    }

    public static bool IsManager(this ClaimsPrincipal principal) => principal?.IsInRole(nameof(Role.Manager)) == true;
}
