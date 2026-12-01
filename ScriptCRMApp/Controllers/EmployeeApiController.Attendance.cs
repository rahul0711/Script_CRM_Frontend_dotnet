using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using MySql.Data.MySqlClient;
using ScriptCRMApp.Models;

namespace ScriptCRMApp.Controllers
{
    /// <summary>
    /// Employee self-attendance (same Bearer token as the task API):
    ///
    ///   GET  /api/employee/attendance/today              today's punches, status, shift and the next punch (In / Out)
    ///   POST /api/employee/attendance/punch              { "type": "In" | "Out" (optional), "remarks": "..." (optional) }
    ///   GET  /api/employee/attendance/month?month=yyyy-MM   day-wise register + totals (same calculation as HR's report)
    ///
    /// The punch time is always the SERVER time; the phone cannot send a time. Punches are stored in attendancelog with
    /// Source = 'Mobile' and are then counted exactly like device punches (P / AB / WO / WOP / PH / HD / MP).
    /// </summary>
    public partial class EmployeeApiController
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private const int MaxPunchesPerDay = 10;

        #region Today / punch

        [HttpGet("attendance/today")]
        public IActionResult AttendanceToday()
        {
            using (MySqlConnection con = OpenCon())
            {
                DateTime now = DateTime.Now;
                AttEmployee? e = RollEmployee(con, now);
                if (e == null) return Fail(StatusCodes.Status403Forbidden, "You are not on the attendance rolls today.");
                return Ok(new { success = true, data = TodayInfo(con, e, AttendanceController.AttendanceDate(e, now), now) });
            }
        }

        [HttpPost("attendance/punch")]
        public IActionResult Punch([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] PunchRequest? req)
        {
            string remarks = (req?.Remarks ?? "").Trim();
            if (remarks.Length > 300) return Fail(StatusCodes.Status400BadRequest, "Remarks can be at most 300 characters.");
            string? wanted = (req?.Type ?? "").Trim().ToLowerInvariant() switch
            {
                "" => null,
                "in" => "In",
                "out" => "Out",
                _ => "?"
            };
            if (wanted == "?") return Fail(StatusCodes.Status400BadRequest, "type must be In or Out (or leave it empty).");

            using (MySqlConnection con = OpenCon())
            {
                // One punch at a time per employee (double tap / two devices)
                string lockName = "crm_punch_" + EID;
                using (MySqlCommand cmd = new MySqlCommand("select GET_LOCK(@L, 5)", con))
                {
                    cmd.Parameters.AddWithValue("@L", lockName);
                    if (ToInt(cmd.ExecuteScalar()) != 1) return Fail(StatusCodes.Status409Conflict, "Another punch is being saved. Try again.");
                }
                try
                {
                    DateTime now = DateTime.Now;
                    now = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second);
                    AttEmployee? e = RollEmployee(con, now);
                    if (e == null) return Fail(StatusCodes.Status403Forbidden, "You are not on the attendance rolls today.");
                    DateTime date = AttendanceController.AttendanceDate(e, now);
                    if ((e.DateOfJoining is DateTime doj && date < doj.Date) || (e.DateOfLeaving is DateTime dol && date > dol.Date))
                        return Fail(StatusCodes.Status403Forbidden, "You are not on the attendance rolls today.");

                    List<(DateTime Time, string Source)> punches = DayPunchList(con, e, date);
                    if (punches.Count >= MaxPunchesPerDay) return Fail(StatusCodes.Status409Conflict, "Too many punches today. Contact HR.");
                    string next = punches.Count % 2 == 0 ? "In" : "Out";
                    if (wanted != null && wanted != next)
                        return Fail(StatusCodes.Status409Conflict, next == "Out"
                            ? "You are already punched in (" + punches[^1].Time.ToString("hh:mm tt", Inv) + "). Next punch is Out."
                            : punches.Count == 0 ? "You have not punched in today. Next punch is In." : "You are already punched out (" + punches[^1].Time.ToString("hh:mm tt", Inv) + "). Next punch is In.");
                    if (punches.Count > 0 && (now - punches[^1].Time).TotalSeconds < 60)
                        return Fail(StatusCodes.Status409Conflict, "You punched just now (" + punches[^1].Time.ToString("hh:mm tt", Inv) + "). Wait a minute.");

                    using (MySqlCommand cmd = new MySqlCommand(@"insert into attendancelog (CompanyId, EmployeeId, PunchTime, PunchType, Source, Reason, CreatedBy)
                                                                values (@CID, @Emp, @T, @Type, @Src, @Reason, NULL)", con))
                    {
                        cmd.Parameters.AddWithValue("@CID", CID);
                        cmd.Parameters.AddWithValue("@Emp", EID);
                        cmd.Parameters.AddWithValue("@T", now);
                        cmd.Parameters.AddWithValue("@Type", next);
                        cmd.Parameters.AddWithValue("@Src", AttCodes.MobileSource);
                        cmd.Parameters.AddWithValue("@Reason", DbStr(remarks));
                        cmd.ExecuteNonQuery();
                    }

                    var info = TodayInfo(con, e, date, now);
                    string msg = "Punched " + next + " at " + now.ToString("hh:mm tt", Inv) + ".";
                    if (info.holiday != "") msg += " Today is a holiday (" + info.holiday + ").";
                    else if (info.isWeeklyOff) msg += " Today is your weekly off – it will count as Worked on Off-day (WOP).";
                    return Ok(new { success = true, message = msg, type = next, time = now.ToString("yyyy-MM-ddTHH:mm:ss"), data = info });
                }
                finally
                {
                    using (MySqlCommand cmd = new MySqlCommand("select RELEASE_LOCK(@L)", con))
                    {
                        cmd.Parameters.AddWithValue("@L", lockName);
                        cmd.ExecuteScalar();
                    }
                }
            }
        }

        /// <summary>The logged-in employee with shift rules, if on the rolls around <paramref name="now"/>.</summary>
        private AttEmployee? RollEmployee(MySqlConnection con, DateTime now) =>
            AttendanceController.LoadEmployees(con, CID, now.Date.AddDays(-1), now.Date, EID, 0).FirstOrDefault();

        /// <summary>Active punches inside the attendance-day window of <paramref name="date"/>.</summary>
        private List<(DateTime Time, string Source)> DayPunchList(MySqlConnection con, AttEmployee e, DateTime date)
        {
            (DateTime start, DateTime end) = AttendanceController.DayWindow(e, date);
            List<(DateTime, string)> list = new List<(DateTime, string)>();
            using (MySqlCommand cmd = new MySqlCommand(@"select PunchTime, Source from attendancelog
                                                        where CompanyId=@CID and EmployeeId=@Emp and IsActive=1 and PunchTime >= @From and PunchTime < @To
                                                        order by PunchTime", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.Parameters.AddWithValue("@Emp", e.EmployeeId);
                cmd.Parameters.AddWithValue("@From", start);
                cmd.Parameters.AddWithValue("@To", end);
                using (MySqlDataReader rd = cmd.ExecuteReader())
                    while (rd.Read()) list.Add((rd.GetDateTime(0), rd.GetString(1)));
            }
            return list;
        }

        private TodayResult TodayInfo(MySqlConnection con, AttEmployee e, DateTime date, DateTime now)
        {
            List<(DateTime Time, string Source)> punches = DayPunchList(con, e, date);
            AttDay a = AttendanceController.Calc(e, date, punches, AttendanceController.LoadHolidays(con, CID, date, date), now);
            bool onRolls = a.Status != AttCodes.NotApplicable;
            return new TodayResult
            {
                date = date.ToString("yyyy-MM-dd"),
                dateText = a.DateText,
                isWeeklyOff = e.WeeklyOff.Contains(date.DayOfWeek),
                holiday = a.Holiday,
                status = a.Status,
                statusText = AttCodes.Text(a.Status),
                inTime = a.InTime,
                outTime = a.OutTime,
                workMinutes = a.WorkMinutes,
                lateMinutes = a.LateMinutes,
                punches = punches.Select((p, i) => new PunchItem
                {
                    time = p.Time.ToString("hh:mm tt", Inv),
                    at = p.Time.ToString("yyyy-MM-ddTHH:mm:ss"),
                    type = i % 2 == 0 ? "In" : "Out",
                    source = p.Source
                }).ToList(),
                nextPunch = punches.Count % 2 == 0 ? "In" : "Out",
                canPunch = onRolls && punches.Count < MaxPunchesPerDay,
                shift = ShiftInfo(e)
            };
        }

        private static object ShiftInfo(AttEmployee e) => new
        {
            name = e.ShiftName == "" ? "Default" : e.ShiftName,
            start = DateTime.Today.Add(e.ShiftStart).ToString("hh:mm tt", Inv),
            end = DateTime.Today.Add(e.ShiftEnd).ToString("hh:mm tt", Inv),
            graceMinutes = e.GraceMinutes,
            fullDayHours = e.FullDayHours,
            halfDayHours = e.HalfDayHours,
            weeklyOff = HrLists.WeekDays.Where(d => Enum.TryParse(d, out DayOfWeek w) && e.WeeklyOff.Contains(w)).ToList()
        };

        private class PunchItem
        {
            public string time { get; set; } = "";
            public string at { get; set; } = "";
            public string type { get; set; } = "";
            public string source { get; set; } = "";
        }

        private class TodayResult
        {
            public string date { get; set; } = "";
            public string dateText { get; set; } = "";
            public bool isWeeklyOff { get; set; }
            public string holiday { get; set; } = "";
            public string status { get; set; } = "";
            public string statusText { get; set; } = "";
            public string inTime { get; set; } = "";
            public string outTime { get; set; } = "";
            public int workMinutes { get; set; }
            public int lateMinutes { get; set; }
            public List<PunchItem> punches { get; set; } = new List<PunchItem>();
            public string nextPunch { get; set; } = "";
            public bool canPunch { get; set; }
            public object? shift { get; set; }
        }

        #endregion

        #region Month register

        [HttpGet("attendance/month")]
        public IActionResult AttendanceMonth(string? month)
        {
            DateTime from;
            if (string.IsNullOrWhiteSpace(month)) from = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            else if (!DateTime.TryParseExact(month.Trim() + "-01", "yyyy-MM-dd", Inv, DateTimeStyles.None, out from))
                return Fail(StatusCodes.Status400BadRequest, "month must be like 2026-12.");
            DateTime to = from.AddMonths(1).AddDays(-1);

            using (MySqlConnection con = OpenCon())
            {
                var (emps, all, _) = AttendanceController.Compute(con, CID, from, to, EID, 0);
                AttEmployee? e = emps.FirstOrDefault();
                if (e == null) return Ok(new { success = true, month = from.ToString("yyyy-MM"), message = "You were not on the rolls in this month.", days = Array.Empty<object>(), totals = (object?)null });

                var days = all.Select(a =>
                {
                    DateTime d = DateTime.ParseExact(a.Date, "yyyy-MM-dd", Inv);
                    return new
                    {
                        date = a.Date,
                        dateText = a.DateText,
                        day = d.ToString("ddd", Inv),
                        isWeeklyOff = e.WeeklyOff.Contains(d.DayOfWeek),
                        holiday = a.Holiday,
                        status = a.Status == AttCodes.In ? AttCodes.Present : a.Status,
                        statusText = AttCodes.Text(a.Status),
                        inTime = a.InTime,
                        outTime = a.OutTime,
                        workMinutes = a.WorkMinutes,
                        lateMinutes = a.LateMinutes,
                        earlyMinutes = a.EarlyMinutes,
                        otMinutes = a.OtMinutes,
                        punches = a.PunchList
                    };
                }).ToList();

                return Ok(new
                {
                    success = true,
                    month = from.ToString("yyyy-MM"),
                    monthText = from.ToString("MMMM yyyy", Inv),
                    shift = ShiftInfo(e),
                    // P, AB, WO, WOP, PH, HD, MP = number of days; OT / Late = number of days with OT / late; PresentDays = P + WOP + HD/2
                    totals = AttendanceController.Totals(all),
                    days
                });
            }
        }

        #endregion
    }
}
