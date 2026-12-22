using System.Security.Claims;
using DukaPos.Core;
using DukaPos.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

string dbPath = builder.Configuration["Database"] ?? "duka.db";
double offsetHours = builder.Configuration.GetValue("UtcOffsetHours", 3.0);
ShopInfo shop = builder.Configuration.GetSection("Shop").Get<ShopInfo>() ?? ShopInfo.Demo;

builder.Services.AddSingleton(new Database(dbPath));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(sp => new Store(sp.GetRequiredService<Database>(), sp.GetRequiredService<TimeProvider>(),
    TimeSpan.FromHours(offsetHours)));
builder.Services.AddSingleton(shop);

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/Login";
        o.AccessDeniedPath = "/Denied";
        o.Cookie.Name = "duka";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.ExpireTimeSpan = TimeSpan.FromHours(12);
        o.SlidingExpiration = true;
        // Staff removed or changed since they signed in are signed out on their next click.
        o.Events.OnValidatePrincipal = context =>
        {
            Store store = context.HttpContext.RequestServices.GetRequiredService<Store>();
            User? user = long.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out long id) ? store.FindUser(id) : null;
            if (user is null || user.Role.ToString() != context.Principal?.FindFirstValue(ClaimTypes.Role))
            {
                context.RejectPrincipal();
                return context.HttpContext.SignOutAsync();
            }

            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.Manager, p => p.RequireRole(nameof(Role.Manager)));

builder.Services.AddRazorPages(o =>
{
    o.Conventions.AuthorizeFolder("/");
    o.Conventions.AllowAnonymousToPage("/Login");
    o.Conventions.AllowAnonymousToPage("/Setup");
    o.Conventions.AllowAnonymousToPage("/Error");
    o.Conventions.AuthorizePage("/Report", Policies.Manager);
    o.Conventions.AuthorizePage("/Staff", Policies.Manager);
    o.Conventions.AuthorizePage("/Audit", Policies.Manager);
    o.Conventions.AuthorizePage("/Backup", Policies.Manager);
});

WebApplication app = builder.Build();

if (builder.Configuration.GetValue("Demo", false))
{
    Demo.Seed(app.Services.GetRequiredService<Store>());
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
}

app.Use(async (context, next) =>
{
    IHeaderDictionary h = context.Response.Headers;
    h.ContentSecurityPolicy = "default-src 'self'; style-src 'self'; script-src 'self'; frame-ancestors 'none'; form-action 'self'";
    h.XContentTypeOptions = "nosniff";
    h["Referrer-Policy"] = "no-referrer";
    await next();
});

app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapRazorPages();
app.Run();

/// <summary>Visible to the integration tests.</summary>
public partial class Program;
