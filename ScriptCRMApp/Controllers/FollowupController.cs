using System.Data;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using ScriptCRMApp.Models;

namespace ScriptCRMApp.Controllers
{
    /// <summary>
    /// Follow-ups: lead-wise follow-up schedule (call / WhatsApp / meeting / visit …), result of each follow-up
    /// and the next one. leadmaster.NextFollowUp always holds the earliest pending follow-up of the lead.
    /// </summary>
    public class FollowupController : BaseController
    {
        internal const string OverdueSql = "(f.Status='Pending' and f.FollowUpDate < now())";
        private static string Fmt(DateTime d) => d.ToString("dd-MMM-yyyy hh:mm tt", CultureInfo.InvariantCulture);

        #region Pages

        /// <summary>Follow-up list (today / overdue / upcoming / done …).</summary>
        public IActionResult Index() => View();

        /// <summary>Lead-wise follow-up summary: one line per lead.</summary>
        public IActionResult Leads() => View();

        /// <summary>All follow-ups of one lead.</summary>
        public IActionResult Lead(long id)
        {
            Dictionary<string, object?>? lead = GetRow(@"select l.LeadId, IFNULL(l.LeadNo,'') LeadNo, l.CustomerName, l.Mobile, IFNULL(l.AltMobile,'') AltMobile,
                                                               IFNULL(l.Email,'') Email, IFNULL(l.City,'') City, l.Stage, l.Priority, l.RequiredAmount,
                                                               IFNULL(lt.LoanTypeName,'') LoanTypeName, IFNULL(u.UserName,'') OwnerName, l.PhotoPath
                                                        from leadmaster l
                                                        left join loantypemaster lt on lt.LoanTypeId=l.LoanTypeId
                                                        left join usermaster u on u.UserId=l.AssignedTo
                                                        where l.LeadId=@Id and l.CompanyId=@CID and l.IsActive=1", ("@Id", id), ("@CID", CID));
            if (lead == null) return RedirectToAction("Leads");
            lead["PhotoUrl"] = PhotoUrl("Lead", id, lead["PhotoPath"]);
            lead.Remove("PhotoPath");   // the server path never goes to the page
            return View(lead);
        }

        /// <summary>Entry page: schedule a follow-up (optionally for a lead) or reschedule a pending one.</summary>
        public IActionResult Entry(long id = 0, long leadId = 0)
        {
            if (id > 0)
            {
                Dictionary<string, object?>? f = GetRow("select LeadId, Status from leadfollowup where FollowUpId=@Id and CompanyId=@CID and IsActive=1", ("@Id", id), ("@CID", CID));
                if (f == null) return RedirectToAction("Index");
                leadId = ToLong(f["LeadId"]);
                if (f["Status"]?.ToString() != "Pending") return RedirectToAction("Lead", new { id = leadId });
            }
            string leadText = LeadText(leadId);
            if (id > 0 && leadText == "") return RedirectToAction("Index");
            ViewBag.Id = id;
            ViewBag.LeadId = leadText == "" ? 0L : leadId;
            ViewBag.LeadText = leadText;
            return View();
        }

        /// <summary>Entry page: record the result of a follow-up (done / cancelled) and schedule the next one.</summary>
        public IActionResult Complete(long id)
        {
            FollowupRow? f = LoadOne(id);
            if (f == null) return RedirectToAction("Index");
            if (f.Status != "Pending") return RedirectToAction("Lead", new { id = f.LeadId });
            return View(f);
        }

        #endregion

        #region Follow-up list

        internal const string RowCols = @"select f.FollowUpId, f.LeadId, IFNULL(l.LeadNo,'') LeadNo, l.CustomerName, l.Mobile, l.Stage, l.Priority LeadPriority,
                                  f.FollowUpType, DATE_FORMAT(f.FollowUpDate,'%d-%b-%Y %h:%i %p') FollowUpDateText, IFNULL(f.AssignedTo,0) AssignedTo,
                                  IFNULL(concat(e.EmployeeName,' (',e.EmpCode,')'),'') EmployeeName, IFNULL(f.Purpose,'') Purpose, f.Status,
                                  " + OverdueSql + @" IsOverdue, IFNULL(f.Outcome,'') Outcome, IFNULL(f.Remarks,'') Remarks,
                                  IFNULL(DATE_FORMAT(f.DoneOn,'%d-%b-%Y %h:%i %p'),'') DoneOnText,
                                  IFNULL(ud.UserName, IFNULL(de.EmployeeName,'')) DoneByName,
                                  IFNULL(uc.UserName, IFNULL(ce.EmployeeName,'')) CreatedByName";

        // DoneBy / CreatedBy = HR user (web); DoneByEmployeeId / CreatedByEmployeeId = employee (employee app)
        internal const string FromSql = @"
                           from leadfollowup f
                           join leadmaster l on l.LeadId=f.LeadId and l.CompanyId=f.CompanyId and l.IsActive=1
                           left join employeemaster e on e.EmployeeId=f.AssignedTo
                           left join usermaster ud on ud.UserId=f.DoneBy
                           left join usermaster uc on uc.UserId=f.CreatedBy
                           left join employeemaster de on de.EmployeeId=f.DoneByEmployeeId
                           left join employeemaster ce on ce.EmployeeId=f.CreatedByEmployeeId
                           where f.CompanyId=@CID and f.IsActive=1";

        internal static FollowupRow ToRow(DataRow x) => new FollowupRow
        {
            FollowUpId = Convert.ToInt64(x["FollowUpId"]),
            LeadId = ToLong(x["LeadId"]),
            LeadNo = x["LeadNo"].ToString()!,
            CustomerName = x["CustomerName"].ToString()!,
            Mobile = x["Mobile"].ToString()!,
            Stage = x["Stage"].ToString()!,
            LeadPriority = x["LeadPriority"].ToString()!,
            FollowUpType = x["FollowUpType"].ToString()!,
            FollowUpDate = x["FollowUpDateText"].ToString()!,
            AssignedTo = ToInt(x["AssignedTo"]),
            EmployeeName = x["EmployeeName"].ToString()!,
            Purpose = x["Purpose"].ToString()!,
            Status = x["Status"].ToString()!,
            IsOverdue = ToBool(x["IsOverdue"]),
            Outcome = x["Outcome"].ToString()!,
            Remarks = x["Remarks"].ToString()!,
            DoneOn = x["DoneOnText"].ToString()!,
            DoneByName = x["DoneByName"].ToString()!,
            CreatedByName = x["CreatedByName"].ToString()!
        };

        private FollowupRow? LoadOne(long id)
        {
            DataTable Dt = GetTable(RowCols + FromSql + " and f.FollowUpId=@Id", ("@Id", id), ("@CID", CID));
            return Dt.Rows.Count == 0 ? null : ToRow(Dt.Rows[0]);
        }

        public IActionResult FollowupGetData(string? view, int employeeId = 0, string? type = null, long leadId = 0, string? fromDate = null, string? toDate = null)
        {
            DataTable Dt = new DataTable();
            long total;
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                string sql = RowCols + FromSql;
                switch (view)
                {
                    case "today": sql += " and f.Status='Pending' and date(f.FollowUpDate)=curdate()"; break;
                    case "overdue": sql += " and " + OverdueSql; break;
                    case "upcoming": sql += " and f.Status='Pending' and f.FollowUpDate >= curdate() + interval 1 day"; break;
                    case "pending": sql += " and f.Status='Pending'"; break;
                    case "done": sql += " and f.Status='Done'"; break;
                    case "cancelled": sql += " and f.Status='Cancelled'"; break;
                }
                if (employeeId > 0) { sql += " and f.AssignedTo=@Emp"; cmd.Parameters.AddWithValue("@Emp", employeeId); }
                if (HasFilter(type)) { sql += " and f.FollowUpType=@Type"; cmd.Parameters.AddWithValue("@Type", type); }
                if (leadId > 0) { sql += " and f.LeadId=@Lead"; cmd.Parameters.AddWithValue("@Lead", leadId); }
                if (DbDate(fromDate) is DateTime fd) { sql += " and f.FollowUpDate >= @From"; cmd.Parameters.AddWithValue("@From", fd.Date); }
                if (DbDate(toDate) is DateTime td) { sql += " and f.FollowUpDate < @To"; cmd.Parameters.AddWithValue("@To", td.Date.AddDays(1)); }

                // lead page: pending first (earliest on top), then history (latest on top)
                string order = leadId > 0 ? "f.Status='Pending' desc, case when f.Status='Pending' then f.FollowUpDate end, f.FollowUpDate desc, f.FollowUpId desc"
                             : view is "done" or "cancelled" or "all" ? "f.FollowUpDate desc" : "f.FollowUpDate";
                total = PrepareGrid(cmd, sql, new[] { "l.LeadNo", "l.CustomerName", "l.Mobile", "f.Purpose", "e.EmployeeName", "f.Outcome" }, order,
                                    new Dictionary<string, string> { { "FollowUpDate", "f.FollowUpDate" }, { "CustomerName", "l.CustomerName" }, { "DoneOn", "f.DoneOn" } });
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd))
                {
                    da.Fill(Dt);
                }
            }
            List<FollowupRow> list = new List<FollowupRow>();
            for (int i = 0; i < Dt.Rows.Count; i++) list.Add(ToRow(Dt.Rows[i]));
            return GridJson(total, list);
        }

        /// <summary>Counts for the tabs above the follow-up list.</summary>
        public IActionResult TabCounts(int employeeId = 0, long leadId = 0)
        {
            string sql = @"select sum(f.Status='Pending' and date(f.FollowUpDate)=curdate()) Today, sum(" + OverdueSql + @") Overdue,
                                  sum(f.Status='Pending' and f.FollowUpDate >= curdate() + interval 1 day) Upcoming, sum(f.Status='Pending') Pending,
                                  sum(f.Status='Done') Done, sum(f.Status='Cancelled') Cancelled, count(*) AllRows,
                                  sum(f.Status='Done' and date(f.DoneOn)=curdate()) DoneToday
                           from leadfollowup f join leadmaster l on l.LeadId=f.LeadId and l.CompanyId=f.CompanyId and l.IsActive=1
                           where f.CompanyId=@CID and f.IsActive=1";
            if (employeeId > 0) sql += " and f.AssignedTo=@Emp";
            if (leadId > 0) sql += " and f.LeadId=@Lead";
            DataRow r = GetTable(sql, ("@CID", CID), ("@Emp", employeeId), ("@Lead", leadId)).Rows[0];
            return Json(new
            {
                today = ToLong(r["Today"]), overdue = ToLong(r["Overdue"]), upcoming = ToLong(r["Upcoming"]), pending = ToLong(r["Pending"]),
                done = ToLong(r["Done"]), cancelled = ToLong(r["Cancelled"]), all = ToLong(r["AllRows"]), doneToday = ToLong(r["DoneToday"])
            });
        }

        #region Bell notifications + dashboard summary

        /// <summary>Pending follow-ups due today and overdue (top bar bell).</summary>
        public IActionResult Notifications()
        {
            DataTable Dt = GetTable(RowCols + FromSql + " and f.Status='Pending' and f.FollowUpDate < curdate() + interval 1 day order by f.FollowUpDate limit 8", ("@CID", CID));
            DataRow c = GetTable(@"select sum(date(f.FollowUpDate)=curdate()) Today, sum(f.FollowUpDate < curdate()) Overdue
                                   from leadfollowup f join leadmaster l on l.LeadId=f.LeadId and l.CompanyId=f.CompanyId and l.IsActive=1
                                   where f.CompanyId=@CID and f.IsActive=1 and f.Status='Pending'", ("@CID", CID)).Rows[0];
            List<FollowupRow> items = new List<FollowupRow>();
            foreach (DataRow r in Dt.Rows) items.Add(ToRow(r));
            return Json(new { today = ToLong(c["Today"]), overdue = ToLong(c["Overdue"]), items });
        }

        /// <summary>
        /// Dashboard tiles + list. Tiles: today, expired (overdue), next 3 / 7 / 10 days (from tomorrow).
        /// view: next10 (default: today .. +10 days), today, expired, d3, d7, d10.
        /// </summary>
        public IActionResult Upcoming(string? view)
        {
            const string Base = @" from leadfollowup f join leadmaster l on l.LeadId=f.LeadId and l.CompanyId=f.CompanyId and l.IsActive=1
                                   where f.CompanyId=@CID and f.IsActive=1 and f.Status='Pending'";
            DataRow c = GetTable(@"select sum(date(f.FollowUpDate)=curdate()) Today, sum(f.FollowUpDate < curdate()) Expired,
                                          sum(date(f.FollowUpDate) between curdate() + interval 1 day and curdate() + interval 3 day) D3,
                                          sum(date(f.FollowUpDate) between curdate() + interval 1 day and curdate() + interval 7 day) D7,
                                          sum(date(f.FollowUpDate) between curdate() + interval 1 day and curdate() + interval 10 day) D10" + Base, ("@CID", CID)).Rows[0];
            string where = view switch
            {
                "today" => " and date(f.FollowUpDate)=curdate()",
                "expired" => " and f.FollowUpDate < curdate()",
                "d3" => " and date(f.FollowUpDate) between curdate() + interval 1 day and curdate() + interval 3 day",
                "d7" => " and date(f.FollowUpDate) between curdate() + interval 1 day and curdate() + interval 7 day",
                "d10" => " and date(f.FollowUpDate) between curdate() + interval 1 day and curdate() + interval 10 day",
                _ => " and date(f.FollowUpDate) between curdate() and curdate() + interval 10 day"
            };
            DataTable Dt = GetTable(RowCols + ", datediff(date(f.FollowUpDate), curdate()) DaysLeft" + FromSql + " and f.Status='Pending'" + where
                                    + (view == "expired" ? " order by f.FollowUpDate desc" : " order by f.FollowUpDate") + " limit 100", ("@CID", CID));
            var rows = Dt.Rows.Cast<DataRow>().Select(r => new { row = ToRow(r), daysLeft = ToInt(r["DaysLeft"]) })
                         .Select(x => new
                         {
                             x.row.FollowUpId, x.row.LeadId, x.row.LeadNo, x.row.CustomerName, x.row.Mobile, x.row.Stage, x.row.FollowUpType, x.row.FollowUpDate,
                             x.row.EmployeeName, x.row.AssignedTo, x.row.Purpose, x.row.IsOverdue, DaysLeft = x.daysLeft
                         }).ToList();
            return Json(new
            {
                counts = new { today = ToLong(c["Today"]), expired = ToLong(c["Expired"]), d3 = ToLong(c["D3"]), d7 = ToLong(c["D7"]), d10 = ToLong(c["D10"]) },
                rows
            });
        }

        #endregion

        public IActionResult FollowupGet(long id)
        {
            Dictionary<string, object?>? d = GetRow(@"select f.FollowUpId, f.LeadId, f.FollowUpType, DATE_FORMAT(f.FollowUpDate,'%Y-%m-%dT%H:%i') FollowUpDate,
                                                            IFNULL(f.AssignedTo,0) AssignedTo, IFNULL(f.Purpose,'') Purpose, f.Status,
                                                            IFNULL(concat(e.EmployeeName,' (',e.EmpCode,')'),'') EmployeeName
                                                     from leadfollowup f left join employeemaster e on e.EmployeeId=f.AssignedTo
                                                     where f.FollowUpId=@Id and f.CompanyId=@CID and f.IsActive=1", ("@Id", id), ("@CID", CID));
            return d == null ? JsonFail("Follow-up not found.") : Json(new { success = true, data = d });
        }

        #endregion

        #region Lead-wise summary

        private const string LeadSummarySql = @"
            select * from (
                select l.LeadId, IFNULL(l.LeadNo,'') LeadNo, l.CustomerName, l.Mobile, l.Stage, l.Priority, IFNULL(u.UserName,'') OwnerName,
                       count(f.FollowUpId) Total, IFNULL(sum(f.Status='Done'),0) Done, IFNULL(sum(f.Status='Pending'),0) Pending,
                       IFNULL(sum(f.Status='Pending' and f.FollowUpDate < now()),0) Overdue,
                       max(case when f.Status='Done' then f.DoneOn end) LastOn,
                       min(case when f.Status='Pending' then f.FollowUpDate end) NextOn,
                       l.Stage in ('Disbursed','Rejected','Lost') IsClosed
                from leadmaster l
                left join usermaster u on u.UserId=l.AssignedTo
                left join leadfollowup f on f.LeadId=l.LeadId and f.CompanyId=l.CompanyId and f.IsActive=1 {EMP}
                where l.CompanyId=@CID and l.IsActive=1
                group by l.LeadId, l.LeadNo, l.CustomerName, l.Mobile, l.Stage, l.Priority, u.UserName
            ) x where 1=1";

        private string LeadSummaryFilter(MySqlCommand cmd, string? view, int employeeId)
        {
            string sql = LeadSummarySql.Replace("{EMP}", employeeId > 0 ? "and f.AssignedTo=@Emp" : "");
            if (employeeId > 0) { sql += " and x.Total > 0"; cmd.Parameters.AddWithValue("@Emp", employeeId); }
            switch (view)
            {
                case "pending": sql += " and x.Pending > 0"; break;
                case "overdue": sql += " and x.Overdue > 0"; break;
                case "none": sql += " and x.Pending = 0 and x.IsClosed = 0"; break;     // open lead, nothing scheduled
                case "never": sql += " and x.Total = 0 and x.IsClosed = 0"; break;      // open lead, never followed up
            }
            return sql;
        }

        public IActionResult LeadSummaryData(string? view, int employeeId = 0)
        {
            DataTable Dt = new DataTable();
            long total;
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                string sql = LeadSummaryFilter(cmd, view, employeeId);
                total = PrepareGrid(cmd, sql, new[] { "x.LeadNo", "x.CustomerName", "x.Mobile", "x.OwnerName" },
                                    "x.Overdue > 0 desc, x.NextOn is null, x.NextOn, x.LeadId desc",
                                    new Dictionary<string, string> { { "NextDate", "x.NextOn" }, { "LastDate", "x.LastOn" }, { "Priority", "field(x.Priority,'Hot','Warm','Cold')" } });
                cmd.CommandText = cmd.CommandText.Replace("select * from (", @"select x.*,
                       (select f2.Outcome from leadfollowup f2 where f2.LeadId=x.LeadId and f2.CompanyId=@CID and f2.IsActive=1 and f2.Status='Done'
                        order by f2.DoneOn desc, f2.FollowUpId desc limit 1) LastOutcome,
                       (select concat(f3.FollowUpType,'|',IFNULL(concat(e.EmployeeName,' (',e.EmpCode,')'),''),'|',f3.FollowUpId) from leadfollowup f3
                        left join employeemaster e on e.EmployeeId=f3.AssignedTo
                        where f3.LeadId=x.LeadId and f3.CompanyId=@CID and f3.IsActive=1 and f3.Status='Pending'
                        order by f3.FollowUpDate, f3.FollowUpId limit 1) NextInfo
                   from (");
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd))
                {
                    da.Fill(Dt);
                }
            }
            List<FollowupLeadRow> list = new List<FollowupLeadRow>();
            foreach (DataRow r in Dt.Rows)
            {
                string[] next = (r["NextInfo"] == DBNull.Value ? "||" : r["NextInfo"].ToString()!).Split('|');
                DateTime? nextOn = r["NextOn"] == DBNull.Value ? null : Convert.ToDateTime(r["NextOn"]);
                list.Add(new FollowupLeadRow
                {
                    LeadId = ToLong(r["LeadId"]),
                    LeadNo = r["LeadNo"].ToString()!,
                    CustomerName = r["CustomerName"].ToString()!,
                    Mobile = r["Mobile"].ToString()!,
                    Stage = r["Stage"].ToString()!,
                    Priority = r["Priority"].ToString()!,
                    OwnerName = r["OwnerName"].ToString()!,
                    Total = ToLong(r["Total"]),
                    Done = ToLong(r["Done"]),
                    Pending = ToLong(r["Pending"]),
                    Overdue = ToLong(r["Overdue"]),
                    LastDate = r["LastOn"] == DBNull.Value ? "" : Fmt(Convert.ToDateTime(r["LastOn"])),
                    LastOutcome = r["LastOutcome"] == DBNull.Value ? "" : r["LastOutcome"].ToString()!,
                    NextDate = nextOn == null ? "" : Fmt(nextOn.Value),
                    NextType = next[0],
                    NextEmployee = next.Length > 1 ? next[1] : "",
                    NextId = next.Length > 2 ? ToLong(next[2]) : 0,
                    NextOverdue = nextOn != null && nextOn.Value < DateTime.Now
                });
            }
            return GridJson(total, list);
        }

        public IActionResult LeadSummaryCounts(int employeeId = 0)
        {
            Dictionary<string, long> res = new Dictionary<string, long>();
            using (MySqlConnection con = OpenCon())
            {
                foreach (string v in new[] { "pending", "overdue", "none", "never", "all" })
                {
                    using (MySqlCommand cmd = new MySqlCommand("", con))
                    {
                        cmd.Parameters.AddWithValue("@CID", CID);
                        cmd.CommandText = "select count(*) from (" + LeadSummaryFilter(cmd, v, employeeId) + ") c";
                        res[v] = ToLong(cmd.ExecuteScalar());
                    }
                }
            }
            return Json(res);
        }

        #endregion

        #region Save / complete / delete

        /// <summary>Name of an active employee of this company, or null.</summary>
        private string? ActiveEmployee(MySqlConnection con, int employeeId)
        {
            using (MySqlCommand cmd = new MySqlCommand("select EmployeeName from employeemaster where EmployeeId=@Emp and CompanyId=@CID and IsActive=1 and Status='Active'", con))
            {
                cmd.Parameters.AddWithValue("@Emp", employeeId);
                cmd.Parameters.AddWithValue("@CID", CID);
                string name = Convert.ToString(cmd.ExecuteScalar()) ?? "";
                return name == "" ? null : name;
            }
        }

        private long Insert(MySqlConnection con, long leadId, string type, DateTime date, int assignedTo, string? purpose)
        {
            using (MySqlCommand cmd = new MySqlCommand(@"insert into leadfollowup (CompanyId, LeadId, FollowUpType, FollowUpDate, AssignedTo, Purpose, Status, CreatedBy)
                                                        values (@CID, @Lead, @Type, @Date, @Emp, @Purpose, 'Pending', @UID)", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.Parameters.AddWithValue("@Lead", leadId);
                cmd.Parameters.AddWithValue("@Type", type);
                cmd.Parameters.AddWithValue("@Date", date);
                cmd.Parameters.AddWithValue("@Emp", assignedTo > 0 ? (object)assignedTo : DBNull.Value);
                cmd.Parameters.AddWithValue("@Purpose", DbStr(purpose));
                cmd.Parameters.AddWithValue("@UID", UID);
                cmd.ExecuteNonQuery();
                return cmd.LastInsertedId;
            }
        }

        private static bool ParseDate(string? v, out DateTime d) =>
            DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.None, out d);

        [HttpPost]
        public IActionResult FollowupSave(FollowupModel m)
        {
            if (!FollowupLists.Types.Contains(m.FollowUpType)) return JsonFail("Select follow-up type.");
            if (!ParseDate(m.FollowUpDate, out DateTime date)) return JsonFail("Enter follow-up date and time.");
            if (date < DateTime.Now.AddMinutes(-5)) return JsonFail("Follow-up date and time cannot be in the past.");
            if ((m.Purpose ?? "").Trim().Length > 300) return JsonFail("Purpose can be at most 300 characters.");

            long id = m.FollowUpId, leadId = m.LeadId;
            using (MySqlConnection con = OpenCon())
            {
                string? empName = null;
                if (m.AssignedTo > 0 && (empName = ActiveEmployee(con, m.AssignedTo)) == null) return JsonFail("Selected employee is not active.");

                if (id > 0)
                {
                    DateTime oldDate; int oldEmp;
                    using (MySqlCommand cmd = new MySqlCommand("select Status, LeadId, FollowUpDate, IFNULL(AssignedTo,0) from leadfollowup where FollowUpId=@Id and CompanyId=@CID and IsActive=1", con))
                    {
                        cmd.Parameters.AddWithValue("@Id", id);
                        cmd.Parameters.AddWithValue("@CID", CID);
                        using (MySqlDataReader rd = cmd.ExecuteReader())
                        {
                            if (!rd.Read()) return JsonFail("Follow-up not found.");
                            if (rd.GetString(0) != "Pending") return JsonFail("Only a pending follow-up can be rescheduled.");
                            leadId = rd.GetInt64(1); oldDate = rd.GetDateTime(2); oldEmp = rd.GetInt32(3);
                        }
                    }
                    using (MySqlCommand cmd = new MySqlCommand(@"update leadfollowup set FollowUpType=@Type, FollowUpDate=@Date, AssignedTo=@Emp, Purpose=@Purpose, UpdatedOn=now()
                                                                where FollowUpId=@Id and CompanyId=@CID", con))
                    {
                        cmd.Parameters.AddWithValue("@Id", id);
                        cmd.Parameters.AddWithValue("@CID", CID);
                        cmd.Parameters.AddWithValue("@Type", m.FollowUpType);
                        cmd.Parameters.AddWithValue("@Date", date);
                        cmd.Parameters.AddWithValue("@Emp", m.AssignedTo > 0 ? (object)m.AssignedTo : DBNull.Value);
                        cmd.Parameters.AddWithValue("@Purpose", DbStr(m.Purpose));
                        cmd.ExecuteNonQuery();
                    }
                    if (oldDate != date)
                        LogActivity(con, leadId, "Follow-up", "Follow-up rescheduled", Fmt(oldDate) + " → " + Fmt(date));
                    else if (oldEmp != m.AssignedTo)
                        LogActivity(con, leadId, "Follow-up", "Follow-up reassigned", empName == null ? "Not assigned" : "Assigned to " + empName);
                }
                else
                {
                    if (!Owns(con, "leadmaster", "LeadId", leadId)) return JsonFail("Select the lead.");
                    id = Insert(con, leadId, m.FollowUpType, date, m.AssignedTo, m.Purpose);
                    LogActivity(con, leadId, "Follow-up", m.FollowUpType + " follow-up scheduled for " + Fmt(date),
                                string.Join(" · ", new[] { empName == null ? null : "Assigned to " + empName, (m.Purpose ?? "").Trim() }.Where(s => !string.IsNullOrEmpty(s))));
                }
                SyncNextFollowUp(con, leadId);
            }
            return JsonOk(m.FollowUpId == 0 ? "Follow-up scheduled." : "Follow-up updated.", leadId);
        }

        /// <summary>Records the result of a pending follow-up and optionally schedules the next one.</summary>
        [HttpPost]
        public IActionResult FollowupComplete(long followUpId, string action, string? outcome, string? remarks,
                                              bool scheduleNext, string? nextDate, string? nextType, int nextAssignedTo = 0, string? nextPurpose = null,
                                              bool closeLead = false)
        {
            bool done = action == "Done";
            if (!done && action != "Cancelled") return JsonFail("Choose done or cancel.");
            if (done && !FollowupLists.Outcomes.Contains(outcome)) return JsonFail("Select the outcome.");
            if (string.IsNullOrWhiteSpace(remarks)) return JsonFail(done ? "Enter what was discussed." : "Enter the reason for cancelling.");
            if (remarks.Trim().Length > 1000) return JsonFail("Remarks can be at most 1000 characters.");
            closeLead = done && closeLead && outcome is "Not Interested" or "Wrong Number";
            if (closeLead) scheduleNext = false;

            DateTime next = default;
            if (scheduleNext)
            {
                if (!FollowupLists.Types.Contains(nextType)) return JsonFail("Select the type of the next follow-up.");
                if (!ParseDate(nextDate, out next)) return JsonFail("Enter the next follow-up date and time.");
                if (next < DateTime.Now.AddMinutes(-5)) return JsonFail("Next follow-up cannot be in the past.");
                if ((nextPurpose ?? "").Trim().Length > 300) return JsonFail("Purpose can be at most 300 characters.");
            }

            long leadId; string type;
            using (MySqlConnection con = OpenCon())
            {
                using (MySqlCommand cmd = new MySqlCommand("select Status, LeadId, FollowUpType from leadfollowup where FollowUpId=@Id and CompanyId=@CID and IsActive=1", con))
                {
                    cmd.Parameters.AddWithValue("@Id", followUpId);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    using (MySqlDataReader rd = cmd.ExecuteReader())
                    {
                        if (!rd.Read()) return JsonFail("Follow-up not found.");
                        if (rd.GetString(0) != "Pending") return JsonFail("This follow-up is already " + rd.GetString(0).ToLower() + ".");
                        leadId = rd.GetInt64(1); type = rd.GetString(2);
                    }
                }
                if (!Owns(con, "leadmaster", "LeadId", leadId)) return JsonFail("Lead not found.");
                string? nextEmp = null;
                if (scheduleNext && nextAssignedTo > 0 && (nextEmp = ActiveEmployee(con, nextAssignedTo)) == null) return JsonFail("Employee for the next follow-up is not active.");

                using (MySqlCommand cmd = new MySqlCommand(@"update leadfollowup set Status=@Status, Outcome=@Outcome, Remarks=@Remarks, DoneOn=now(), DoneBy=@UID, UpdatedOn=now()
                                                            where FollowUpId=@Id and CompanyId=@CID and Status='Pending'", con))
                {
                    cmd.Parameters.AddWithValue("@Id", followUpId);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@UID", UID);
                    cmd.Parameters.AddWithValue("@Status", done ? "Done" : "Cancelled");
                    cmd.Parameters.AddWithValue("@Outcome", done ? outcome : DBNull.Value);
                    cmd.Parameters.AddWithValue("@Remarks", remarks.Trim());
                    if (cmd.ExecuteNonQuery() == 0) return JsonFail("This follow-up was already updated.");
                }

                long nextId = 0;
                if (scheduleNext)
                {
                    nextId = Insert(con, leadId, nextType!, next, nextAssignedTo, nextPurpose);
                    using (MySqlCommand cmd = new MySqlCommand("update leadfollowup set NextFollowUpId=@Next where FollowUpId=@Id and CompanyId=@CID", con))
                    {
                        cmd.Parameters.AddWithValue("@Next", nextId);
                        cmd.Parameters.AddWithValue("@Id", followUpId);
                        cmd.Parameters.AddWithValue("@CID", CID);
                        cmd.ExecuteNonQuery();
                    }
                }

                string desc = remarks.Trim() + (scheduleNext ? "\nNext: " + nextType + " on " + Fmt(next) + (nextEmp == null ? "" : " · " + nextEmp) : "");
                LogActivity(con, leadId, done ? "Follow-up" : "System", done ? type + " follow-up done · " + outcome : type + " follow-up cancelled", desc);

                if (closeLead)
                {
                    SetStage(con, leadId, CrmStages.Lost, forwardOnly: false);   // also cancels any other pending follow-ups
                    LogActivity(con, leadId, "Note", "Reason: " + CrmStages.Lost, "Follow-up outcome: " + outcome + " · " + remarks.Trim());
                }
                else if (done && outcome is "Interested" or "Documents Pending")
                {
                    SetStage(con, leadId, CrmStages.Verification);                 // forward only: moves a New Lead on
                }
                SyncNextFollowUp(con, leadId);
            }
            string msg = closeLead ? "Follow-up saved and lead closed as Lost."
                       : (done ? "Follow-up marked done." : "Follow-up cancelled.") + (scheduleNext ? " Next follow-up scheduled." : "");
            return JsonOk(msg, leadId);
        }

        [HttpPost]
        public IActionResult FollowupDelete(long id)
        {
            using (MySqlConnection con = OpenCon())
            {
                long leadId;
                using (MySqlCommand cmd = new MySqlCommand("select LeadId from leadfollowup where FollowUpId=@Id and CompanyId=@CID and IsActive=1", con))
                {
                    cmd.Parameters.AddWithValue("@Id", id);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    leadId = ToLong(cmd.ExecuteScalar());
                }
                if (leadId == 0) return JsonFail("Follow-up not found.");
                using (MySqlCommand cmd = new MySqlCommand("update leadfollowup set IsActive=0, UpdatedOn=now() where FollowUpId=@Id and CompanyId=@CID", con))
                {
                    cmd.Parameters.AddWithValue("@Id", id);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.ExecuteNonQuery();
                }
                SyncNextFollowUp(con, leadId);
            }
            return JsonOk("Follow-up deleted.");
        }

        #endregion
    }
}
