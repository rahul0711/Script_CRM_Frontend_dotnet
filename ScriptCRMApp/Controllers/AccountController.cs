using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;

namespace ScriptCRMApp.Controllers
{
    /// <summary>Claim types stored in the (signed) login cookie.</summary>
    public static class CrmClaims
    {
        public const string UserId = "crm:uid";
        public const string CompanyId = "crm:cid";
        public const string CompanyName = "crm:company";
    }

    public class AccountController : Controller
    {
        private readonly IConfiguration _config;

        public AccountController(IConfiguration config)
        {
            _config = config;
        }

        [HttpGet]
        public IActionResult Login()
        {
            if (User.Identity?.IsAuthenticated == true && User.HasClaim(c => c.Type == CrmClaims.CompanyId)) return RedirectToAction("Index", "Dashboard");
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                ViewBag.Error = "Enter username and password.";
                return View();
            }

            DataTable Dt = new DataTable();
            using (MySqlConnection con = new MySqlConnection(_config.GetConnectionString("WebPortalMYSQLConnection")))
            using (MySqlCommand cmd = new MySqlCommand(@"select u.UserId, u.CompanyId, u.UserName, u.Role, c.CompanyName
                                                        from usermaster u
                                                        join companymaster c on c.CompanyId=u.CompanyId and c.IsActive=1
                                                        where u.LoginId=@LoginId and binary u.Password=@Password and u.IsActive=1", con))
            {
                cmd.Parameters.AddWithValue("@LoginId", username.Trim());
                cmd.Parameters.AddWithValue("@Password", password);
                try
                {
                    con.Open();
                    using (MySqlDataAdapter da = new MySqlDataAdapter(cmd))
                    {
                        da.Fill(Dt);
                    }
                }
                catch (MySqlException ex)
                {
                    ViewBag.Error = "Database connection failed: " + ex.Message;
                    return View();
                }
            }

            if (Dt.Rows.Count == 0)
            {
                ViewBag.Error = "Invalid username or password.";
                return View();
            }

            DataRow r = Dt.Rows[0];
            List<Claim> claims = new List<Claim>
            {
                new Claim(CrmClaims.UserId, r["UserId"].ToString()!),
                new Claim(CrmClaims.CompanyId, r["CompanyId"].ToString()!),
                new Claim(CrmClaims.CompanyName, r["CompanyName"].ToString()!),
                new Claim(ClaimTypes.Name, r["UserName"].ToString()!),
                new Claim(ClaimTypes.Role, r["Role"].ToString()!)
            };
            ClaimsPrincipal principal = new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal,
                                          new AuthenticationProperties { IsPersistent = true, ExpiresUtc = DateTimeOffset.UtcNow.AddHours(12) });

            // Remove the old unsigned cookies from earlier versions of the app
            foreach (string c in new[] { "UserId", "CompanyId", "UserName", "Role", "CompanyName" }) Response.Cookies.Delete(c);
            return RedirectToAction("Index", "Dashboard");
        }

        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            foreach (string c in new[] { "UserId", "CompanyId", "UserName", "Role", "CompanyName" }) Response.Cookies.Delete(c);
            return RedirectToAction("Login");
        }
    }
}
