using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using ScriptCRMApp.Models;

namespace ScriptCRMApp.Controllers
{
    /// <summary>
    /// Attendance: punch log, manual punch, miss punch, in-out report and the monthly absent / present register.
    /// Daily status is calculated from the punches and the employee's shift (see <see cref="Calc"/>).
    /// </summary>
    public class AttendanceController : BaseController
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private const int MaxDays = 62;          // longest range for the day-wise reports

        #region Pages

        public IActionResult Log() => View();
        public IActionResult ManualPunch() => View();
        public IActionResult MissPunch() => View();
        public IActionResult InOut() => View();
        public IActionResult Monthly() => View();
        public IActionResult Import() => View();

        /// <summary>Entry page: add manual punch(es). Can be pre-filled from Miss Punch.</summary>
        public IActionResult ManualPunchEntry(int employeeId = 0, string? date = null, string? type = null)
        {
            ViewBag.EmployeeId = 0;
            ViewBag.EmployeeText = "";
            if (employeeId > 0)
            {
                Dictionary<string, object?>? e = GetRow("select concat(EmployeeName,' (',EmpCode,')') T from employeemaster where EmployeeId=@Id and CompanyId=@CID and IsActive=1",
                                                        ("@Id", employeeId), ("@CID", CID));
                if (e != null) { ViewBag.EmployeeId = employeeId; ViewBag.EmployeeText = e["T"]?.ToString() ?? ""; }
            }
            ViewBag.Date = DbDate(date) is DateTime d ? d.ToString("yyyy-MM-dd") : DateTime.Today.ToString("yyyy-MM-dd");
            ViewBag.Type = type == "In" || type == "Out" ? type : "";
            return View();
        }

        #endregion

        #region Attendance calculation

        private static (DateTime from, DateTime to)? Range(string? fromDate, string? toDate)
        {
            DateTime from = DbDate(fromDate) is DateTime f ? f.Date : DateTime.Today;
            DateTime to = DbDate(toDate) is DateTime t ? t.Date : from;
            if (to < from) return null;
            return (from, to);
        }

        private static HashSet<DayOfWeek> ParseOff(object v, bool hasShift)
        {
            HashSet<DayOfWeek> set = new HashSet<DayOfWeek>();
            if (!hasShift) { set.Add(DayOfWeek.Sunday); return set; }
            foreach (string s in (v == DBNull.Value ? "" : v.ToString()!).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (Enum.TryParse(s, true, out DayOfWeek d)) set.Add(d);
            return set;
        }

        /// <summary>Employees who were on the rolls at any time in the range.</summary>
        internal static List<AttEmployee> LoadEmployees(MySqlConnection con, string cid, DateTime from, DateTime to, int employeeId, int departmentId)
        {
            string sql = @"select e.EmployeeId, e.EmpCode, e.EmployeeName, IFNULL(d.DepartmentName,'') Department, IFNULL(g.DesignationName,'') Designation,
                                  s.ShiftId, IFNULL(s.ShiftName,'') ShiftName, s.StartTime, s.EndTime, IFNULL(s.GraceMinutes,0) GraceMinutes,
                                  IFNULL(s.HalfDayHours,4) HalfDayHours, IFNULL(s.FullDayHours,8) FullDayHours, s.WeeklyOff, e.DateOfJoining, e.DateOfLeaving
                           from employeemaster e
                           left join departmentmaster d on d.DepartmentId=e.DepartmentId
                           left join designationmaster g on g.DesignationId=e.DesignationId
                           left join shiftmaster s on s.ShiftId=e.ShiftId and s.CompanyId=e.CompanyId
                           where e.CompanyId=@CID and e.IsActive=1
                             and (e.DateOfJoining is null or e.DateOfJoining <= @To)
                             and (e.Status='Active' or (e.DateOfLeaving is not null and e.DateOfLeaving >= @From))";
            if (employeeId > 0) sql += " and e.EmployeeId=@Emp";
            if (departmentId > 0) sql += " and e.DepartmentId=@Dept";
            sql += " order by e.EmployeeName, e.EmpCode";
            List<AttEmployee> list = new List<AttEmployee>();
            using (MySqlCommand cmd = new MySqlCommand(sql, con))
            {
                cmd.Parameters.AddWithValue("@CID", cid);
                cmd.Parameters.AddWithValue("@From", from);
                cmd.Parameters.AddWithValue("@To", to);
                cmd.Parameters.AddWithValue("@Emp", employeeId);
                cmd.Parameters.AddWithValue("@Dept", departmentId);
                DataTable Dt = new DataTable();
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd)) da.Fill(Dt);
                foreach (DataRow r in Dt.Rows)
                {
                    bool hasShift = r["ShiftId"] != DBNull.Value;
                    AttEmployee e = new AttEmployee
                    {
                        EmployeeId = ToInt(r["EmployeeId"]),
                        EmpCode = r["EmpCode"].ToString()!,
                        EmployeeName = r["EmployeeName"].ToString()!,
                        Department = r["Department"].ToString()!,
                        Designation = r["Designation"].ToString()!,
                        ShiftName = r["ShiftName"].ToString()!,
                        GraceMinutes = ToInt(r["GraceMinutes"]),
                        HalfDayHours = ToDec(r["HalfDayHours"]),
                        FullDayHours = ToDec(r["FullDayHours"]),
                        WeeklyOff = ParseOff(r["WeeklyOff"], hasShift),
                        DateOfJoining = r["DateOfJoining"] == DBNull.Value ? null : Convert.ToDateTime(r["DateOfJoining"]),
                        DateOfLeaving = r["DateOfLeaving"] == DBNull.Value ? null : Convert.ToDateTime(r["DateOfLeaving"])
                    };
                    if (hasShift && r["StartTime"] is TimeSpan st && r["EndTime"] is TimeSpan et) { e.ShiftStart = st; e.ShiftEnd = et; }
                    list.Add(e);
                }
            }
            return list;
        }

        /// <summary>Active punches of the employees, a little wider than the range (night shifts).</summary>
        internal static Dictionary<int, List<(DateTime Time, string Source)>> LoadPunches(MySqlConnection con, string cid, DateTime from, DateTime to, List<AttEmployee> emps)
        {
            Dictionary<int, List<(DateTime, string)>> map = emps.ToDictionary(e => e.EmployeeId, e => new List<(DateTime, string)>());
            if (emps.Count == 0) return map;
            string sql = "select EmployeeId, PunchTime, Source from attendancelog where CompanyId=@CID and IsActive=1 and PunchTime >= @From and PunchTime < @To";
            if (emps.Count <= 200) sql += " and EmployeeId in (" + string.Join(",", emps.Select(e => e.EmployeeId)) + ")";   // ints from the DB
            sql += " order by PunchTime";
            using (MySqlCommand cmd = new MySqlCommand(sql, con))
            {
                cmd.Parameters.AddWithValue("@CID", cid);
                cmd.Parameters.AddWithValue("@From", from.AddDays(-1));
                cmd.Parameters.AddWithValue("@To", to.AddDays(2));
                using (MySqlDataReader rd = cmd.ExecuteReader())
                    while (rd.Read())
                        if (map.TryGetValue(rd.GetInt32(0), out List<(DateTime, string)>? l)) l.Add((rd.GetDateTime(1), rd.GetString(2)));
            }
            return map;
        }

        internal static Dictionary<DateTime, string> LoadHolidays(MySqlConnection con, string cid, DateTime from, DateTime to)
        {
            Dictionary<DateTime, string> map = new Dictionary<DateTime, string>();
            using (MySqlCommand cmd = new MySqlCommand("select HolidayDate, HolidayName from holidaymaster where CompanyId=@CID and IsActive=1 and HolidayDate between @From and @To", con))
            {
                cmd.Parameters.AddWithValue("@CID", cid);
                cmd.Parameters.AddWithValue("@From", from);
                cmd.Parameters.AddWithValue("@To", to);
                using (MySqlDataReader rd = cmd.ExecuteReader())
                    while (rd.Read()) map[rd.GetDateTime(0).Date] = rd.GetString(1);
            }
            return map;
        }

        private static string T(DateTime d) => d.ToString("hh:mm tt", Inv);

        /// <summary>
        /// Status of one employee-day. The attendance day starts 4 hours before the shift start (so night shifts work);
        /// first punch = In, last punch = Out. Worked hours against the shift's full / half-day hours give P / HD / AB;
        /// one punch only = MP (miss punch); punches on a weekly off or holiday = WOP.
        /// Weekly off / holiday: no punch = WO / PH (also for future dates, they are known in advance);
        /// a single punch on an off day does not turn it into a miss punch – it stays WO / PH.
        /// </summary>
        internal static AttDay Calc(AttEmployee e, DateTime date, List<(DateTime Time, string Source)> punches, Dictionary<DateTime, string> holidays, DateTime now)
        {
            AttDay a = new AttDay
            {
                EmployeeId = e.EmployeeId, EmpCode = e.EmpCode, EmployeeName = e.EmployeeName, Department = e.Department, Shift = e.ShiftText,
                Date = date.ToString("yyyy-MM-dd"), DateText = date.ToString("dd-MMM-yyyy (ddd)", Inv)
            };
            DateTime shiftStart = date.Add(e.ShiftStart);
            DateTime shiftEnd = date.Add(e.ShiftEnd);
            if (e.ShiftEnd <= e.ShiftStart) shiftEnd = shiftEnd.AddDays(1);
            DateTime winStart = shiftStart.AddHours(-4), winEnd = winStart.AddDays(1);

            List<(DateTime Time, string Source)> ps = punches.Where(p => p.Time >= winStart && p.Time < winEnd).ToList();
            a.Punches = ps.Count;
            a.PunchList = string.Join(", ", ps.Select(p => T(p.Time) + (p.Source == "Manual" ? " (M)" : p.Source == AttCodes.MobileSource ? " (App)" : "")));
            a.HasManual = ps.Any(p => p.Source == "Manual");
            bool off = e.WeeklyOff.Contains(date.DayOfWeek);
            if (holidays.TryGetValue(date, out string? hol)) a.Holiday = hol;

            if ((e.DateOfJoining is DateTime doj && date < doj.Date) || (e.DateOfLeaving is DateTime dol && date > dol.Date)) { a.Status = AttCodes.NotApplicable; return a; }
            if (date > now.Date && ps.Count == 0) { a.Status = a.Holiday != "" ? AttCodes.Holiday : off ? AttCodes.WeeklyOff : AttCodes.Future; return a; }

            if (ps.Count == 0)
            {
                a.Status = a.Holiday != "" ? AttCodes.Holiday : off ? AttCodes.WeeklyOff : (now < shiftEnd ? AttCodes.Future : AttCodes.Absent);
                return a;
            }

            DateTime inT = ps[0].Time;
            a.InTime = T(inT);
            bool workday = !off && a.Holiday == "";
            if (workday && inT > shiftStart.AddMinutes(e.GraceMinutes)) a.LateMinutes = (int)(inT - shiftStart).TotalMinutes;

            if (ps.Count == 1)
            {
                if (now < winEnd) { a.Status = AttCodes.In; return a; }          // still on duty
                if (!workday) { a.Status = a.Holiday != "" ? AttCodes.Holiday : AttCodes.WeeklyOff; return a; }   // day off is not lost for one stray punch
                a.Status = AttCodes.MissPunch;
                a.MissingType = inT < shiftStart.AddTicks((shiftEnd - shiftStart).Ticks / 2) ? "Out" : "In";
                if (a.MissingType == "In") { a.OutTime = a.InTime; a.InTime = ""; a.LateMinutes = 0; }
                return a;
            }

            DateTime outT = ps[^1].Time;
            a.OutTime = T(outT);
            a.WorkMinutes = (int)(outT - inT).TotalMinutes;
            int shiftMin = (int)(shiftEnd - shiftStart).TotalMinutes;
            if (!workday)
            {
                a.Status = AttCodes.WeeklyOffPresent;
                a.OtMinutes = a.WorkMinutes;
            }
            else
            {
                a.Status = a.WorkMinutes >= (int)(e.FullDayHours * 60) ? AttCodes.Present
                         : a.WorkMinutes >= (int)(e.HalfDayHours * 60) ? AttCodes.HalfDay : AttCodes.Absent;
                if (outT < shiftEnd) a.EarlyMinutes = (int)(shiftEnd - outT).TotalMinutes;
                a.OtMinutes = Math.Max(0, a.WorkMinutes - shiftMin);
            }
            if (a.OtMinutes < 30) a.OtMinutes = 0;                                   // under 30 minutes is not overtime
            return a;
        }

        /// <summary>Calculated days for every employee × date in the range.</summary>
        private (List<AttEmployee> emps, List<AttDay> days, Dictionary<DateTime, string> holidays) Compute(DateTime from, DateTime to, int employeeId, int departmentId)
        {
            using (MySqlConnection con = OpenCon())
                return Compute(con, CID, from, to, employeeId, departmentId);
        }

        /// <summary>Shared with the employee API (EmployeeApiController), so both always calculate the same way.</summary>
        internal static (List<AttEmployee> emps, List<AttDay> days, Dictionary<DateTime, string> holidays) Compute(MySqlConnection con, string cid, DateTime from, DateTime to, int employeeId, int departmentId)
        {
            List<AttDay> days = new List<AttDay>();
            List<AttEmployee> emps = LoadEmployees(con, cid, from, to, employeeId, departmentId);
            Dictionary<int, List<(DateTime, string)>> punches = LoadPunches(con, cid, from, to, emps);
            Dictionary<DateTime, string> holidays = LoadHolidays(con, cid, from, to);
            DateTime now = DateTime.Now;
            foreach (AttEmployee e in emps)
                for (DateTime d = from; d <= to; d = d.AddDays(1))
                    days.Add(Calc(e, d, punches[e.EmployeeId], holidays, now));
            return (emps, days, holidays);
        }

        /// <summary>
        /// The attendance day a punch at <paramref name="at"/> belongs to: the day starts 4 hours before the shift start
        /// (same window as <see cref="Calc"/>), so a night-shift Out at 02:00 counts for the previous date.
        /// </summary>
        internal static DateTime AttendanceDate(AttEmployee e, DateTime at) =>
            at < at.Date.Add(e.ShiftStart).AddHours(-4) ? at.Date.AddDays(-1) : at.Date;

        internal static (DateTime start, DateTime end) DayWindow(AttEmployee e, DateTime date)
        {
            DateTime start = date.Add(e.ShiftStart).AddHours(-4);
            return (start, start.AddDays(1));
        }

        private static string Hm(int minutes) => minutes <= 0 ? "" : (minutes / 60) + ":" + (minutes % 60).ToString("00");

        private static string Csv(string? v)
        {
            v ??= "";
            if (v.Length > 0 && "=+-@\t\r".IndexOf(v[0]) >= 0) v = "'" + v;
            return "\"" + v.Replace("\"", "\"\"") + "\"";
        }

        private FileContentResult CsvFile(StringBuilder sb, string name) =>
            File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv", name + "_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".csv");

        #endregion

        #region Attendance log (punches)

        public IActionResult LogGetData(string? fromDate, string? toDate, int employeeId = 0, int departmentId = 0, string? source = null)
        {
            string sql = @"select p.PunchId, p.EmployeeId, e.EmpCode, e.EmployeeName, IFNULL(d.DepartmentName,'') Department,
                                  DATE_FORMAT(p.PunchTime,'%d-%b-%Y') PunchDate, DATE_FORMAT(p.PunchTime,'%h:%i %p') PunchTimeText, DATE_FORMAT(p.PunchTime,'%a') DayName,
                                  IFNULL(p.PunchType,'') PunchType, p.Source, IFNULL(p.DeviceId,'') DeviceId, IFNULL(p.Reason,'') Reason,
                                  IFNULL(u.UserName,'') CreatedByName, DATE_FORMAT(p.CreatedOn,'%d-%b-%Y %h:%i %p') CreatedOnText, p.PunchTime
                           from attendancelog p
                           join employeemaster e on e.EmployeeId=p.EmployeeId and e.CompanyId=p.CompanyId
                           left join departmentmaster d on d.DepartmentId=e.DepartmentId
                           left join usermaster u on u.UserId=p.CreatedBy
                           where p.CompanyId=@CID and p.IsActive=1";
            DataTable Dt = new DataTable();
            long total;
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                if (DbDate(fromDate) is DateTime f) { sql += " and p.PunchTime >= @From"; cmd.Parameters.AddWithValue("@From", f.Date); }
                if (DbDate(toDate) is DateTime t) { sql += " and p.PunchTime < @To"; cmd.Parameters.AddWithValue("@To", t.Date.AddDays(1)); }
                if (employeeId > 0) { sql += " and p.EmployeeId=@Emp"; cmd.Parameters.AddWithValue("@Emp", employeeId); }
                if (departmentId > 0) { sql += " and e.DepartmentId=@Dept"; cmd.Parameters.AddWithValue("@Dept", departmentId); }
                if (AttCodes.Sources.Contains(source)) { sql += " and p.Source=@Src"; cmd.Parameters.AddWithValue("@Src", source); }
                total = PrepareGrid(cmd, sql, new[] { "e.EmpCode", "e.EmployeeName", "p.Reason", "p.DeviceId" }, "p.PunchTime desc",
                                    new Dictionary<string, string> { { "PunchDate", "p.PunchTime" }, { "PunchTime", "time(p.PunchTime)" }, { "CreatedOn", "p.CreatedOn" } });
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd)) da.Fill(Dt);
            }
            List<PunchRow> list = new List<PunchRow>();
            foreach (DataRow r in Dt.Rows)
                list.Add(new PunchRow
                {
                    PunchId = ToLong(r["PunchId"]), EmployeeId = ToInt(r["EmployeeId"]), EmpCode = r["EmpCode"].ToString()!, EmployeeName = r["EmployeeName"].ToString()!,
                    Department = r["Department"].ToString()!, PunchDate = r["PunchDate"].ToString()!, PunchTime = r["PunchTimeText"].ToString()!, DayName = r["DayName"].ToString()!,
                    PunchType = r["PunchType"].ToString()!, Source = r["Source"].ToString()!, DeviceId = r["DeviceId"].ToString()!, Reason = r["Reason"].ToString()!,
                    CreatedByName = r["CreatedByName"].ToString()!, CreatedOn = r["CreatedOnText"].ToString()!
                });
            return GridJson(total, list);
        }

        /// <summary>Manual, imported and mobile-app punches can be removed; device punches cannot.</summary>
        [HttpPost]
        public IActionResult PunchDelete(long id)
        {
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("update attendancelog set IsActive=0 where PunchId=@Id and CompanyId=@CID and Source in ('Manual','Import','Mobile') and IsActive=1", con))
            {
                cmd.Parameters.AddWithValue("@Id", id);
                cmd.Parameters.AddWithValue("@CID", CID);
                return cmd.ExecuteNonQuery() > 0 ? JsonOk("Punch deleted.") : JsonFail("Only manual, imported or mobile-app punches can be deleted.");
            }
        }

        #endregion

        #region Manual punch

        [HttpPost]
        public IActionResult ManualPunchSave(int employeeId, string? punchDate, string? inTime, string? outTime, string? reason)
        {
            if (employeeId <= 0) return JsonFail("Select the employee.");
            if (DbDate(punchDate) is not DateTime date) return JsonFail("Enter the date.");
            date = date.Date;
            if (string.IsNullOrWhiteSpace(inTime) && string.IsNullOrWhiteSpace(outTime)) return JsonFail("Enter the In time, the Out time or both.");
            if (string.IsNullOrWhiteSpace(reason)) return JsonFail("Enter the reason for the manual punch.");
            if (reason.Trim().Length > 300) return JsonFail("Reason can be at most 300 characters.");

            static DateTime? At(DateTime d, string? hhmm) =>
                TimeSpan.TryParseExact((hhmm ?? "").Trim(), new[] { @"hh\:mm", @"h\:mm", @"hh\:mm\:ss" }, Inv, out TimeSpan t) ? d.Add(t) : null;
            DateTime? inT = null, outT = null;
            if (!string.IsNullOrWhiteSpace(inTime) && (inT = At(date, inTime)) == null) return JsonFail("In time is not valid.");
            if (!string.IsNullOrWhiteSpace(outTime) && (outT = At(date, outTime)) == null) return JsonFail("Out time is not valid.");

            using (MySqlConnection con = OpenCon())
            {
                AttEmployee? e = LoadEmployees(con, CID, date, date, employeeId, 0).FirstOrDefault();
                if (e == null) return JsonFail("Employee not found, or not on the rolls on this date.");
                bool night = e.ShiftEnd <= e.ShiftStart;
                if (inT != null && outT != null && outT <= inT)
                {
                    if (!night) return JsonFail("Out time must be after In time.");
                    outT = outT.Value.AddDays(1);                                     // overnight shift: out is next morning
                }
                else if (inT == null && outT != null && night && outT.Value.TimeOfDay < e.ShiftStart) outT = outT.Value.AddDays(1);
                DateTime limit = DateTime.Now.AddMinutes(5);
                if (inT > limit || outT > limit) return JsonFail("A punch cannot be in the future.");

                foreach ((DateTime? t, string type) in new[] { (inT, "In"), (outT, "Out") })
                {
                    if (t == null) continue;
                    using (MySqlCommand cmd = new MySqlCommand(@"select count(*) from attendancelog where CompanyId=@CID and EmployeeId=@Emp and IsActive=1
                                                                and PunchTime >= @T and PunchTime < @T + interval 1 minute", con))
                    {
                        cmd.Parameters.AddWithValue("@CID", CID);
                        cmd.Parameters.AddWithValue("@Emp", employeeId);
                        cmd.Parameters.AddWithValue("@T", new DateTime(t.Value.Year, t.Value.Month, t.Value.Day, t.Value.Hour, t.Value.Minute, 0));
                        if (ToInt(cmd.ExecuteScalar()) > 0) return JsonFail("A punch already exists at " + t.Value.ToString("dd-MMM hh:mm tt", Inv) + ".");
                    }
                }
                int n = 0;
                foreach ((DateTime? t, string type) in new[] { (inT, "In"), (outT, "Out") })
                {
                    if (t == null) continue;
                    using (MySqlCommand cmd = new MySqlCommand(@"insert into attendancelog (CompanyId, EmployeeId, PunchTime, PunchType, Source, Reason, CreatedBy)
                                                                values (@CID, @Emp, @T, @Type, 'Manual', @Reason, @UID)", con))
                    {
                        cmd.Parameters.AddWithValue("@CID", CID);
                        cmd.Parameters.AddWithValue("@Emp", employeeId);
                        cmd.Parameters.AddWithValue("@T", t.Value);
                        cmd.Parameters.AddWithValue("@Type", type);
                        cmd.Parameters.AddWithValue("@Reason", reason.Trim());
                        cmd.Parameters.AddWithValue("@UID", UID);
                        n += cmd.ExecuteNonQuery();
                    }
                }
                return JsonOk(n == 2 ? "In and Out punches added." : "Punch added.");
            }
        }

        /// <summary>The punches already recorded for an employee-day (shown on the manual punch page).</summary>
        public IActionResult DayPunches(int employeeId, string? date)
        {
            if (DbDate(date) is not DateTime d) return Json(new { success = false });
            (List<AttEmployee> emps, List<AttDay> days, _) = Compute(d.Date, d.Date, employeeId, 0);
            AttDay? a = days.FirstOrDefault();
            return a == null ? Json(new { success = false }) : Json(new { success = true, data = a, shift = emps[0].ShiftText });
        }

        #endregion

        #region Day-wise reports (Miss Punch / In-Out)

        private IActionResult DayRows(string? fromDate, string? toDate, int employeeId, int departmentId, Func<AttDay, bool> keep)
        {
            if (Range(fromDate, toDate) is not (DateTime from, DateTime to)) return JsonFail("To date must be on or after From date.");
            if ((to - from).TotalDays >= MaxDays) return JsonFail("Choose a range of at most " + MaxDays + " days.");
            List<AttDay> days = Compute(from, to, employeeId, departmentId).days.Where(keep).ToList();
            return Json(new { success = true, data = days });
        }

        public IActionResult MissPunchData(string? fromDate, string? toDate, int employeeId = 0, int departmentId = 0) =>
            DayRows(fromDate, toDate, employeeId, departmentId, a => a.Status == AttCodes.MissPunch);

        /// <summary>status: all / present / absent / late / early / ot / mp</summary>
        public IActionResult InOutData(string? fromDate, string? toDate, int employeeId = 0, int departmentId = 0, string? status = null) =>
            DayRows(fromDate, toDate, employeeId, departmentId, a => KeepInOut(a, status));

        private static bool KeepInOut(AttDay a, string? status)
        {
            if (a.Status is AttCodes.NotApplicable or AttCodes.Future) return false;
            return status switch
            {
                "present" => a.Status is AttCodes.Present or AttCodes.HalfDay or AttCodes.WeeklyOffPresent or AttCodes.In,
                "absent" => a.Status == AttCodes.Absent,
                "late" => a.LateMinutes > 0,
                "early" => a.EarlyMinutes > 0,
                "ot" => a.OtMinutes > 0,
                "mp" => a.Status == AttCodes.MissPunch,
                "punched" => a.Punches > 0,
                _ => true
            };
        }

        public IActionResult InOutCsv(string? fromDate, string? toDate, int employeeId = 0, int departmentId = 0, string? status = null)
        {
            if (Range(fromDate, toDate) is not (DateTime from, DateTime to) || (to - from).TotalDays >= MaxDays) return BadRequest("Invalid date range.");
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Date,Emp Code,Employee,Department,Shift,Status,In,Out,Work Hrs,Late (h:mm),Early (h:mm),OT (h:mm),Punches,All Punches,Holiday");
            foreach (AttDay a in Compute(from, to, employeeId, departmentId).days.Where(a => KeepInOut(a, status)))
                sb.AppendLine(string.Join(",", new[] { Csv(a.DateText), Csv(a.EmpCode), Csv(a.EmployeeName), Csv(a.Department), Csv(a.Shift), Csv(a.Status), Csv(a.InTime), Csv(a.OutTime),
                    Csv(Hm(a.WorkMinutes)), Csv(Hm(a.LateMinutes)), Csv(Hm(a.EarlyMinutes)), Csv(Hm(a.OtMinutes)), Csv(a.Punches.ToString(Inv)), Csv(a.PunchList), Csv(a.Holiday) }));
            return CsvFile(sb, "InOutReport");
        }

        #endregion

        #region Monthly register (Absent Present Report)

        public static readonly string[] TotalKeys = { "P", "AB", "WO", "WOP", "PH", "HD", "MP", "OT", "Late", "PresentDays" };

        /// <summary>Day counts per status code for one employee (IN = still on duty counts as P). Used by HR and the employee API.</summary>
        internal static Dictionary<string, decimal> Totals(IEnumerable<AttDay> days)
        {
            Dictionary<string, decimal> t = TotalKeys.ToDictionary(k => k, _ => 0m);
            foreach (AttDay a in days)
            {
                string code = a.Status == AttCodes.In ? AttCodes.Present : a.Status;
                if (t.ContainsKey(code)) t[code]++;
                if (a.OtMinutes > 0) t["OT"]++;
                if (a.LateMinutes > 0) t["Late"]++;
            }
            t["PresentDays"] = t["P"] + t["WOP"] + t["HD"] / 2m;
            return t;
        }

        private (List<object> days, List<AttMonthRow> rows, Dictionary<string, decimal> totals)? Month(string? month, int employeeId, int departmentId)
        {
            if (!DateTime.TryParseExact((month ?? "") + "-01", "yyyy-MM-dd", Inv, DateTimeStyles.None, out DateTime from))
                from = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            DateTime to = from.AddMonths(1).AddDays(-1);
            var (emps, all, holidays) = Compute(from, to, employeeId, departmentId);

            List<object> days = new List<object>();
            for (DateTime d = from; d <= to; d = d.AddDays(1))
            {
                DayOfWeek dow = d.DayOfWeek;
                // Shade the column when it is a weekly off for every employee shown (Sunday when nobody is listed)
                bool off = emps.Count == 0 ? dow == DayOfWeek.Sunday : emps.All(e => e.WeeklyOff.Contains(dow));
                days.Add(new { Day = d.Day, Dow = d.ToString("ddd", Inv).Substring(0, 2), IsWeeklyOff = off, Holiday = holidays.TryGetValue(d, out string? h) ? h : "" });
            }

            Dictionary<string, decimal> grand = TotalKeys.ToDictionary(k => k, _ => 0m);
            List<AttMonthRow> rows = new List<AttMonthRow>();
            foreach (AttEmployee e in emps)
            {
                AttMonthRow row = new AttMonthRow { EmployeeId = e.EmployeeId, EmpCode = e.EmpCode, EmployeeName = e.EmployeeName, Department = e.Department };
                Dictionary<string, decimal> t;
                foreach (AttDay a in all.Where(x => x.EmployeeId == e.EmployeeId))
                {
                    string code = a.Status == AttCodes.In ? AttCodes.Present : a.Status;
                    row.Codes.Add(code);
                    row.Tips.Add(a.DateText + (a.Holiday != "" ? " · " + a.Holiday : "") + (a.InTime != "" || a.OutTime != "" ? " · " + (a.InTime == "" ? "—" : a.InTime) + " → " + (a.OutTime == "" ? "—" : a.OutTime) : "")
                                 + (a.WorkMinutes > 0 ? " · " + Hm(a.WorkMinutes) + " h" : "") + (a.LateMinutes > 0 ? " · late " + Hm(a.LateMinutes) : "") + (a.OtMinutes > 0 ? " · OT " + Hm(a.OtMinutes) : ""));
                }
                row.Totals = t = Totals(all.Where(x => x.EmployeeId == e.EmployeeId));
                foreach (string k in TotalKeys) grand[k] += t[k];
                rows.Add(row);
            }
            return (days, rows, grand);
        }

        public IActionResult MonthlyData(string? month, int employeeId = 0, int departmentId = 0)
        {
            var m = Month(month, employeeId, departmentId)!.Value;
            return Json(new { success = true, days = m.days, rows = m.rows, totals = m.totals });
        }

        public IActionResult MonthlyCsv(string? month, int employeeId = 0, int departmentId = 0)
        {
            var m = Month(month, employeeId, departmentId)!.Value;
            StringBuilder sb = new StringBuilder();
            int n = m.days.Count;
            sb.AppendLine("Emp Code,Employee,Department," + string.Join(",", Enumerable.Range(1, n)) + ",P,AB,WO,WOP,PH,HD,MP,OT days,Late days,Present days");
            foreach (AttMonthRow r in m.rows)
                sb.AppendLine(string.Join(",", new[] { Csv(r.EmpCode), Csv(r.EmployeeName), Csv(r.Department) }.Concat(r.Codes.Select(Csv))
                    .Concat(TotalKeys.Select(k => r.Totals[k].ToString("0.#", Inv)))));
            return CsvFile(sb, "AbsentPresent_" + (month ?? ""));
        }

        #endregion

        #region Import punches (CSV from a biometric device / Excel)

        [HttpPost]
        [RequestSizeLimit(5 * 1024 * 1024)]
        public IActionResult ImportSave(IFormFile? file)
        {
            if (file == null || file.Length == 0) return JsonFail("Choose a CSV file.");
            if (!file.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) && !file.FileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                return JsonFail("Upload a .csv file (in Excel: File → Save As → CSV).");

            List<string> lines = new List<string>();
            using (StreamReader sr = new StreamReader(file.OpenReadStream()))
                while (sr.ReadLine() is string l) if (!string.IsNullOrWhiteSpace(l)) lines.Add(l);
            if (lines.Count > 50000) return JsonFail("At most 50,000 rows per file.");

            string[] fmts = { "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "dd-MM-yyyy HH:mm:ss", "dd-MM-yyyy HH:mm", "dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy HH:mm",
                              "dd-MMM-yyyy HH:mm", "dd-MMM-yyyy hh:mm tt", "dd/MM/yyyy hh:mm tt", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm" };
            int inserted = 0, duplicates = 0;
            List<string> errors = new List<string>();
            using (MySqlConnection con = OpenCon())
            {
                Dictionary<string, int> codes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                using (MySqlCommand cmd = new MySqlCommand("select EmpCode, EmployeeId from employeemaster where CompanyId=@CID and IsActive=1", con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    using (MySqlDataReader rd = cmd.ExecuteReader()) while (rd.Read()) codes[rd.GetString(0).Trim()] = rd.GetInt32(1);
                }
                DateTime limit = DateTime.Now.AddMinutes(5);
                for (int i = 0; i < lines.Count; i++)
                {
                    string[] c = lines[i].Split(new[] { ',', ';', '\t' }).Select(x => x.Trim().Trim('"').Trim()).ToArray();
                    if (c.Length < 2) { errors.Add($"Row {i + 1}: expected EmpCode, DateTime"); continue; }
                    string when = c.Length >= 3 && c[2] != "" && !c[1].Contains(' ') ? c[1] + " " + c[2] : c[1];
                    if (!DateTime.TryParseExact(when, fmts, Inv, DateTimeStyles.None, out DateTime t))
                    {
                        if (i == 0) continue;                                      // header row
                        errors.Add($"Row {i + 1}: date/time '{when}' not understood"); continue;
                    }
                    if (!codes.TryGetValue(c[0], out int emp)) { errors.Add($"Row {i + 1}: employee code '{c[0]}' not found"); continue; }
                    if (t > limit) { errors.Add($"Row {i + 1}: punch is in the future"); continue; }
                    string device = c.Length >= 4 ? c[3] : (c.Length == 3 && c[1].Contains(' ') ? c[2] : "");
                    using (MySqlCommand cmd = new MySqlCommand(@"insert into attendancelog (CompanyId, EmployeeId, PunchTime, Source, DeviceId, CreatedBy)
                                                                select @CID, @Emp, @T, 'Import', @Dev, @UID from dual
                                                                where not exists (select 1 from attendancelog where CompanyId=@CID and EmployeeId=@Emp and IsActive=1
                                                                                  and PunchTime >= @T0 and PunchTime < @T0 + interval 1 minute)", con))
                    {
                        cmd.Parameters.AddWithValue("@CID", CID);
                        cmd.Parameters.AddWithValue("@Emp", emp);
                        cmd.Parameters.AddWithValue("@T", t);
                        cmd.Parameters.AddWithValue("@T0", new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0));
                        cmd.Parameters.AddWithValue("@Dev", DbStr(device.Length > 30 ? device[..30] : device));
                        cmd.Parameters.AddWithValue("@UID", UID);
                        if (cmd.ExecuteNonQuery() > 0) inserted++; else duplicates++;
                    }
                }
            }
            return Json(new { success = inserted > 0 || errors.Count == 0, message = $"{inserted} punch(es) imported, {duplicates} already existed, {errors.Count} row(s) with errors.",
                              inserted, duplicates, errors = errors.Take(50) });
        }

        #endregion
    }
}
