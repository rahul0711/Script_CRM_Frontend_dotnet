using System.Data;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using ScriptCRMApp.Models;

namespace ScriptCRMApp.Controllers
{
    /// <summary>
    /// Task Management: tasks / client visits assigned to employees (optionally for a lead),
    /// status updates with history, and task-wise reporting.
    /// </summary>
    public class TaskController : BaseController
    {
        internal const string OverdueSql = "(t.Status in ('Open','In Progress') and t.DueDate < now())";

        internal const string FromSql = @"
                           from taskmaster t
                           join employeemaster e on e.EmployeeId=t.AssignedTo
                           left join leadmaster l on l.LeadId=t.LeadId
                           left join usermaster u on u.UserId=t.CreatedBy
                           where t.CompanyId=@CID and t.IsActive=1";

        private const string FromWithDept = @"
                           from taskmaster t
                           join employeemaster e on e.EmployeeId=t.AssignedTo
                           left join departmentmaster d on d.DepartmentId=e.DepartmentId
                           where t.CompanyId=@CID and t.IsActive=1";

        #region Pages

        public IActionResult Index() => View();

        public IActionResult Report() => View();

        /// <summary>Entry page: assign a new task (optionally for a lead / employee) or edit one.</summary>
        public IActionResult Entry(long id = 0, long leadId = 0, int employeeId = 0, string? type = null)
        {
            if (id > 0)
            {
                TaskModel? t = LoadTask(id);
                if (t == null) return RedirectToAction("Index");
                if (t.Status is "Completed" or "Cancelled") return RedirectToAction("Detail", new { id });
            }
            ViewBag.Id = id;
            ViewBag.LeadId = leadId;
            ViewBag.LeadText = LeadText(leadId);
            ViewBag.EmployeeId = employeeId;
            ViewBag.EmployeeText = employeeId > 0 ? EmployeeText(employeeId) : "";
            ViewBag.Type = TaskLists.Types.Contains(type) ? type : (leadId > 0 ? "Lead Follow-up" : "Client Visit");
            return View();
        }

        /// <summary>Task page: details, status update and history.</summary>
        public IActionResult Detail(long id)
        {
            TaskModel? t = LoadTask(id);
            if (t == null) return RedirectToAction("Index");
            ViewBag.History = LoadHistory(id);
            return View(t);
        }

        #endregion

        #region List

        /// <summary>Applies the common filters (tab view, employee, type, lead, due-date range, department).</summary>
        internal static string Filters(MySqlCommand cmd, string sql, string? view, int employeeId, string? taskType, long leadId,
                               string? fromDate, string? toDate, int departmentId)
        {
            switch (view)
            {
                case "open": sql += " and t.Status='Open'"; break;
                case "progress": sql += " and t.Status='In Progress'"; break;
                case "pending": sql += " and t.Status in ('Open','In Progress')"; break;
                case "overdue": sql += " and " + OverdueSql; break;
                case "today": sql += " and t.Status in ('Open','In Progress') and date(t.DueDate)=curdate()"; break;
                case "completed": sql += " and t.Status='Completed'"; break;
                case "cancelled": sql += " and t.Status='Cancelled'"; break;
            }
            if (employeeId > 0) { sql += " and t.AssignedTo=@Emp"; cmd.Parameters.AddWithValue("@Emp", employeeId); }
            if (HasFilter(taskType)) { sql += " and t.TaskType=@Type"; cmd.Parameters.AddWithValue("@Type", taskType); }
            if (leadId > 0) { sql += " and t.LeadId=@Lead"; cmd.Parameters.AddWithValue("@Lead", leadId); }
            if (departmentId > 0) { sql += " and e.DepartmentId=@Dept"; cmd.Parameters.AddWithValue("@Dept", departmentId); }
            if (DbDate(fromDate) is DateTime f) { sql += " and t.DueDate >= @From"; cmd.Parameters.AddWithValue("@From", f.Date); }
            if (DbDate(toDate) is DateTime to) { sql += " and t.DueDate < @To"; cmd.Parameters.AddWithValue("@To", to.Date.AddDays(1)); }
            return sql;
        }

        internal const string RowCols = @"select t.TaskId, IFNULL(t.TaskNo,'') TaskNo, t.TaskType, t.Title, IFNULL(t.LeadId,0) LeadId,
                                  IFNULL(concat(IFNULL(l.LeadNo,''),' - ',l.CustomerName),'') LeadText,
                                  t.AssignedTo, concat(e.EmployeeName,' (',e.EmpCode,')') EmployeeName, t.Priority,
                                  DATE_FORMAT(t.DueDate,'%d-%b-%Y %h:%i %p') DueDateText, t.DueDate, t.Status,
                                  " + OverdueSql + @" IsOverdue,
                                  IFNULL(DATE_FORMAT(t.CompletedOn,'%d-%b-%Y %h:%i %p'),'') CompletedOnText, t.CompletedOn,
                                  IFNULL(t.VisitOutcome,'') VisitOutcome, IFNULL(u.UserName,'') AssignedByName,
                                  DATE_FORMAT(t.CreatedOn,'%d-%b-%Y') CreatedOnText, t.CreatedOn,
                                  IFNULL(t.ContactPerson,'') ContactPerson, IFNULL(t.ContactMobile,'') ContactMobile, IFNULL(t.VisitCity,'') VisitCity";

        internal static TaskRow ToRow(DataRow x) => new TaskRow
        {
            TaskId = Convert.ToInt64(x["TaskId"]),
            TaskNo = x["TaskNo"].ToString()!,
            TaskType = x["TaskType"].ToString()!,
            Title = x["Title"].ToString()!,
            LeadId = ToLong(x["LeadId"]),
            LeadText = x["LeadText"].ToString()!,
            AssignedTo = ToInt(x["AssignedTo"]),
            EmployeeName = x["EmployeeName"].ToString()!,
            Priority = x["Priority"].ToString()!,
            DueDate = x["DueDateText"].ToString()!,
            Status = x["Status"].ToString()!,
            IsOverdue = ToBool(x["IsOverdue"]),
            CompletedOn = x["CompletedOnText"].ToString()!,
            VisitOutcome = x["VisitOutcome"].ToString()!,
            AssignedByName = x["AssignedByName"].ToString()!,
            CreatedOn = x["CreatedOnText"].ToString()!,
            ContactPerson = x["ContactPerson"].ToString()!,
            ContactMobile = x["ContactMobile"].ToString()!,
            VisitCity = x["VisitCity"].ToString()!
        };

        public IActionResult TaskGetData(string? view, int employeeId = 0, string? taskType = null, long leadId = 0,
                                         string? fromDate = null, string? toDate = null, int departmentId = 0)
        {
            DataTable Dt = new DataTable();
            long total;
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                string sql = Filters(cmd, RowCols + FromSql, view, employeeId, taskType, leadId, fromDate, toDate, departmentId);
                total = PrepareGrid(cmd, sql, new[] { "t.TaskNo", "t.Title", "t.TaskType", "e.EmployeeName", "l.CustomerName", "l.LeadNo" },
                                    "IsOverdue desc, t.DueDate",
                                    new Dictionary<string, string> { { "DueDate", "t.DueDate" }, { "CompletedOn", "t.CompletedOn" }, { "CreatedOn", "t.CreatedOn" },
                                                                     { "Priority", "field(t.Priority,'High','Medium','Low')" } });
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd))
                {
                    da.Fill(Dt);
                }
            }
            List<TaskRow> list = new List<TaskRow>();
            for (int i = 0; i < Dt.Rows.Count; i++) list.Add(ToRow(Dt.Rows[i]));
            return GridJson(total, list);
        }

        /// <summary>Counts for the tabs above the task list.</summary>
        public IActionResult TabCounts(int employeeId = 0, long leadId = 0)
        {
            string sql = @"select sum(t.Status='Open') Open, sum(t.Status='In Progress') Progress, sum(t.Status in ('Open','In Progress')) Pending,
                                  sum(" + OverdueSql + @") Overdue, sum(t.Status in ('Open','In Progress') and date(t.DueDate)=curdate()) Today,
                                  sum(t.Status='Completed') Completed, sum(t.Status='Cancelled') Cancelled, count(*) AllTasks
                           from taskmaster t where t.CompanyId=@CID and t.IsActive=1";
            if (employeeId > 0) sql += " and t.AssignedTo=@Emp";
            if (leadId > 0) sql += " and t.LeadId=@Lead";
            DataRow r = GetTable(sql, ("@CID", CID), ("@Emp", employeeId), ("@Lead", leadId)).Rows[0];
            return Json(new
            {
                pending = ToLong(r["Pending"]), open = ToLong(r["Open"]), progress = ToLong(r["Progress"]), overdue = ToLong(r["Overdue"]),
                today = ToLong(r["Today"]), completed = ToLong(r["Completed"]), cancelled = ToLong(r["Cancelled"]), all = ToLong(r["AllTasks"])
            });
        }

        #endregion

        #region Load

        private string EmployeeText(int employeeId)
        {
            DataTable Dt = GetTable("select concat(EmployeeName,' (',EmpCode,')') T from employeemaster where EmployeeId=@Id and CompanyId=@CID and IsActive=1",
                                    ("@Id", employeeId), ("@CID", CID));
            return Dt.Rows.Count == 0 ? "" : Dt.Rows[0]["T"].ToString()!;
        }

        /// <summary>One task with display columns. Callers add their own filters after the where (e.g. " and t.AssignedTo=@Emp").</summary>
        internal const string DetailSql = @"select t.*, DATE_FORMAT(t.DueDate,'%Y-%m-%dT%H:%i') DueDateIso, " + OverdueSql + @" IsOverdueCalc,
                                             IFNULL(concat(IFNULL(l.LeadNo,''),' - ',l.CustomerName,' (',l.Mobile,')'),'') LeadText,
                                             concat(e.EmployeeName,' (',e.EmpCode,')') EmployeeName, e.Mobile EmployeeMobile,
                                             IFNULL(DATE_FORMAT(t.CheckInTime,'%Y-%m-%dT%H:%i'),'') CheckInIso,
                                             IFNULL(DATE_FORMAT(t.CheckOutTime,'%Y-%m-%dT%H:%i'),'') CheckOutIso,
                                             IFNULL(DATE_FORMAT(t.StartedOn,'%d-%b-%Y %h:%i %p'),'') StartedOnText,
                                             IFNULL(DATE_FORMAT(t.CompletedOn,'%d-%b-%Y %h:%i %p'),'') CompletedOnText,
                                             DATE_FORMAT(t.CreatedOn,'%d-%b-%Y %h:%i %p') CreatedOnText, IFNULL(u.UserName,'') AssignedByName
                                      from taskmaster t
                                      join employeemaster e on e.EmployeeId=t.AssignedTo
                                      left join leadmaster l on l.LeadId=t.LeadId
                                      left join usermaster u on u.UserId=t.CreatedBy
                                      where t.TaskId=@Id and t.CompanyId=@CID and t.IsActive=1";

        /// <summary>
        /// Task history, newest first. UpdatedBy is a usermaster id for HR/admin entries and NULL for entries
        /// made by the employee through the employee API, in which case the assignee's name is shown.
        /// </summary>
        internal const string HistorySql = @"select h.Status, IFNULL(h.Remarks,'') Remarks,
                                             IFNULL(u.UserName, IF(h.UpdatedBy is null, IFNULL(e.EmployeeName,''), '')) UpdatedByName,
                                             DATE_FORMAT(h.UpdatedOn,'%d-%b-%Y %h:%i %p') UpdatedOnText
                                      from taskupdate h
                                      left join usermaster u on u.UserId=h.UpdatedBy
                                      left join taskmaster t on t.TaskId=h.TaskId
                                      left join employeemaster e on e.EmployeeId=t.AssignedTo
                                      where h.TaskId=@Id and h.CompanyId=@CID order by h.UpdatedOn desc, h.TaskUpdateId desc";

        internal static TaskModel ToModel(DataRow x)
        {
            string? S(string c) => x[c] == DBNull.Value ? null : x[c].ToString();
            return new TaskModel
            {
                TaskId = Convert.ToInt64(x["TaskId"]),
                TaskNo = S("TaskNo") ?? "",
                TaskType = x["TaskType"].ToString()!,
                Title = x["Title"].ToString()!,
                Description = S("Description"),
                LeadId = ToLong(x["LeadId"]),
                AssignedTo = ToInt(x["AssignedTo"]),
                Priority = x["Priority"].ToString()!,
                DueDate = S("DueDateIso"),
                Status = x["Status"].ToString()!,
                VisitAddress = S("VisitAddress"),
                VisitCity = S("VisitCity"),
                ContactPerson = S("ContactPerson"),
                ContactMobile = S("ContactMobile"),
                LeadText = x["LeadText"].ToString()!,
                EmployeeName = x["EmployeeName"].ToString()!,
                EmployeeMobile = x["EmployeeMobile"].ToString()!,
                CheckInTime = x["CheckInIso"].ToString()!,
                CheckOutTime = x["CheckOutIso"].ToString()!,
                VisitOutcome = S("VisitOutcome") ?? "",
                CompletionRemarks = S("CompletionRemarks") ?? "",
                StartedOn = x["StartedOnText"].ToString()!,
                CompletedOn = x["CompletedOnText"].ToString()!,
                AssignedByName = x["AssignedByName"].ToString()!,
                CreatedOn = x["CreatedOnText"].ToString()!,
                IsOverdue = ToBool(x["IsOverdueCalc"])
            };
        }

        internal static List<TaskHistoryRow> ToHistory(DataTable Dt)
        {
            List<TaskHistoryRow> list = new List<TaskHistoryRow>();
            for (int i = 0; i < Dt.Rows.Count; i++)
                list.Add(new TaskHistoryRow
                {
                    Status = Dt.Rows[i]["Status"].ToString()!,
                    Remarks = Dt.Rows[i]["Remarks"].ToString()!,
                    UpdatedByName = Dt.Rows[i]["UpdatedByName"].ToString()!,
                    UpdatedOn = Dt.Rows[i]["UpdatedOnText"].ToString()!
                });
            return list;
        }

        private TaskModel? LoadTask(long id)
        {
            DataTable Dt = GetTable(DetailSql, ("@Id", id), ("@CID", CID));
            return Dt.Rows.Count == 0 ? null : ToModel(Dt.Rows[0]);
        }

        private List<TaskHistoryRow> LoadHistory(long id) => ToHistory(GetTable(HistorySql, ("@Id", id), ("@CID", CID)));

        public IActionResult TaskGet(long id)
        {
            TaskModel? t = LoadTask(id);
            return t == null ? JsonFail("Task not found.") : Json(new { success = true, data = t });
        }

        /// <summary>Lead address / contact, used to pre-fill a client visit.</summary>
        public IActionResult LeadContact(long leadId)
        {
            Dictionary<string, object?>? d = GetRow(@"select CustomerName, Mobile, IFNULL(Address,'') Address, IFNULL(City,'') City
                                                      from leadmaster where LeadId=@Id and CompanyId=@CID and IsActive=1", ("@Id", leadId), ("@CID", CID));
            return d == null ? JsonFail("Lead not found.") : Json(new { success = true, data = d });
        }

        #endregion

        #region Save / status / delete

        private void AddHistory(MySqlConnection con, long taskId, string status, string? remarks)
        {
            using (MySqlCommand cmd = new MySqlCommand("insert into taskupdate (CompanyId, TaskId, Status, Remarks, UpdatedBy) values (@CID, @Id, @Status, @Remarks, @UID)", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.Parameters.AddWithValue("@Id", taskId);
                cmd.Parameters.AddWithValue("@Status", status);
                cmd.Parameters.AddWithValue("@Remarks", DbStr(remarks));
                cmd.Parameters.AddWithValue("@UID", UID);
                cmd.ExecuteNonQuery();
            }
        }

        [HttpPost]
        public IActionResult TaskSave(TaskModel m)
        {
            if (!TaskLists.Types.Contains(m.TaskType)) return JsonFail("Select task type.");
            if (string.IsNullOrWhiteSpace(m.Title)) return JsonFail("Enter task title.");
            if (m.AssignedTo <= 0) return JsonFail("Select the employee to assign this task to.");
            if (!TaskLists.Priorities.Contains(m.Priority)) return JsonFail("Select priority.");
            if (!DateTime.TryParse(m.DueDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime due)) return JsonFail("Enter due date and time.");
            if (m.TaskType == "Lead Follow-up" && m.LeadId <= 0) return JsonFail("Select the lead for a lead follow-up.");
            bool visit = m.TaskType == TaskLists.ClientVisit;
            if (visit && string.IsNullOrWhiteSpace(m.VisitAddress)) return JsonFail("Enter the visit address.");
            string contactMobile = Regex.Replace(m.ContactMobile ?? "", @"[^\d+]", "");
            if (contactMobile != "" && contactMobile.TrimStart('+').Length < 10) return JsonFail("Contact mobile looks too short.");

            long id = m.TaskId;
            using (MySqlConnection con = OpenCon())
            {
                // employee must be an active employee of this company
                string empName;
                using (MySqlCommand cmd = new MySqlCommand("select EmployeeName from employeemaster where EmployeeId=@Emp and CompanyId=@CID and IsActive=1 and Status='Active'", con))
                {
                    cmd.Parameters.AddWithValue("@Emp", m.AssignedTo);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    empName = Convert.ToString(cmd.ExecuteScalar()) ?? "";
                    if (empName == "") return JsonFail("Selected employee is not active.");
                }
                if (m.LeadId > 0)
                {
                    using (MySqlCommand cmd = new MySqlCommand("select count(*) from leadmaster where LeadId=@Lead and CompanyId=@CID and IsActive=1", con))
                    {
                        cmd.Parameters.AddWithValue("@Lead", m.LeadId);
                        cmd.Parameters.AddWithValue("@CID", CID);
                        if (ToInt(cmd.ExecuteScalar()) == 0) return JsonFail("Selected lead was not found.");
                    }
                }
                long oldLead = 0; int oldEmp = 0;
                if (id > 0)
                {
                    using (MySqlCommand cmd = new MySqlCommand("select Status, IFNULL(LeadId,0) LeadId, AssignedTo from taskmaster where TaskId=@Id and CompanyId=@CID and IsActive=1", con))
                    {
                        cmd.Parameters.AddWithValue("@Id", id);
                        cmd.Parameters.AddWithValue("@CID", CID);
                        using (MySqlDataReader rd = cmd.ExecuteReader())
                        {
                            if (!rd.Read()) return JsonFail("Task not found.");
                            string st = rd.GetString(0);
                            if (st is "Completed" or "Cancelled") return JsonFail("A " + st.ToLower() + " task cannot be edited. Reopen it first.");
                            oldLead = rd.GetInt64(1); oldEmp = rd.GetInt32(2);
                        }
                    }
                }

                string cols = @"TaskType=@Type, Title=@Title, Description=@Desc, LeadId=@Lead, AssignedTo=@Emp, Priority=@Priority, DueDate=@Due,
                                VisitAddress=@Addr, VisitCity=@City, ContactPerson=@Person, ContactMobile=@CMobile";
                string sql = id == 0
                    ? "insert into taskmaster set CompanyId=@CID, Status='Open', CreatedBy=@UID, " + cols
                    : "update taskmaster set UpdatedOn=now(), " + cols + " where TaskId=@Id and CompanyId=@CID";
                using (MySqlCommand cmd = new MySqlCommand(sql, con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@UID", UID);
                    cmd.Parameters.AddWithValue("@Id", id);
                    cmd.Parameters.AddWithValue("@Type", m.TaskType);
                    cmd.Parameters.AddWithValue("@Title", m.Title.Trim());
                    cmd.Parameters.AddWithValue("@Desc", DbStr(m.Description));
                    cmd.Parameters.AddWithValue("@Lead", m.LeadId > 0 ? (object)m.LeadId : DBNull.Value);
                    cmd.Parameters.AddWithValue("@Emp", m.AssignedTo);
                    cmd.Parameters.AddWithValue("@Priority", m.Priority);
                    cmd.Parameters.AddWithValue("@Due", due);
                    cmd.Parameters.AddWithValue("@Addr", visit ? DbStr(m.VisitAddress) : DBNull.Value);
                    cmd.Parameters.AddWithValue("@City", visit ? DbStr(m.VisitCity) : DBNull.Value);
                    cmd.Parameters.AddWithValue("@Person", DbStr(m.ContactPerson));
                    cmd.Parameters.AddWithValue("@CMobile", DbStr(contactMobile));
                    cmd.ExecuteNonQuery();
                    if (id == 0) id = cmd.LastInsertedId;
                }

                if (m.TaskId == 0)
                {
                    using (MySqlCommand cmd = new MySqlCommand("update taskmaster set TaskNo=concat('TSK-',DATE_FORMAT(CreatedOn,'%y%m'),'-',LPAD(TaskId,5,'0')) where TaskId=@Id", con))
                    {
                        cmd.Parameters.AddWithValue("@Id", id);
                        cmd.ExecuteNonQuery();
                    }
                    AddHistory(con, id, "Open", "Assigned to " + empName + " · due " + due.ToString("dd-MMM-yyyy hh:mm tt", CultureInfo.InvariantCulture));
                    if (m.LeadId > 0) LogActivity(con, m.LeadId, "System", m.TaskType + " assigned to " + empName, m.Title.Trim() + " (due " + due.ToString("dd-MMM hh:mm tt", CultureInfo.InvariantCulture) + ")");
                }
                else if (oldEmp != m.AssignedTo)
                {
                    AddHistory(con, id, "Reassigned", "Reassigned to " + empName);
                }
            }
            return JsonOk(m.TaskId == 0 ? "Task assigned." : "Task updated.", id);
        }

        /// <summary>Status update from the task page (start / progress note / complete / cancel / reopen).</summary>
        [HttpPost]
        public IActionResult TaskUpdate(long taskId, string status, string? remarks, string? checkIn, string? checkOut, string? outcome)
        {
            if (!TaskLists.Statuses.Contains(status)) return JsonFail("Select status.");
            using (MySqlConnection con = OpenCon())
            {
                string cur, type, title; long leadId;
                using (MySqlCommand cmd = new MySqlCommand("select Status, TaskType, Title, IFNULL(LeadId,0) from taskmaster where TaskId=@Id and CompanyId=@CID and IsActive=1", con))
                {
                    cmd.Parameters.AddWithValue("@Id", taskId);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    using (MySqlDataReader rd = cmd.ExecuteReader())
                    {
                        if (!rd.Read()) return JsonFail("Task not found.");
                        cur = rd.GetString(0); type = rd.GetString(1); title = rd.GetString(2); leadId = rd.GetInt64(3);
                    }
                }

                bool closed = cur is "Completed" or "Cancelled";
                if (closed && status != "Open") return JsonFail("This task is " + cur.ToLower() + ". Choose Reopen to work on it again.");
                if (!closed && status == "Open" && cur == "In Progress") return JsonFail("A task in progress cannot go back to Open. Add a progress note instead.");
                if ((status is "Completed" or "Cancelled" || closed || status == cur) && string.IsNullOrWhiteSpace(remarks))
                    return JsonFail(closed ? "Enter the reason for reopening." : status == cur ? "Enter a progress note." : "Enter remarks for " + status.ToLower() + ".");

                object inTime = DBNull.Value, outTime = DBNull.Value;
                if (type == TaskLists.ClientVisit && status == "Completed")
                {
                    if (!TaskLists.VisitOutcomes.Contains(outcome)) return JsonFail("Select the visit outcome.");
                    if (!DateTime.TryParse(checkIn, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime ci)) return JsonFail("Enter check-in time.");
                    inTime = ci;
                    if (!string.IsNullOrWhiteSpace(checkOut))
                    {
                        if (!DateTime.TryParse(checkOut, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime co)) return JsonFail("Check-out time is not valid.");
                        if (co < ci) return JsonFail("Check-out cannot be before check-in.");
                        if (co > DateTime.Now.AddMinutes(5)) return JsonFail("Check-out cannot be in the future.");
                        outTime = co;
                    }
                    if (ci > DateTime.Now.AddMinutes(5)) return JsonFail("Check-in cannot be in the future.");
                }

                string sql = status switch
                {
                    "In Progress" => "update taskmaster set Status='In Progress', StartedOn=IFNULL(StartedOn,now()), UpdatedOn=now() where TaskId=@Id and CompanyId=@CID",
                    "Completed" => @"update taskmaster set Status='Completed', StartedOn=IFNULL(StartedOn,now()), CompletedOn=now(), CompletionRemarks=@Remarks,
                                            CheckInTime=IFNULL(@In,CheckInTime), CheckOutTime=IFNULL(@Out,CheckOutTime), VisitOutcome=IFNULL(@Outcome,VisitOutcome), UpdatedOn=now()
                                     where TaskId=@Id and CompanyId=@CID",
                    "Cancelled" => "update taskmaster set Status='Cancelled', CompletedOn=now(), CompletionRemarks=@Remarks, UpdatedOn=now() where TaskId=@Id and CompanyId=@CID",
                    _ => closed
                        ? "update taskmaster set Status='Open', CompletedOn=null, UpdatedOn=now() where TaskId=@Id and CompanyId=@CID"
                        : "update taskmaster set UpdatedOn=now() where TaskId=@Id and CompanyId=@CID"
                };
                using (MySqlCommand cmd = new MySqlCommand(sql, con))
                {
                    cmd.Parameters.AddWithValue("@Id", taskId);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@Remarks", DbStr(remarks));
                    cmd.Parameters.AddWithValue("@In", inTime);
                    cmd.Parameters.AddWithValue("@Out", outTime);
                    cmd.Parameters.AddWithValue("@Outcome", type == TaskLists.ClientVisit && status == "Completed" ? outcome : DBNull.Value);
                    cmd.ExecuteNonQuery();
                }

                string histStatus = closed ? "Reopened" : (status == cur ? "Note" : status);
                string histRemarks = (remarks ?? "").Trim();
                if (type == TaskLists.ClientVisit && status == "Completed") histRemarks = "Outcome: " + outcome + (histRemarks == "" ? "" : " · " + histRemarks);
                AddHistory(con, taskId, histStatus, histRemarks);

                if (leadId > 0 && status is "Completed" or "Cancelled")
                    LogActivity(con, leadId, status == "Completed" ? "Task" : "System", type + " " + status.ToLower() + ": " + title, histRemarks);
            }
            string msg = status switch { "In Progress" => "Task started.", "Completed" => "Task completed.", "Cancelled" => "Task cancelled.", _ => "Task updated." };
            return JsonOk(msg, taskId);
        }

        [HttpPost]
        public IActionResult TaskDelete(long id)
        {
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("update taskmaster set IsActive=0, UpdatedOn=now() where TaskId=@Id and CompanyId=@CID", con))
            {
                cmd.Parameters.AddWithValue("@Id", id);
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.ExecuteNonQuery();
            }
            return JsonOk("Task deleted.");
        }

        #endregion

        #region Reporting

        private List<TaskReportRow> Group(string keyCol, string nameCol, string subCol, string? fromDate, string? toDate, int employeeId, string? taskType, int departmentId)
        {
            DataTable Dt = new DataTable();
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                string sql = $@"select {keyCol} K, {nameCol} N, {subCol} S, count(*) Total,
                                       sum(t.Status='Open') Open, sum(t.Status='In Progress') InProgress,
                                       sum(t.Status='Completed') Completed, sum(t.Status='Cancelled') Cancelled,
                                       sum({OverdueSql}) Overdue, sum(t.Status='Completed' and t.CompletedOn<=t.DueDate) OnTime,
                                       avg(case when t.Status='Completed' then TIMESTAMPDIFF(MINUTE,t.CreatedOn,t.CompletedOn) end)/60 AvgHours
                                {FromWithDept}";
                sql = Filters(cmd, sql, null, employeeId, taskType, 0, fromDate, toDate, departmentId);
                sql += " group by K, N, S order by Total desc, N";
                cmd.CommandText = sql;
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd))
                {
                    da.Fill(Dt);
                }
            }
            List<TaskReportRow> list = new List<TaskReportRow>();
            foreach (DataRow r in Dt.Rows)
            {
                TaskReportRow x = new TaskReportRow
                {
                    Key = r["K"].ToString()!,
                    Name = r["N"].ToString()!,
                    Sub = r["S"].ToString()!,
                    Total = ToLong(r["Total"]),
                    Open = ToLong(r["Open"]),
                    InProgress = ToLong(r["InProgress"]),
                    Completed = ToLong(r["Completed"]),
                    Cancelled = ToLong(r["Cancelled"]),
                    Overdue = ToLong(r["Overdue"]),
                    OnTime = ToLong(r["OnTime"]),
                    AvgHours = Math.Round(ToDec(r["AvgHours"]), 1)
                };
                long workable = x.Total - x.Cancelled;
                x.CompletionPct = workable > 0 ? Math.Round(100m * x.Completed / workable, 1) : 0;
                x.OnTimePct = x.Completed > 0 ? Math.Round(100m * x.OnTime / x.Completed, 1) : 0;
                list.Add(x);
            }
            return list;
        }

        /// <summary>Task-wise report: totals, per employee, per task type and client-visit outcomes.</summary>
        public IActionResult ReportData(string? fromDate, string? toDate, int employeeId = 0, string? taskType = null, int departmentId = 0)
        {
            List<TaskReportRow> byEmployee = Group("t.AssignedTo", "concat(e.EmployeeName,' (',e.EmpCode,')')", "IFNULL(d.DepartmentName,'')", fromDate, toDate, employeeId, taskType, departmentId);
            List<TaskReportRow> byType = Group("t.TaskType", "t.TaskType", "''", fromDate, toDate, employeeId, taskType, departmentId);

            long total = byType.Sum(x => x.Total), completed = byType.Sum(x => x.Completed), cancelled = byType.Sum(x => x.Cancelled), onTime = byType.Sum(x => x.OnTime);
            decimal avg = completed > 0 ? Math.Round(byType.Where(x => x.Completed > 0).Sum(x => x.AvgHours * x.Completed) / completed, 1) : 0;
            var summary = new
            {
                Total = total,
                Pending = byType.Sum(x => x.Open + x.InProgress),
                Overdue = byType.Sum(x => x.Overdue),
                Completed = completed,
                Cancelled = cancelled,
                CompletionPct = total - cancelled > 0 ? Math.Round(100m * completed / (total - cancelled), 1) : 0,
                OnTimePct = completed > 0 ? Math.Round(100m * onTime / completed, 1) : 0,
                AvgHours = avg
            };

            List<object> outcomes = new List<object>();
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                string sql = Filters(cmd, "select t.VisitOutcome O, count(*) C " + FromSql + " and t.TaskType='Client Visit' and t.Status='Completed' and t.VisitOutcome is not null",
                                     null, employeeId, null, 0, fromDate, toDate, departmentId);
                cmd.CommandText = sql + " group by t.VisitOutcome order by C desc";
                using (MySqlDataReader rd = cmd.ExecuteReader())
                    while (rd.Read()) outcomes.Add(new { Outcome = rd.GetString(0), Count = rd.GetInt64(1) });
            }
            return Json(new { summary, byEmployee, byType, outcomes });
        }

        /// <summary>Task register as CSV (opens in Excel), with the same filters as the report.</summary>
        public IActionResult ExportCsv(string? view, string? fromDate, string? toDate, int employeeId = 0, string? taskType = null, int departmentId = 0)
        {
            DataTable Dt = new DataTable();
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                string sql = Filters(cmd, RowCols + @", IFNULL(t.CompletionRemarks,'') CompletionRemarks,
                                      IFNULL(TIMESTAMPDIFF(MINUTE,t.CreatedOn,t.CompletedOn),0) Minutes,
                                      IFNULL(DATEDIFF(IFNULL(t.CompletedOn,now()), t.DueDate),0) DelayDays" + FromSql,
                                     view, employeeId, taskType, 0, fromDate, toDate, departmentId);
                cmd.CommandText = sql + " order by t.DueDate";
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd))
                {
                    da.Fill(Dt);
                }
            }

            // Values starting with = + - @ are prefixed so Excel does not run them as formulas
            static string Csv(string? v)
            {
                v ??= "";
                if (v.Length > 0 && "=+-@\t\r".IndexOf(v[0]) >= 0) v = "'" + v;
                return "\"" + v.Replace("\"", "\"\"") + "\"";
            }
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Task No,Type,Title,Lead,Assigned To,Priority,Assigned On,Due,Status,Overdue,Completed On,Hours Taken,Days Late,Visit Outcome,Remarks,Assigned By");
            foreach (DataRow r in Dt.Rows)
            {
                TaskRow t = ToRow(r);
                bool done = t.Status == "Completed";
                long delay = ToLong(r["DelayDays"]);
                sb.AppendLine(string.Join(",", new[]
                {
                    Csv(t.TaskNo), Csv(t.TaskType), Csv(t.Title), Csv(t.LeadText), Csv(t.EmployeeName), Csv(t.Priority), Csv(t.CreatedOn), Csv(t.DueDate),
                    Csv(t.Status), Csv(t.IsOverdue ? "Yes" : "No"), Csv(t.CompletedOn),
                    Csv(done ? Math.Round(ToDec(r["Minutes"]) / 60m, 1).ToString(CultureInfo.InvariantCulture) : ""),
                    Csv((done || t.IsOverdue) && delay > 0 ? delay.ToString(CultureInfo.InvariantCulture) : ""),
                    Csv(t.VisitOutcome), Csv(r["CompletionRemarks"].ToString()), Csv(t.AssignedByName)
                }));
            }
            byte[] bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
            return File(bytes, "text/csv", "TaskRegister_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".csv");
        }

        #endregion
    }
}
