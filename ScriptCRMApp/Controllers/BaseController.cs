using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using MySql.Data.MySqlClient;
using ScriptCRMApp.Models;

namespace ScriptCRMApp.Controllers
{
    /// <summary>
    /// Common ADO.NET helpers shared by all CRM controllers.
    /// Every page/API requires the login cookies (CompanyId / UserId) except AccountController.
    /// </summary>
    public class BaseController : Controller
    {
        #region Session (cookies)

        // Read from the signed login cookie (claims) – cannot be edited by the browser.
        // Every query filters on CID and every insert stores CID, so a user only sees / adds data of their own company.
        protected string CID => User.FindFirst(CrmClaims.CompanyId)?.Value ?? "";
        protected string UID => User.FindFirst(CrmClaims.UserId)?.Value ?? "";
        protected string UserName => User.FindFirst(System.Security.Claims.ClaimTypes.Name)?.Value ?? "";
        protected string UserRole => User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? "";

        /// <summary>usermaster id for "CreatedBy/UpdatedBy" columns, or NULL when the caller is an employee (employee API).</summary>
        protected object UidOrNull => int.TryParse(UID, out int u) && u > 0 ? u : DBNull.Value;

        /// <summary>employeemaster id when the caller is an employee (employee API token), else NULL.</summary>
        protected object EidOrNull => int.TryParse(User.FindFirst(EmployeeAuth.EmployeeIdClaim)?.Value, out int e) && e > 0 ? e : DBNull.Value;

        public override void OnActionExecuting(ActionExecutingContext context)
        {
            if (User.Identity?.IsAuthenticated != true || !int.TryParse(CID, out int cid) || cid <= 0 || !int.TryParse(UID, out int uid) || uid <= 0)
            {
                bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
                context.Result = isAjax
                    ? new JsonResult(new { success = false, message = "Session expired. Please login again." }) { StatusCode = 401 }
                    : RedirectToAction("Login", "Account");
                return;
            }
            ViewBag.UserName = UserName;
            ViewBag.UserRole = UserRole;
            base.OnActionExecuting(context);
        }

        #endregion

        #region Connection

        protected string ConStr =>
            HttpContext.RequestServices.GetRequiredService<IConfiguration>().GetConnectionString("WebPortalMYSQLConnection") ?? "";

        protected MySqlConnection OpenCon()
        {
            MySqlConnection con = new MySqlConnection(ConStr);
            con.Open();
            return con;
        }

        protected DataTable GetTable(string sql, params (string Name, object? Value)[] prms)
        {
            DataTable Dt = new DataTable();
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand(sql, con))
            {
                foreach (var p in prms) cmd.Parameters.AddWithValue(p.Name, p.Value ?? DBNull.Value);
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd))
                {
                    da.Fill(Dt);
                }
            }
            return Dt;
        }

        /// <summary>First row as a column→value map (DBNull → null), or null when not found. Used to pre-fill entry pages.</summary>
        protected Dictionary<string, object?>? GetRow(string sql, params (string Name, object? Value)[] prms)
        {
            DataTable Dt = GetTable(sql, prms);
            if (Dt.Rows.Count == 0) return null;
            Dictionary<string, object?> d = new Dictionary<string, object?>();
            foreach (DataColumn c in Dt.Columns)
            {
                object v = Dt.Rows[0][c];
                d[c.ColumnName] = v == DBNull.Value ? null : v;
            }
            return d;
        }

        /// <summary>
        /// True when the record exists in the logged-in company. Use it for every id that comes from the browser
        /// (lead, bank, department, employee …) before saving, so a record can never point at another company's data.
        /// <paramref name="table"/> and <paramref name="key"/> are code constants, never user input.
        /// </summary>
        protected bool Owns(MySqlConnection con, string table, string key, long id, bool activeOnly = true)
        {
            if (id <= 0) return false;
            using (MySqlCommand cmd = new MySqlCommand($"select count(*) from {table} where {key}=@Id and CompanyId=@CID" + (activeOnly ? " and IsActive=1" : ""), con))
            {
                cmd.Parameters.AddWithValue("@Id", id);
                cmd.Parameters.AddWithValue("@CID", CID);
                return ToInt(cmd.ExecuteScalar()) > 0;
            }
        }

        /// <summary>"LD-2610-00001 - Name (mobile)" for a lead, or "" when not found.</summary>
        protected string LeadText(long leadId)
        {
            if (leadId <= 0) return "";
            DataTable Dt = GetTable("select concat(IFNULL(LeadNo,''),' - ',CustomerName,' (',Mobile,')') T from leadmaster where LeadId=@Id and CompanyId=@CID and IsActive=1",
                                    ("@Id", leadId), ("@CID", CID));
            return Dt.Rows.Count == 0 ? "" : Dt.Rows[0]["T"].ToString()!;
        }

        #endregion

        #region Grid (jQuery DataTables server-side)

        protected string? GetParam(string key)
        {
            if (Request.HasFormContentType && Request.Form.ContainsKey(key)) return Request.Form[key].ToString();
            if (Request.Query.ContainsKey(key)) return Request.Query[key].ToString();
            return null;
        }

        protected static bool HasFilter(string? value) =>
            !string.IsNullOrWhiteSpace(value) && value != "All" && value != "0";

        /// <summary>
        /// Adds search / sort / paging from the DataTables request to <paramref name="sql"/>,
        /// sets cmd.CommandText and returns the filtered record count.
        /// <paramref name="sql"/> must already contain a WHERE clause.
        /// </summary>
        protected long PrepareGrid(MySqlCommand cmd, string sql, string[] searchCols, string defaultOrder,
                                   Dictionary<string, string>? sortMap = null)
        {
            string? search = GetParam("search[value]");
            if (!string.IsNullOrWhiteSpace(search) && searchCols.Length > 0)
            {
                sql += " and (" + string.Join(" or ", searchCols.Select(c => c + " like @GridSearch")) + ")";
                cmd.Parameters.AddWithValue("@GridSearch", "%" + search.Trim() + "%");
            }

            cmd.CommandText = "select count(*) from (" + sql + ") gx";
            long total = Convert.ToInt64(cmd.ExecuteScalar());

            string order = defaultOrder;
            if (int.TryParse(GetParam("order[0][column]"), out int oi))
            {
                string name = GetParam($"columns[{oi}][data]") ?? "";
                string dir = GetParam("order[0][dir]") == "desc" ? "desc" : "asc";
                if (GetParam($"columns[{oi}][orderable]") != "false")
                {
                    if (sortMap != null && sortMap.TryGetValue(name, out string? expr)) order = expr + " " + dir;
                    else if (Regex.IsMatch(name, "^[A-Za-z_][A-Za-z0-9_]*$")) order = "`" + name + "` " + dir;
                }
            }
            sql += " order by " + order;

            int length = int.TryParse(GetParam("length"), out int l) ? l : -1;
            if (length > 0)
            {
                sql += " limit @GridStart, @GridLength";
                cmd.Parameters.AddWithValue("@GridStart", Math.Max(0, ToInt(GetParam("start"))));
                cmd.Parameters.AddWithValue("@GridLength", Math.Min(length, 1000));
            }
            cmd.CommandText = sql;
            return total;
        }

        protected IActionResult GridJson<T>(long total, List<T> list) =>
            Json(new { draw = ToInt(GetParam("draw")), recordsTotal = total, recordsFiltered = total, data = list });

        protected IActionResult JsonOk(string message, object? id = null) => Json(new { success = true, message, id });
        protected IActionResult JsonFail(string message) => Json(new { success = false, message });

        #endregion

        #region Conversion

        protected static int ToInt(object? v) =>
            v == null || v == DBNull.Value || !int.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out int r) ? 0 : r;

        protected static long ToLong(object? v) =>
            v == null || v == DBNull.Value || !long.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out long r) ? 0 : r;

        protected static decimal ToDec(object? v) =>
            v == null || v == DBNull.Value || !decimal.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal r) ? 0 : r;

        protected static bool ToBool(object? v) =>
            v != null && v != DBNull.Value && (v.ToString() == "1" || v.ToString()!.Equals("true", StringComparison.OrdinalIgnoreCase));

        /// <summary>Empty string -> DB NULL.</summary>
        protected static object DbStr(string? v) => string.IsNullOrWhiteSpace(v) ? DBNull.Value : v.Trim();

        /// <summary>Parses yyyy-MM-dd / dd-MMM-yyyy etc.; invalid or empty -> DB NULL.</summary>
        protected static object DbDate(string? v)
        {
            if (string.IsNullOrWhiteSpace(v)) return DBNull.Value;
            string[] fmts = { "yyyy-MM-dd", "yyyy-MM-ddTHH:mm", "yyyy-MM-dd HH:mm", "dd-MMM-yyyy", "dd-MM-yyyy", "dd/MM/yyyy" };
            return DateTime.TryParseExact(v.Trim(), fmts, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime d)
                ? d : (DateTime.TryParse(v, out d) ? d : DBNull.Value);
        }

        #endregion

        #region Profile photos (employee / lead)

        protected const long MaxPhotoBytes = 5 * 1024 * 1024;

        private string ContentRoot => HttpContext.RequestServices.GetRequiredService<IWebHostEnvironment>().ContentRootPath;

        /// <summary>
        /// Validates an optional photo upload. Returns "" when there is no file or it is fine, else the error message.
        /// <paramref name="ext"/> is taken from the file's real content (JPG / PNG / WEBP signature), not from its name.
        /// </summary>
        protected static string CheckPhoto(IFormFile? file, out string? ext)
        {
            ext = null;
            if (file == null || file.Length == 0) return "";
            if (file.Length > MaxPhotoBytes) return "Photo must be 5 MB or smaller.";
            byte[] h = new byte[12];
            int n;
            using (Stream s = file.OpenReadStream()) n = s.ReadAtLeast(h, h.Length, throwOnEndOfStream: false);
            if (n >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF) ext = ".jpg";
            else if (n >= 8 && h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47 && h[4] == 0x0D && h[5] == 0x0A && h[6] == 0x1A && h[7] == 0x0A) ext = ".png";
            else if (n >= 12 && h[0] == 'R' && h[1] == 'I' && h[2] == 'F' && h[3] == 'F' && h[8] == 'W' && h[9] == 'E' && h[10] == 'B' && h[11] == 'P') ext = ".webp";
            return ext == null ? "Photo must be a JPG, PNG or WEBP image." : "";
        }

        /// <summary>Absolute path of a stored upload, or null when it is missing or outside App_Data/uploads.</summary>
        protected string? UploadFullPath(string? relPath)
        {
            if (string.IsNullOrWhiteSpace(relPath)) return null;
            string root = Path.GetFullPath(Path.Combine(ContentRoot, "App_Data", "uploads"));
            string full = Path.GetFullPath(Path.Combine(ContentRoot, relPath.Trim().TrimStart('/', '\\')));
            return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(full) ? full : null;
        }

        /// <summary>
        /// After a record is saved: stores a newly uploaded photo (replacing the old one) or clears it when
        /// <paramref name="remove"/> is set. The old file is deleted from disk.
        /// <paramref name="table"/>, <paramref name="key"/> and <paramref name="kind"/> are code constants, never user input.
        /// </summary>
        protected void ApplyPhoto(MySqlConnection con, string table, string key, long id, IFormFile? photo, string? ext, bool remove, string kind)
        {
            bool upload = photo != null && ext != null;
            if (!upload && !remove) return;

            string? oldPath;
            using (MySqlCommand cmd = new MySqlCommand($"select PhotoPath from {table} where {key}=@Id and CompanyId=@CID", con))
            {
                cmd.Parameters.AddWithValue("@Id", id);
                cmd.Parameters.AddWithValue("@CID", CID);
                oldPath = Convert.ToString(cmd.ExecuteScalar());
            }

            string? newPath = null;
            if (upload)
            {
                // Stored outside wwwroot so photos are only reachable through the authenticated Photo action
                string relDir = Path.Combine("App_Data", "uploads", CID, "photos", kind);
                Directory.CreateDirectory(Path.Combine(ContentRoot, relDir));
                newPath = Path.Combine(relDir, Guid.NewGuid().ToString("N") + ext);
                using (FileStream fs = new FileStream(Path.Combine(ContentRoot, newPath), FileMode.Create))
                {
                    photo!.CopyTo(fs);
                }
            }

            using (MySqlCommand cmd = new MySqlCommand($"update {table} set PhotoPath=@Path where {key}=@Id and CompanyId=@CID", con))
            {
                cmd.Parameters.AddWithValue("@Path", (object?)newPath ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Id", id);
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.ExecuteNonQuery();
            }

            string? oldFull = UploadFullPath(oldPath);
            if (oldFull != null)
            {
                try { System.IO.File.Delete(oldFull); }
                catch (IOException) { /* in use - leave it */ }
                catch (UnauthorizedAccessException) { /* no permission - leave it */ }
            }
        }

        /// <summary>Serves a stored profile photo (404 when none).</summary>
        protected IActionResult PhotoResult(string? relPath)
        {
            string? full = UploadFullPath(relPath);
            if (full == null) return NotFound();
            string mime = Path.GetExtension(full).ToLowerInvariant() switch
            {
                ".jpg" or ".jpeg" => "image/jpeg", ".png" => "image/png", ".webp" => "image/webp", _ => ""
            };
            if (mime == "") return NotFound();
            Response.Headers.CacheControl = "private, max-age=604800";   // the URL changes (?v=) whenever the photo changes
            return PhysicalFile(full, mime);
        }

        /// <summary>"/{controller}/Photo/{id}?v={file}" when a photo is stored, else "".</summary>
        protected static string PhotoUrl(string controller, long id, object? photoPath)
        {
            string p = photoPath == null || photoPath == DBNull.Value ? "" : photoPath.ToString()!.Trim();
            return p == "" ? "" : $"/{controller}/Photo/{id}?v={Path.GetFileNameWithoutExtension(p)}";
        }

        #endregion

        #region CRM shared operations

        /// <summary>Adds an entry to the lead's activity timeline.</summary>
        protected void LogActivity(MySqlConnection con, long leadId, string type, string subject, string? description = null)
        {
            // insert..select: nothing is written when the lead is not in the logged-in company
            using (MySqlCommand cmd = new MySqlCommand(@"insert into leadactivity (CompanyId, LeadId, ActivityType, Subject, Description, ActivityDate, IsCompleted, CreatedBy)
                                                        select @CID, LeadId, @Type, @Subject, @Desc, now(), 1, @UID from leadmaster where LeadId=@LeadId and CompanyId=@CID", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.Parameters.AddWithValue("@LeadId", leadId);
                cmd.Parameters.AddWithValue("@Type", type);
                cmd.Parameters.AddWithValue("@Subject", subject);
                cmd.Parameters.AddWithValue("@Desc", DbStr(description));
                cmd.Parameters.AddWithValue("@UID", UidOrNull);
                cmd.ExecuteNonQuery();
            }
        }

        /// <summary>
        /// Moves the lead to <paramref name="stage"/>. When <paramref name="forwardOnly"/> is true
        /// the lead is only moved if the new stage is later in the pipeline than the current one.
        /// </summary>
        protected void SetStage(MySqlConnection con, long leadId, string stage, bool forwardOnly = true)
        {
            string current;
            using (MySqlCommand cmd = new MySqlCommand("select Stage from leadmaster where LeadId=@LeadId and CompanyId=@CID", con))
            {
                cmd.Parameters.AddWithValue("@LeadId", leadId);
                cmd.Parameters.AddWithValue("@CID", CID);
                current = Convert.ToString(cmd.ExecuteScalar()) ?? "";
            }
            if (current == stage) return;
            if (forwardOnly && CrmStages.Order(stage) <= CrmStages.Order(current)) return;

            using (MySqlCommand cmd = new MySqlCommand("update leadmaster set Stage=@Stage, UpdatedOn=now() where LeadId=@LeadId and CompanyId=@CID", con))
            {
                cmd.Parameters.AddWithValue("@Stage", stage);
                cmd.Parameters.AddWithValue("@LeadId", leadId);
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.ExecuteNonQuery();
            }
            LogActivity(con, leadId, "Stage", "Stage changed: " + (current == "" ? "-" : current) + " → " + stage);

            // A lead closed as Lost / Rejected needs no more follow-ups
            if (stage == CrmStages.Lost || stage == CrmStages.Rejected)
            {
                int n;
                using (MySqlCommand cmd = new MySqlCommand(@"update leadfollowup set Status='Cancelled', Remarks=@Remarks, DoneOn=now(), DoneBy=@UID, DoneByEmployeeId=@EID, UpdatedOn=now()
                                                            where LeadId=@LeadId and CompanyId=@CID and Status='Pending' and IsActive=1", con))
                {
                    cmd.Parameters.AddWithValue("@Remarks", "Lead closed as " + stage);
                    cmd.Parameters.AddWithValue("@UID", UidOrNull);     // HR user, or NULL when an employee closes the lead from the app
                    cmd.Parameters.AddWithValue("@EID", EidOrNull);
                    cmd.Parameters.AddWithValue("@LeadId", leadId);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    n = cmd.ExecuteNonQuery();
                }
                if (n > 0) LogActivity(con, leadId, "System", n + " pending follow-up" + (n == 1 ? "" : "s") + " cancelled", "Lead closed as " + stage);
                SyncNextFollowUp(con, leadId);
            }
        }

        /// <summary>leadmaster.NextFollowUp = earliest pending follow-up of the lead (null when none).</summary>
        protected void SyncNextFollowUp(MySqlConnection con, long leadId)
        {
            using (MySqlCommand cmd = new MySqlCommand(@"update leadmaster set NextFollowUp=(select min(f.FollowUpDate) from leadfollowup f
                                                                                            where f.LeadId=@LeadId and f.CompanyId=@CID and f.IsActive=1 and f.Status='Pending')
                                                        where LeadId=@LeadId and CompanyId=@CID", con))
            {
                cmd.Parameters.AddWithValue("@LeadId", leadId);
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.ExecuteNonQuery();
            }
        }

        #endregion
    }
}
