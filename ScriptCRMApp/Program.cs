using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using ScriptCRMApp.Controllers;

var builder = WebApplication.CreateBuilder(args);

// The DB connection string (with password) lives in appsettings.Secrets.json, which is NOT in git but IS published.
// Copy appsettings.Secrets.example.json → appsettings.Secrets.json and fill it in. Environment variables still win
// (e.g. ConnectionStrings__WebPortalMYSQLConnection on the server).
builder.Configuration.AddJsonFile("appsettings.Secrets.json", optional: true, reloadOnChange: true);
builder.Configuration.AddEnvironmentVariables();

// Keep PascalCase property names in JSON so grid columns match model properties.
builder.Services.AddControllersWithViews()
    .AddJsonOptions(o => o.JsonSerializerOptions.PropertyNamingPolicy = null);

// Keys that encrypt the login cookie and the employee Bearer tokens. Stored on disk (App_Data/keys) so that an
// IIS app-pool recycle / server restart does not log everybody out. App_Data is not served to the browser.
builder.Services.AddDataProtection()
    .SetApplicationName("ScriptCRMApp")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, "App_Data", "keys")));

// Signed + encrypted login cookie. UserId / CompanyId / Role travel as claims inside it,
// so a user cannot change their CompanyId to read another company's data.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "ScriptCRM.Auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.LoginPath = "/Account/Login";
        o.LogoutPath = "/Account/Logout";
        o.ExpireTimeSpan = TimeSpan.FromHours(12);
        o.SlidingExpiration = true;
    })
    // Employee mobile/API login: "Authorization: Bearer <token>" issued by POST /api/employee/login.
    // Separate scheme from the web cookie, so an employee token can never open HR/admin pages and vice versa.
    .AddBearerToken(EmployeeAuth.Scheme, o =>
    {
        o.BearerTokenExpiration = EmployeeAuth.TokenLifetime;
    });

// Slow down password guessing on the employee login: 10 attempts per minute per IP address.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(EmployeeAuth.LoginRateLimit, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapStaticAssets();

// Attribute-routed JSON APIs (/api/...)
app.MapControllers();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Dashboard}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
