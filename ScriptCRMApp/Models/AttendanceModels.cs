namespace ScriptCRMApp.Models
{
    /// <summary>Daily attendance status codes.</summary>
    public static class AttCodes
    {
        public const string Present = "P", Absent = "AB", WeeklyOff = "WO", WeeklyOffPresent = "WOP", Holiday = "PH",
                            HalfDay = "HD", MissPunch = "MP", In = "IN", NotApplicable = "-", Future = "";
        public const string MobileSource = "Mobile";                 // punched by the employee from the mobile app / employee API
        public static readonly string[] Sources = { "Device", "Import", "Manual", MobileSource };

        /// <summary>Readable text for a status code (employee API).</summary>
        public static string Text(string code) => code switch
        {
            Present => "Present", Absent => "Absent", WeeklyOff => "Weekly Off", WeeklyOffPresent => "Worked on Off-day",
            Holiday => "Holiday", HalfDay => "Half Day", MissPunch => "Miss Punch", In => "Punched In (on duty)",
            NotApplicable => "Not on rolls", _ => "Upcoming"
        };
    }

    /// <summary>Employee + shift rules used by the attendance calculation.</summary>
    public class AttEmployee
    {
        public int EmployeeId { get; set; }
        public string EmpCode { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public string Department { get; set; } = "";
        public string Designation { get; set; } = "";
        public string ShiftName { get; set; } = "";
        public TimeSpan ShiftStart { get; set; } = new TimeSpan(9, 0, 0);
        public TimeSpan ShiftEnd { get; set; } = new TimeSpan(18, 0, 0);
        public int GraceMinutes { get; set; }
        public decimal HalfDayHours { get; set; } = 4;
        public decimal FullDayHours { get; set; } = 8;
        public HashSet<DayOfWeek> WeeklyOff { get; set; } = new HashSet<DayOfWeek> { DayOfWeek.Sunday };
        public DateTime? DateOfJoining { get; set; }
        public DateTime? DateOfLeaving { get; set; }
        public string ShiftText => ShiftName == "" ? "No shift (09:00 – 18:00)"
            : ShiftName + " (" + DateTime.Today.Add(ShiftStart).ToString("hh:mm tt") + " – " + DateTime.Today.Add(ShiftEnd).ToString("hh:mm tt") + ")";
    }

    /// <summary>One employee-day of calculated attendance.</summary>
    public class AttDay
    {
        public int EmployeeId { get; set; }
        public string EmpCode { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public string Department { get; set; } = "";
        public string Shift { get; set; } = "";
        public string Date { get; set; } = "";        // yyyy-MM-dd
        public string DateText { get; set; } = "";    // 27-Nov-2026 (Fri)
        public string Status { get; set; } = "";
        public string Holiday { get; set; } = "";
        public string InTime { get; set; } = "";      // hh:mm tt
        public string OutTime { get; set; } = "";
        public int Punches { get; set; }
        public string PunchList { get; set; } = "";   // all punch times of the day
        public bool HasManual { get; set; }
        public int WorkMinutes { get; set; }
        public int LateMinutes { get; set; }
        public int EarlyMinutes { get; set; }
        public int OtMinutes { get; set; }
        /// <summary>For a miss punch: which punch is probably missing (In / Out).</summary>
        public string MissingType { get; set; } = "";
    }

    /// <summary>Month register row (Absent Present Report).</summary>
    public class AttMonthRow
    {
        public int EmployeeId { get; set; }
        public string EmpCode { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public string Department { get; set; } = "";
        public List<string> Codes { get; set; } = new List<string>();
        public List<string> Tips { get; set; } = new List<string>();
        public Dictionary<string, decimal> Totals { get; set; } = new Dictionary<string, decimal>();
    }

    public class PunchRow
    {
        public long PunchId { get; set; }
        public int EmployeeId { get; set; }
        public string EmpCode { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public string Department { get; set; } = "";
        public string PunchDate { get; set; } = "";
        public string PunchTime { get; set; } = "";
        public string DayName { get; set; } = "";
        public string PunchType { get; set; } = "";
        public string Source { get; set; } = "";
        public string DeviceId { get; set; } = "";
        public string Reason { get; set; } = "";
        public string CreatedByName { get; set; } = "";
        public string CreatedOn { get; set; } = "";
    }

    public class HolidayRow
    {
        public int HolidayId { get; set; }
        public string HolidayDate { get; set; } = "";
        public string HolidayName { get; set; } = "";
        public string DayName { get; set; } = "";
    }
}
