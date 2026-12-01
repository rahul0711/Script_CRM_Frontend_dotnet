using System.Data;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using ScriptCRMApp.Models;

namespace ScriptCRMApp.Controllers
{
    /// <summary>HR Masters: Department, Designation, Unit, Shift</summary>
    public class HrController : BaseController
    {
        public IActionResult Department() => View();
        public IActionResult Designation() => View();
        public IActionResult Unit() => View();
        public IActionResult Shift() => View();

        #region Entry pages (add / edit)

        private IActionResult EntryPage(long id, string listAction, string sql)
        {
            ViewBag.Id = id;
            if (id > 0)
            {
                ViewBag.Data = GetRow(sql, ("@Id", id), ("@CID", CID));
                if (ViewBag.Data == null) return RedirectToAction(listAction);
            }
            return View();
        }

        public IActionResult DepartmentEntry(long id = 0) => EntryPage(id, "Department",
            "select DepartmentId, DepartmentName, Description from departmentmaster where DepartmentId=@Id and CompanyId=@CID and IsActive=1");

        public IActionResult DesignationEntry(long id = 0) => EntryPage(id, "Designation",
            "select DesignationId, DesignationName, Description from designationmaster where DesignationId=@Id and CompanyId=@CID and IsActive=1");

        public IActionResult UnitEntry(long id = 0) => EntryPage(id, "Unit",
            "select UnitId, UnitName, UnitCode, Address, City, ContactNo from unitmaster where UnitId=@Id and CompanyId=@CID and IsActive=1");

        public IActionResult ShiftEntry(long id = 0) => EntryPage(id, "Shift",
            @"select ShiftId, ShiftName, TIME_FORMAT(StartTime,'%H:%i') StartTime, TIME_FORMAT(EndTime,'%H:%i') EndTime,
                     GraceMinutes, HalfDayHours, FullDayHours, IFNULL(WeeklyOff,'') WeeklyOff
              from shiftmaster where ShiftId=@Id and CompanyId=@CID and IsActive=1");

        #endregion

        #region Shared

        /// <summary>Soft delete, refused while active employees still reference the record.</summary>
        private IActionResult SafeDelete(string table, string key, long id, string what)
        {
            using (MySqlConnection con = OpenCon())
            {
                using (MySqlCommand cmd = new MySqlCommand($"select count(*) from employeemaster where CompanyId=@CID and IsActive=1 and {key}=@Id", con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@Id", id);
                    int used = ToInt(cmd.ExecuteScalar());
                    if (used > 0) return JsonFail($"Cannot delete: {used} employee(s) are assigned to this {what}. Move them first.");
                }
                using (MySqlCommand cmd = new MySqlCommand($"update {table} set IsActive=0 where {key}=@Id and CompanyId=@CID", con))
                {
                    cmd.Parameters.AddWithValue("@Id", id);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.ExecuteNonQuery();
                }
            }
            return JsonOk("Record deleted.");
        }

        private bool Exists(MySqlConnection con, string table, string key, string nameCol, string name, long id)
        {
            using (MySqlCommand cmd = new MySqlCommand($"select count(*) from {table} where CompanyId=@CID and IsActive=1 and {nameCol}=@Name and {key}<>@Id", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.Parameters.AddWithValue("@Name", name.Trim());
                cmd.Parameters.AddWithValue("@Id", id);
                return ToInt(cmd.ExecuteScalar()) > 0;
            }
        }

        private DataTable FillGrid(string sql, string[] searchCols, string defaultOrder, out long total)
        {
            DataTable Dt = new DataTable();
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                total = PrepareGrid(cmd, sql, searchCols, defaultOrder);
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd))
                {
                    da.Fill(Dt);
                }
            }
            return Dt;
        }

        private const string EmpCount = "(select count(*) from employeemaster e where e.{0}=x.{0} and e.IsActive=1) EmployeeCount";

        #endregion

        #region Department

        public IActionResult DepartmentGetData()
        {
            string sql = @"select x.DepartmentId, x.DepartmentName, IFNULL(x.Description,'') Description, " + string.Format(EmpCount, "DepartmentId") + @"
                           from departmentmaster x where x.CompanyId=@CID and x.IsActive=1";
            DataTable Dt = FillGrid(sql, new[] { "x.DepartmentName", "x.Description" }, "x.DepartmentName", out long total);
            List<DepartmentRow> list = new List<DepartmentRow>();
            for (int i = 0; i < Dt.Rows.Count; i++)
            {
                DepartmentRow r = new DepartmentRow();
                r.DepartmentId = ToInt(Dt.Rows[i]["DepartmentId"]);
                r.DepartmentName = Dt.Rows[i]["DepartmentName"].ToString()!;
                r.Description = Dt.Rows[i]["Description"].ToString()!;
                r.EmployeeCount = ToLong(Dt.Rows[i]["EmployeeCount"]);
                list.Add(r);
            }
            return GridJson(total, list);
        }

        [HttpPost]
        public IActionResult DepartmentSave(DepartmentRow m)
        {
            if (string.IsNullOrWhiteSpace(m.DepartmentName)) return JsonFail("Enter department name.");
            using (MySqlConnection con = OpenCon())
            {
                if (m.DepartmentId > 0 && !Owns(con, "departmentmaster", "DepartmentId", m.DepartmentId)) return JsonFail("Record not found.");
                if (Exists(con, "departmentmaster", "DepartmentId", "DepartmentName", m.DepartmentName, m.DepartmentId)) return JsonFail("Department already exists.");
                string sql = m.DepartmentId == 0
                    ? "insert into departmentmaster (CompanyId, DepartmentName, Description) values (@CID, @Name, @Desc)"
                    : "update departmentmaster set DepartmentName=@Name, Description=@Desc where DepartmentId=@Id and CompanyId=@CID";
                using (MySqlCommand cmd = new MySqlCommand(sql, con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@Id", m.DepartmentId);
                    cmd.Parameters.AddWithValue("@Name", m.DepartmentName.Trim());
                    cmd.Parameters.AddWithValue("@Desc", DbStr(m.Description));
                    cmd.ExecuteNonQuery();
                }
            }
            return JsonOk("Department saved.");
        }

        [HttpPost] public IActionResult DepartmentDelete(long id) => SafeDelete("departmentmaster", "DepartmentId", id, "department");

        #endregion

        #region Designation

        public IActionResult DesignationGetData()
        {
            string sql = @"select x.DesignationId, x.DesignationName, IFNULL(x.Description,'') Description, " + string.Format(EmpCount, "DesignationId") + @"
                           from designationmaster x where x.CompanyId=@CID and x.IsActive=1";
            DataTable Dt = FillGrid(sql, new[] { "x.DesignationName", "x.Description" }, "x.DesignationName", out long total);
            List<DesignationRow> list = new List<DesignationRow>();
            for (int i = 0; i < Dt.Rows.Count; i++)
            {
                DesignationRow r = new DesignationRow();
                r.DesignationId = ToInt(Dt.Rows[i]["DesignationId"]);
                r.DesignationName = Dt.Rows[i]["DesignationName"].ToString()!;
                r.Description = Dt.Rows[i]["Description"].ToString()!;
                r.EmployeeCount = ToLong(Dt.Rows[i]["EmployeeCount"]);
                list.Add(r);
            }
            return GridJson(total, list);
        }

        [HttpPost]
        public IActionResult DesignationSave(DesignationRow m)
        {
            if (string.IsNullOrWhiteSpace(m.DesignationName)) return JsonFail("Enter designation name.");
            using (MySqlConnection con = OpenCon())
            {
                if (m.DesignationId > 0 && !Owns(con, "designationmaster", "DesignationId", m.DesignationId)) return JsonFail("Record not found.");
                if (Exists(con, "designationmaster", "DesignationId", "DesignationName", m.DesignationName, m.DesignationId)) return JsonFail("Designation already exists.");
                string sql = m.DesignationId == 0
                    ? "insert into designationmaster (CompanyId, DesignationName, Description) values (@CID, @Name, @Desc)"
                    : "update designationmaster set DesignationName=@Name, Description=@Desc where DesignationId=@Id and CompanyId=@CID";
                using (MySqlCommand cmd = new MySqlCommand(sql, con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@Id", m.DesignationId);
                    cmd.Parameters.AddWithValue("@Name", m.DesignationName.Trim());
                    cmd.Parameters.AddWithValue("@Desc", DbStr(m.Description));
                    cmd.ExecuteNonQuery();
                }
            }
            return JsonOk("Designation saved.");
        }

        [HttpPost] public IActionResult DesignationDelete(long id) => SafeDelete("designationmaster", "DesignationId", id, "designation");

        #endregion

        #region Unit

        public IActionResult UnitGetData()
        {
            string sql = @"select x.UnitId, x.UnitName, IFNULL(x.UnitCode,'') UnitCode, IFNULL(x.Address,'') Address, IFNULL(x.City,'') City,
                                  IFNULL(x.ContactNo,'') ContactNo, " + string.Format(EmpCount, "UnitId") + @"
                           from unitmaster x where x.CompanyId=@CID and x.IsActive=1";
            DataTable Dt = FillGrid(sql, new[] { "x.UnitName", "x.UnitCode", "x.City" }, "x.UnitName", out long total);
            List<UnitRow> list = new List<UnitRow>();
            for (int i = 0; i < Dt.Rows.Count; i++)
            {
                UnitRow r = new UnitRow();
                r.UnitId = ToInt(Dt.Rows[i]["UnitId"]);
                r.UnitName = Dt.Rows[i]["UnitName"].ToString()!;
                r.UnitCode = Dt.Rows[i]["UnitCode"].ToString()!;
                r.Address = Dt.Rows[i]["Address"].ToString()!;
                r.City = Dt.Rows[i]["City"].ToString()!;
                r.ContactNo = Dt.Rows[i]["ContactNo"].ToString()!;
                r.EmployeeCount = ToLong(Dt.Rows[i]["EmployeeCount"]);
                list.Add(r);
            }
            return GridJson(total, list);
        }

        [HttpPost]
        public IActionResult UnitSave(UnitRow m)
        {
            if (string.IsNullOrWhiteSpace(m.UnitName)) return JsonFail("Enter unit name.");
            using (MySqlConnection con = OpenCon())
            {
                if (m.UnitId > 0 && !Owns(con, "unitmaster", "UnitId", m.UnitId)) return JsonFail("Record not found.");
                if (Exists(con, "unitmaster", "UnitId", "UnitName", m.UnitName, m.UnitId)) return JsonFail("Unit already exists.");
                if (!string.IsNullOrWhiteSpace(m.UnitCode) && Exists(con, "unitmaster", "UnitId", "UnitCode", m.UnitCode, m.UnitId)) return JsonFail("Unit code already used.");
                string sql = m.UnitId == 0
                    ? "insert into unitmaster (CompanyId, UnitName, UnitCode, Address, City, ContactNo) values (@CID, @Name, @Code, @Address, @City, @Contact)"
                    : "update unitmaster set UnitName=@Name, UnitCode=@Code, Address=@Address, City=@City, ContactNo=@Contact where UnitId=@Id and CompanyId=@CID";
                using (MySqlCommand cmd = new MySqlCommand(sql, con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@Id", m.UnitId);
                    cmd.Parameters.AddWithValue("@Name", m.UnitName.Trim());
                    cmd.Parameters.AddWithValue("@Code", DbStr(m.UnitCode?.ToUpperInvariant()));
                    cmd.Parameters.AddWithValue("@Address", DbStr(m.Address));
                    cmd.Parameters.AddWithValue("@City", DbStr(m.City));
                    cmd.Parameters.AddWithValue("@Contact", DbStr(m.ContactNo));
                    cmd.ExecuteNonQuery();
                }
            }
            return JsonOk("Unit saved.");
        }

        [HttpPost] public IActionResult UnitDelete(long id) => SafeDelete("unitmaster", "UnitId", id, "unit");

        #endregion

        #region Shift

        public IActionResult ShiftGetData()
        {
            string sql = @"select x.ShiftId, x.ShiftName, TIME_FORMAT(x.StartTime,'%H:%i') StartTime, TIME_FORMAT(x.EndTime,'%H:%i') EndTime,
                                  x.GraceMinutes, x.HalfDayHours, x.FullDayHours, IFNULL(x.WeeklyOff,'') WeeklyOff,
                                  " + string.Format(EmpCount, "ShiftId") + @"
                           from shiftmaster x where x.CompanyId=@CID and x.IsActive=1";
            DataTable Dt = FillGrid(sql, new[] { "x.ShiftName" }, "x.StartTime", out long total);
            List<ShiftRow> list = new List<ShiftRow>();
            for (int i = 0; i < Dt.Rows.Count; i++)
            {
                ShiftRow r = new ShiftRow();
                r.ShiftId = ToInt(Dt.Rows[i]["ShiftId"]);
                r.ShiftName = Dt.Rows[i]["ShiftName"].ToString()!;
                r.StartTime = Dt.Rows[i]["StartTime"].ToString()!;
                r.EndTime = Dt.Rows[i]["EndTime"].ToString()!;
                r.GraceMinutes = ToInt(Dt.Rows[i]["GraceMinutes"]);
                r.HalfDayHours = ToDec(Dt.Rows[i]["HalfDayHours"]);
                r.FullDayHours = ToDec(Dt.Rows[i]["FullDayHours"]);
                r.WeeklyOff = Dt.Rows[i]["WeeklyOff"].ToString()!;
                r.EmployeeCount = ToLong(Dt.Rows[i]["EmployeeCount"]);
                if (TimeSpan.TryParse(r.StartTime, out TimeSpan s) && TimeSpan.TryParse(r.EndTime, out TimeSpan e))
                {
                    r.IsOvernight = e <= s;
                    TimeSpan d = r.IsOvernight ? e.Add(TimeSpan.FromHours(24)) - s : e - s;
                    r.Duration = $"{(int)d.TotalHours}h {d.Minutes:00}m";
                }
                list.Add(r);
            }
            return GridJson(total, list);
        }

        [HttpPost]
        public IActionResult ShiftSave(ShiftRow m)
        {
            if (string.IsNullOrWhiteSpace(m.ShiftName)) return JsonFail("Enter shift name.");
            if (!TimeSpan.TryParse(m.StartTime, out TimeSpan start) || !TimeSpan.TryParse(m.EndTime, out TimeSpan end)) return JsonFail("Enter valid start and end time.");
            if (start == end) return JsonFail("Start and end time cannot be the same.");
            if (m.GraceMinutes < 0 || m.GraceMinutes > 240) return JsonFail("Grace minutes must be between 0 and 240.");
            if (m.FullDayHours <= 0 || m.FullDayHours > 24) return JsonFail("Full-day hours must be between 0 and 24.");
            if (m.HalfDayHours <= 0 || m.HalfDayHours >= m.FullDayHours) return JsonFail("Half-day hours must be more than 0 and less than full-day hours.");

            string[] picked = (m.WeeklyOff ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string weeklyOff = string.Join(",", HrLists.WeekDays.Where(d => picked.Contains(d)));
            if (weeklyOff.Split(',', StringSplitOptions.RemoveEmptyEntries).Length == 7) return JsonFail("All seven days cannot be weekly off.");

            using (MySqlConnection con = OpenCon())
            {
                if (m.ShiftId > 0 && !Owns(con, "shiftmaster", "ShiftId", m.ShiftId)) return JsonFail("Record not found.");
                if (Exists(con, "shiftmaster", "ShiftId", "ShiftName", m.ShiftName, m.ShiftId)) return JsonFail("Shift already exists.");
                string sql = m.ShiftId == 0
                    ? @"insert into shiftmaster (CompanyId, ShiftName, StartTime, EndTime, GraceMinutes, HalfDayHours, FullDayHours, WeeklyOff)
                        values (@CID, @Name, @Start, @End, @Grace, @Half, @Full, @Off)"
                    : @"update shiftmaster set ShiftName=@Name, StartTime=@Start, EndTime=@End, GraceMinutes=@Grace, HalfDayHours=@Half,
                               FullDayHours=@Full, WeeklyOff=@Off where ShiftId=@Id and CompanyId=@CID";
                using (MySqlCommand cmd = new MySqlCommand(sql, con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@Id", m.ShiftId);
                    cmd.Parameters.AddWithValue("@Name", m.ShiftName.Trim());
                    cmd.Parameters.AddWithValue("@Start", start.ToString(@"hh\:mm"));
                    cmd.Parameters.AddWithValue("@End", end.ToString(@"hh\:mm"));
                    cmd.Parameters.AddWithValue("@Grace", m.GraceMinutes);
                    cmd.Parameters.AddWithValue("@Half", m.HalfDayHours);
                    cmd.Parameters.AddWithValue("@Full", m.FullDayHours);
                    cmd.Parameters.AddWithValue("@Off", DbStr(weeklyOff));
                    cmd.ExecuteNonQuery();
                }
            }
            return JsonOk("Shift saved.");
        }

        [HttpPost] public IActionResult ShiftDelete(long id) => SafeDelete("shiftmaster", "ShiftId", id, "shift");

        #endregion

        #region Holiday (public holidays → PH in attendance)

        public IActionResult Holiday() => View();

        public IActionResult HolidayEntry(long id = 0) => EntryPage(id, "Holiday",
            "select HolidayId, DATE_FORMAT(HolidayDate,'%Y-%m-%d') HolidayDate, HolidayName from holidaymaster where HolidayId=@Id and CompanyId=@CID and IsActive=1");

        public IActionResult HolidayGetData(int year = 0)
        {
            string sql = @"select x.HolidayId, DATE_FORMAT(x.HolidayDate,'%d-%b-%Y') HolidayDateText, x.HolidayName, DATE_FORMAT(x.HolidayDate,'%W') DayName, x.HolidayDate
                           from holidaymaster x where x.CompanyId=@CID and x.IsActive=1";
            if (year > 0) sql += " and year(x.HolidayDate)=" + year;     // int, not user text
            DataTable Dt = FillGrid(sql, new[] { "x.HolidayName" }, "x.HolidayDate", out long total);
            List<HolidayRow> list = new List<HolidayRow>();
            foreach (DataRow r in Dt.Rows)
                list.Add(new HolidayRow { HolidayId = ToInt(r["HolidayId"]), HolidayDate = r["HolidayDateText"].ToString()!, HolidayName = r["HolidayName"].ToString()!, DayName = r["DayName"].ToString()! });
            return GridJson(total, list);
        }

        [HttpPost]
        public IActionResult HolidaySave(int holidayId, string? holidayDate, string? holidayName)
        {
            if (DbDate(holidayDate) is not DateTime d) return JsonFail("Enter the holiday date.");
            if (string.IsNullOrWhiteSpace(holidayName)) return JsonFail("Enter the holiday name.");
            using (MySqlConnection con = OpenCon())
            {
                if (holidayId > 0 && !Owns(con, "holidaymaster", "HolidayId", holidayId)) return JsonFail("Record not found.");
                using (MySqlCommand cmd = new MySqlCommand("select count(*) from holidaymaster where CompanyId=@CID and IsActive=1 and HolidayDate=@D and HolidayId<>@Id", con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@D", d.Date);
                    cmd.Parameters.AddWithValue("@Id", holidayId);
                    if (ToInt(cmd.ExecuteScalar()) > 0) return JsonFail("A holiday already exists on " + d.ToString("dd-MMM-yyyy") + ".");
                }
                string sql = holidayId == 0
                    ? "insert into holidaymaster (CompanyId, HolidayDate, HolidayName) values (@CID, @D, @Name)"
                    : "update holidaymaster set HolidayDate=@D, HolidayName=@Name where HolidayId=@Id and CompanyId=@CID";
                using (MySqlCommand cmd = new MySqlCommand(sql, con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@Id", holidayId);
                    cmd.Parameters.AddWithValue("@D", d.Date);
                    cmd.Parameters.AddWithValue("@Name", holidayName.Trim());
                    cmd.ExecuteNonQuery();
                }
            }
            return JsonOk("Holiday saved.");
        }

        [HttpPost]
        public IActionResult HolidayDelete(long id)
        {
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("update holidaymaster set IsActive=0 where HolidayId=@Id and CompanyId=@CID", con))
            {
                cmd.Parameters.AddWithValue("@Id", id);
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.ExecuteNonQuery();
            }
            return JsonOk("Holiday deleted.");
        }

        #endregion
    }
}
