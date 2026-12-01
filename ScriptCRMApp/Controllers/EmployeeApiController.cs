using System.Data;
using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using MySql.Data.MySqlClient;
using ScriptCRMApp.Models;

namespace ScriptCRMApp.Controllers
{
    /// <summary>Names shared by Program.cs and the employee API.</summary>
    public static class EmployeeAuth
    {
        public const string Scheme = "EmployeeBearer";
        public const string Role = "Employee";
        public const string LoginRateLimit = "employee-login";
        public static readonly TimeSpan TokenLifetime = TimeSpan.FromDays(7);

        public const string EmployeeIdClaim = "crm:eid";
        /// <summary>Fingerprint of the password hash: changing the password (or removing it) logs out old tokens.</summary>
        public const string StampClaim = "crm:stamp";

        public static string Stamp(string passwordHash) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(passwordHash)))[..16];
    }

    /// <summary>
    /// JSON API for employees (mobile app / Postman). An employee logs in with the Username / Password that HR set
    /// on the Employee form, gets a Bearer token, and can then only see and act on tasks assigned to themself.
    ///
    ///   POST /api/employee/login                 { "username": "...", "password": "..." }  → token
    ///   GET  /api/employee/me                    profile
    ///   GET  /api/employee/tasks                 my tasks  (?view=pending|open|progress|overdue|today|completed|cancelled &amp;type= &amp;q= &amp;fromDate= &amp;toDate= &amp;page= &amp;pageSize=)
    ///   GET  /api/employee/tasks/counts          counts per tab
    ///   GET  /api/employee/tasks/{id}            task details + history + allowed actions
    ///   POST /api/employee/tasks/{id}/accept     Open → In Progress
    ///   POST /api/employee/tasks/{id}/status     → Completed / Cancelled
    ///
    /// Every call after login needs the header  Authorization: Bearer &lt;accessToken&gt;
    /// </summary>
    [ApiController]
    [Route("api/employee")]
    [Authorize(AuthenticationSchemes = EmployeeAuth.Scheme, Roles = EmployeeAuth.Role)]
    public partial class EmployeeApiController : BaseController
    {
        private static readonly string[] Views = { "pending", "open", "progress", "overdue", "today", "completed", "cancelled" };

        /// <summary>Logged-in employee (from the token).</summary>
        private int EID => int.TryParse(User.FindFirst(EmployeeAuth.EmployeeIdClaim)?.Value, out int e) ? e : 0;

        #region Session check

        /// <summary>
        /// Replaces BaseController's cookie check. The token is already validated by [Authorize]; here we also make sure
        /// the employee is still active, still in the same company and has not had the password changed since login.
        /// </summary>
        public override void OnActionExecuting(ActionExecutingContext context)
        {
            if (context.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any()) return;

            int cid = int.TryParse(CID, out int c) ? c : 0;
            Dictionary<string, object?>? d = EID > 0 && cid > 0
                ? GetRow(@"select e.PasswordHash from employeemaster e
                           join companymaster co on co.CompanyId=e.CompanyId and co.IsActive=1
                           where e.EmployeeId=@Emp and e.CompanyId=@CID and e.IsActive=1 and e.Status='Active' and e.Username is not null",
                         ("@Emp", EID), ("@CID", cid))
                : null;
            string hash = d?["PasswordHash"]?.ToString() ?? "";
            if (hash == "" || EmployeeAuth.Stamp(hash) != User.FindFirst(EmployeeAuth.StampClaim)?.Value)
                context.Result = Fail(StatusCodes.Status401Unauthorized, "Session expired. Please login again.");
        }

        private ObjectResult Fail(int statusCode, string message) => StatusCode(statusCode, new { success = false, message });

        #endregion

        #region Login / profile

        [AllowAnonymous]
        [EnableRateLimiting(EmployeeAuth.LoginRateLimit)]
        [HttpPost("login")]
        public IActionResult Login([FromBody] EmployeeLoginRequest req)
        {
            string username = (req.Username ?? "").Trim();
            string password = req.Password ?? "";
            if (username == "" || password == "") return Fail(StatusCodes.Status400BadRequest, "Enter username and password.");

            Dictionary<string, object?>? e = GetRow(@"select e.EmployeeId, e.CompanyId, e.EmployeeName, e.PasswordHash, e.Status
                                                      from employeemaster e
                                                      join companymaster co on co.CompanyId=e.CompanyId and co.IsActive=1
                                                      where e.Username=@Username and e.IsActive=1", ("@Username", username));

            PasswordHasher<object> hasher = new PasswordHasher<object>();
            string hash = e?["PasswordHash"]?.ToString() ?? "";
            if (hash == "")
            {
                // Same work as a real check, so response time does not reveal whether the username exists
                hasher.HashPassword(null!, password);
                return Fail(StatusCodes.Status401Unauthorized, "Invalid username or password.");
            }
            PasswordVerificationResult check = Verify(hasher, hash, password);
            if (check == PasswordVerificationResult.Failed) return Fail(StatusCodes.Status401Unauthorized, "Invalid username or password.");
            if (e!["Status"]?.ToString() != "Active") return Fail(StatusCodes.Status403Forbidden, "Your employee account is not active. Contact HR.");

            int employeeId = ToInt(e["EmployeeId"]);
            if (check == PasswordVerificationResult.SuccessRehashNeeded)
            {
                hash = hasher.HashPassword(null!, password);
                using (MySqlConnection con = OpenCon())
                using (MySqlCommand cmd = new MySqlCommand("update employeemaster set PasswordHash=@Hash where EmployeeId=@Emp", con))
                {
                    cmd.Parameters.AddWithValue("@Hash", hash);
                    cmd.Parameters.AddWithValue("@Emp", employeeId);
                    cmd.ExecuteNonQuery();
                }
            }

            ClaimsPrincipal principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(EmployeeAuth.EmployeeIdClaim, employeeId.ToString()),
                new Claim(CrmClaims.CompanyId, e["CompanyId"]!.ToString()!),
                new Claim(ClaimTypes.Name, e["EmployeeName"]!.ToString()!),
                new Claim(ClaimTypes.Role, EmployeeAuth.Role),
                new Claim(EmployeeAuth.StampClaim, EmployeeAuth.Stamp(hash))
            }, EmployeeAuth.Scheme));

            BearerTokenOptions opt = HttpContext.RequestServices.GetRequiredService<IOptionsMonitor<BearerTokenOptions>>().Get(EmployeeAuth.Scheme);
            DateTimeOffset expires = DateTimeOffset.UtcNow.Add(opt.BearerTokenExpiration);
            string token = opt.BearerTokenProtector.Protect(new AuthenticationTicket(principal,
                new AuthenticationProperties { IssuedUtc = DateTimeOffset.UtcNow, ExpiresUtc = expires }, EmployeeAuth.Scheme));

            return Ok(new
            {
                success = true,
                message = "Login successful.",
                tokenType = "Bearer",
                accessToken = token,
                expiresIn = (long)opt.BearerTokenExpiration.TotalSeconds,
                expiresOn = expires.UtcDateTime,
                employee = LoadProfile(employeeId, e["CompanyId"]!.ToString()!)
            });
        }

        /// <summary>
        /// Checks the password against PasswordHash. A value that is not a real hash (password typed directly into
        /// the database) is compared as plain text once and, if it matches, re-hashed by the caller (SuccessRehashNeeded).
        /// </summary>
        private static PasswordVerificationResult Verify(PasswordHasher<object> hasher, string stored, string password)
        {
            // ASP.NET Identity hashes are base64 and at least 68 characters long; anything shorter is a plain-text password
            if (stored.Length >= 68)
            {
                try { return hasher.VerifyHashedPassword(null!, stored, password); }
                catch (FormatException) { /* not a hash after all → plain-text compare below */ }
            }
            bool same = CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(stored), Encoding.UTF8.GetBytes(password));
            return same ? PasswordVerificationResult.SuccessRehashNeeded : PasswordVerificationResult.Failed;
        }

        [HttpGet("me")]
        public IActionResult Me() => Ok(new { success = true, data = LoadProfile(EID, CID) });

        private Dictionary<string, object?>? LoadProfile(int employeeId, string cid) =>
            GetRow(@"select e.EmployeeId, e.EmpCode, e.EmployeeName, e.Username, e.Mobile, IFNULL(e.Email,'') Email,
                            IFNULL(d.DepartmentName,'') DepartmentName, IFNULL(g.DesignationName,'') DesignationName,
                            e.CompanyId, co.CompanyName
                     from employeemaster e
                     join companymaster co on co.CompanyId=e.CompanyId
                     left join departmentmaster d on d.DepartmentId=e.DepartmentId
                     left join designationmaster g on g.DesignationId=e.DesignationId
                     where e.EmployeeId=@Emp and e.CompanyId=@CID", ("@Emp", employeeId), ("@CID", cid));

        #endregion

        #region My tasks

        [HttpGet("tasks")]
        public IActionResult MyTasks(string? view, string? type, string? q, string? fromDate, string? toDate, int page = 1, int pageSize = 20)
        {
            view = string.IsNullOrWhiteSpace(view) || view == "all" ? null : view.Trim().ToLowerInvariant();
            if (view != null && !Views.Contains(view)) return Fail(StatusCodes.Status400BadRequest, "view must be one of: all, " + string.Join(", ", Views) + ".");
            if (HasFilter(type) && !TaskLists.Types.Contains(type)) return Fail(StatusCodes.Status400BadRequest, "type must be one of: " + string.Join(", ", TaskLists.Types) + ".");
            page = Math.Max(page, 1);
            pageSize = Math.Clamp(pageSize, 1, 100);

            DataTable Dt = new DataTable();
            long total;
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                // AssignedTo always = the logged-in employee (employeeId filter of the shared task query)
                string sql = TaskController.Filters(cmd, TaskController.RowCols + TaskController.FromSql, view, EID, type, 0, fromDate, toDate, 0);
                if (!string.IsNullOrWhiteSpace(q))
                {
                    sql += " and (t.TaskNo like @Q or t.Title like @Q or l.CustomerName like @Q or l.LeadNo like @Q)";
                    cmd.Parameters.AddWithValue("@Q", "%" + q.Trim() + "%");
                }

                cmd.CommandText = "select count(*) from (" + sql + ") x";
                total = ToLong(cmd.ExecuteScalar());

                string order = view is "completed" or "cancelled" ? "t.CompletedOn desc" : "IsOverdue desc, t.DueDate, t.TaskId";
                cmd.CommandText = sql + " order by " + order + " limit @Skip, @Take";
                cmd.Parameters.AddWithValue("@Skip", (page - 1) * pageSize);
                cmd.Parameters.AddWithValue("@Take", pageSize);
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd))
                {
                    da.Fill(Dt);
                }
            }
            List<TaskRow> list = new List<TaskRow>();
            for (int i = 0; i < Dt.Rows.Count; i++) list.Add(TaskController.ToRow(Dt.Rows[i]));
            return Ok(new { success = true, total, page, pageSize, data = list });
        }

        [HttpGet("tasks/counts")]
        public IActionResult MyCounts()
        {
            DataRow r = GetTable(@"select sum(t.Status='Open') Open, sum(t.Status='In Progress') Progress, sum(t.Status in ('Open','In Progress')) Pending,
                                          sum(" + TaskController.OverdueSql + @") Overdue, sum(t.Status in ('Open','In Progress') and date(t.DueDate)=curdate()) Today,
                                          sum(t.Status='Completed') Completed, sum(t.Status='Cancelled') Cancelled, count(*) AllTasks
                                   from taskmaster t where t.CompanyId=@CID and t.IsActive=1 and t.AssignedTo=@Emp", ("@CID", CID), ("@Emp", EID)).Rows[0];
            return Ok(new
            {
                success = true,
                data = new
                {
                    pending = ToLong(r["Pending"]), open = ToLong(r["Open"]), progress = ToLong(r["Progress"]), overdue = ToLong(r["Overdue"]),
                    today = ToLong(r["Today"]), completed = ToLong(r["Completed"]), cancelled = ToLong(r["Cancelled"]), all = ToLong(r["AllTasks"])
                }
            });
        }

        [HttpGet("tasks/{id:long}")]
        public IActionResult MyTask(long id)
        {
            DataTable Dt = GetTable(TaskController.DetailSql + " and t.AssignedTo=@Emp", ("@Id", id), ("@CID", CID), ("@Emp", EID));
            if (Dt.Rows.Count == 0) return Fail(StatusCodes.Status404NotFound, "Task not found.");
            TaskModel t = TaskController.ToModel(Dt.Rows[0]);
            bool active = t.Status is "Open" or "In Progress";
            bool visit = t.TaskType == TaskLists.ClientVisit;
            return Ok(new
            {
                success = true,
                data = t,
                history = TaskController.ToHistory(GetTable(TaskController.HistorySql, ("@Id", id), ("@CID", CID))),
                actions = new
                {
                    canAccept = t.Status == "Open",
                    canComplete = active,
                    canCancel = active,
                    needsVisitDetails = visit && active,
                    visitOutcomes = visit ? TaskLists.VisitOutcomes : Array.Empty<string>()
                }
            });
        }

        #endregion

        #region Accept / status

        [HttpPost("tasks/{id:long}/accept")]
        public IActionResult Accept(long id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] TaskAcceptRequest? req)
        {
            string remarks = (req?.Remarks ?? "").Trim();
            if (remarks.Length > 1000) return Fail(StatusCodes.Status400BadRequest, "Remarks can be at most 1000 characters.");

            using (MySqlConnection con = OpenCon())
            {
                Dictionary<string, object?>? t = MyTaskRow(con, id);
                if (t == null) return Fail(StatusCodes.Status404NotFound, "Task not found.");
                string cur = t["Status"]!.ToString()!;
                if (cur != "Open") return Fail(StatusCodes.Status409Conflict, cur == "In Progress" ? "You have already accepted this task." : "This task is " + cur.ToLower() + ".");

                int n;
                using (MySqlCommand cmd = new MySqlCommand(@"update taskmaster set Status='In Progress', StartedOn=IFNULL(StartedOn,now()), UpdatedOn=now()
                                                            where TaskId=@Id and CompanyId=@CID and AssignedTo=@Emp and IsActive=1 and Status='Open'", con))
                {
                    cmd.Parameters.AddWithValue("@Id", id);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@Emp", EID);
                    n = cmd.ExecuteNonQuery();
                }
                if (n == 0) return Fail(StatusCodes.Status409Conflict, "This task was changed just now. Refresh and try again.");
                AddHistory(con, id, "Accepted", remarks == "" ? "Accepted by employee" : remarks);
            }
            return Ok(new { success = true, message = "Task accepted.", id, status = "In Progress" });
        }

        [HttpPost("tasks/{id:long}/status")]
        public IActionResult SetStatus(long id, [FromBody] TaskStatusRequest req)
        {
            string status = (req.Status ?? "").Trim().ToLowerInvariant() switch
            {
                "completed" or "complete" or "done" => "Completed",
                "cancelled" or "canceled" or "cancel" => "Cancelled",
                _ => ""
            };
            if (status == "") return Fail(StatusCodes.Status400BadRequest, "status must be Completed or Cancelled. Use /accept to start a task.");
            string remarks = (req.Remarks ?? "").Trim();
            if (remarks == "") return Fail(StatusCodes.Status400BadRequest, status == "Completed" ? "Enter remarks: what was done." : "Enter the reason for cancelling.");
            if (remarks.Length > 1000) return Fail(StatusCodes.Status400BadRequest, "Remarks can be at most 1000 characters.");

            using (MySqlConnection con = OpenCon())
            {
                Dictionary<string, object?>? t = MyTaskRow(con, id);
                if (t == null) return Fail(StatusCodes.Status404NotFound, "Task not found.");
                string cur = t["Status"]!.ToString()!, type = t["TaskType"]!.ToString()!, title = t["Title"]!.ToString()!;
                long leadId = ToLong(t["LeadId"]);
                if (cur is "Completed" or "Cancelled") return Fail(StatusCodes.Status409Conflict, "This task is already " + cur.ToLower() + ". Ask HR to reopen it.");

                // Client Visit completion: outcome + check-in (same rules as the HR screen)
                bool visitDone = type == TaskLists.ClientVisit && status == "Completed";
                object inTime = DBNull.Value, outTime = DBNull.Value, outcome = DBNull.Value;
                if (visitDone)
                {
                    string? o = TaskLists.VisitOutcomes.FirstOrDefault(x => string.Equals(x, req.Outcome?.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (o == null) return Fail(StatusCodes.Status400BadRequest, "Select the visit outcome: " + string.Join(", ", TaskLists.VisitOutcomes) + ".");
                    outcome = o;

                    DateTime ci;
                    if (!string.IsNullOrWhiteSpace(req.CheckIn))
                    {
                        if (!DateTime.TryParse(req.CheckIn, CultureInfo.InvariantCulture, DateTimeStyles.None, out ci)) return Fail(StatusCodes.Status400BadRequest, "Check-in time is not valid (use yyyy-MM-ddTHH:mm).");
                        inTime = ci;
                    }
                    else if (t["CheckInTime"] is DateTime existing) ci = existing;
                    else return Fail(StatusCodes.Status400BadRequest, "Enter check-in time (yyyy-MM-ddTHH:mm).");
                    if (ci > DateTime.Now.AddMinutes(5)) return Fail(StatusCodes.Status400BadRequest, "Check-in cannot be in the future.");

                    if (!string.IsNullOrWhiteSpace(req.CheckOut))
                    {
                        if (!DateTime.TryParse(req.CheckOut, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime co)) return Fail(StatusCodes.Status400BadRequest, "Check-out time is not valid (use yyyy-MM-ddTHH:mm).");
                        if (co < ci) return Fail(StatusCodes.Status400BadRequest, "Check-out cannot be before check-in.");
                        if (co > DateTime.Now.AddMinutes(5)) return Fail(StatusCodes.Status400BadRequest, "Check-out cannot be in the future.");
                        outTime = co;
                    }
                }

                string sql = status == "Completed"
                    ? @"update taskmaster set Status='Completed', StartedOn=IFNULL(StartedOn,now()), CompletedOn=now(), CompletionRemarks=@Remarks,
                               CheckInTime=IFNULL(@In,CheckInTime), CheckOutTime=IFNULL(@Out,CheckOutTime), VisitOutcome=IFNULL(@Outcome,VisitOutcome), UpdatedOn=now()"
                    : "update taskmaster set Status='Cancelled', CompletedOn=now(), CompletionRemarks=@Remarks, UpdatedOn=now()";
                sql += " where TaskId=@Id and CompanyId=@CID and AssignedTo=@Emp and IsActive=1 and Status in ('Open','In Progress')";
                int n;
                using (MySqlCommand cmd = new MySqlCommand(sql, con))
                {
                    cmd.Parameters.AddWithValue("@Id", id);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@Emp", EID);
                    cmd.Parameters.AddWithValue("@Remarks", remarks);
                    cmd.Parameters.AddWithValue("@In", inTime);
                    cmd.Parameters.AddWithValue("@Out", outTime);
                    cmd.Parameters.AddWithValue("@Outcome", outcome);
                    n = cmd.ExecuteNonQuery();
                }
                if (n == 0) return Fail(StatusCodes.Status409Conflict, "This task was changed just now. Refresh and try again.");

                string histRemarks = visitDone ? "Outcome: " + outcome + " · " + remarks : remarks;
                AddHistory(con, id, status, histRemarks);
                if (leadId > 0)
                    LogActivity(con, leadId, status == "Completed" ? "Task" : "System", type + " " + status.ToLower() + " by " + UserName + ": " + title, histRemarks);
            }
            return Ok(new { success = true, message = status == "Completed" ? "Task completed." : "Task cancelled.", id, status });
        }

        /// <summary>The task, only if it is assigned to the logged-in employee.</summary>
        private Dictionary<string, object?>? MyTaskRow(MySqlConnection con, long id)
        {
            using (MySqlCommand cmd = new MySqlCommand(@"select Status, TaskType, Title, IFNULL(LeadId,0) LeadId, CheckInTime
                                                        from taskmaster where TaskId=@Id and CompanyId=@CID and AssignedTo=@Emp and IsActive=1", con))
            {
                cmd.Parameters.AddWithValue("@Id", id);
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.Parameters.AddWithValue("@Emp", EID);
                using (MySqlDataReader rd = cmd.ExecuteReader())
                {
                    if (!rd.Read()) return null;
                    Dictionary<string, object?> d = new Dictionary<string, object?>();
                    for (int i = 0; i < rd.FieldCount; i++) d[rd.GetName(i)] = rd.IsDBNull(i) ? null : rd.GetValue(i);
                    return d;
                }
            }
        }

        /// <summary>History row; UpdatedBy is NULL for employee actions (it references usermaster), the name is shown from the assignee.</summary>
        private void AddHistory(MySqlConnection con, long taskId, string status, string remarks)
        {
            using (MySqlCommand cmd = new MySqlCommand("insert into taskupdate (CompanyId, TaskId, Status, Remarks, UpdatedBy) values (@CID, @Id, @Status, @Remarks, NULL)", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.Parameters.AddWithValue("@Id", taskId);
                cmd.Parameters.AddWithValue("@Status", status);
                cmd.Parameters.AddWithValue("@Remarks", DbStr(remarks));
                cmd.ExecuteNonQuery();
            }
        }

        #endregion
    }
}
