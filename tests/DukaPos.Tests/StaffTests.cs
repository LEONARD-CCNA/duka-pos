using DukaPos.Core;

namespace DukaPos.Tests;

public sealed class StaffTests : IDisposable
{
    private readonly TestShop shop = new();

    public void Dispose() => shop.Dispose();

    [Fact]
    public void Only_the_first_manager_can_be_created_without_signing_in()
    {
        var e = Assert.Throws<PosException>(() => shop.Store.CreateFirstManager("Mallory", "9753"));
        Assert.Contains("already set up", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Staff_sign_in_with_name_and_pin_ignoring_case_of_the_name()
    {
        User u = shop.Store.SignIn(" brian ", "1357");
        Assert.Equal("Brian", u.Name);
        Assert.Equal(Role.Cashier, u.Role);
    }

    [Fact]
    public void Wrong_pin_and_unknown_name_get_the_same_answer()
    {
        var wrongPin = Assert.Throws<PosException>(() => shop.Store.SignIn("Brian", "9999"));
        var noSuchName = Assert.Throws<PosException>(() => shop.Store.SignIn("Nobody", "1357"));
        Assert.Equal(wrongPin.Message, noSuchName.Message);
    }

    [Fact]
    public void Five_wrong_pins_lock_the_account_for_five_minutes()
    {
        for (int i = 0; i < Store.MaxPinAttempts; i++)
        {
            Assert.Throws<PosException>(() => shop.Store.SignIn("Brian", "8642"));
        }

        var locked = Assert.Throws<PosException>(() => shop.Store.SignIn("Brian", "1357"));
        Assert.Contains("Try again in 5 minutes", locked.Message, StringComparison.Ordinal);
        shop.Time.Advance(TimeSpan.FromMinutes(5).Add(TimeSpan.FromSeconds(1)));
        Assert.Equal("Brian", shop.Store.SignIn("Brian", "1357").Name);
        Assert.Contains(shop.Store.AuditLog(), a => a.Action == "user.locked");
    }

    [Fact]
    public void A_correct_pin_resets_the_count_of_wrong_ones()
    {
        for (int i = 0; i < Store.MaxPinAttempts - 1; i++)
        {
            Assert.Throws<PosException>(() => shop.Store.SignIn("Brian", "8642"));
        }

        shop.Store.SignIn("Brian", "1357");
        Assert.Throws<PosException>(() => shop.Store.SignIn("Brian", "8642"));
        Assert.Equal("Brian", shop.Store.SignIn("Brian", "1357").Name); // Not locked: the count started again.
    }

    [Fact]
    public void Only_managers_add_staff_and_names_are_unique()
    {
        Assert.Throws<PosException>(() => shop.Store.AddUser(shop.Cashier, "Carol", Role.Cashier, "8642"));
        var dup = Assert.Throws<PosException>(() => shop.Store.AddUser(shop.Manager, "BRIAN", Role.Cashier, "8642"));
        Assert.Contains("already someone called", dup.Message, StringComparison.Ordinal);
        Assert.Throws<PosException>(() => shop.Store.AddUser(shop.Manager, "Carol", Role.Cashier, "1111"));
        shop.Store.AddUser(shop.Manager, "Carol", Role.Manager, "8642");
        Assert.Equal(["Amani", "Brian", "Carol"], shop.Store.Users().Select(u => u.Name));
    }
}
