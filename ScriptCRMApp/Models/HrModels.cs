namespace ScriptCRMApp.Models
{
    #region HR Masters

    public class DepartmentRow
    {
        public int DepartmentId { get; set; }
        public string DepartmentName { get; set; } = "";
        public string Description { get; set; } = "";
        public long EmployeeCount { get; set; }
    }

    public class DesignationRow
    {
        public int DesignationId { get; set; }
        public string DesignationName { get; set; } = "";
        public string Description { get; set; } = "";
        public long EmployeeCount { get; set; }
    }

    public class UnitRow
    {
        public int UnitId { get; set; }
        public string UnitName { get; set; } = "";
        public string UnitCode { get; set; } = "";
        public string Address { get; set; } = "";
        public string City { get; set; } = "";
        public string ContactNo { get; set; } = "";
        public long EmployeeCount { get; set; }
    }

    public class ShiftRow
    {
        public int ShiftId { get; set; }
        public string ShiftName { get; set; } = "";
        /// <summary>HH:mm (24h)</summary>
        public string StartTime { get; set; } = "";
        /// <summary>HH:mm (24h)</summary>
        public string EndTime { get; set; } = "";
        public int GraceMinutes { get; set; }
        public decimal HalfDayHours { get; set; }
        public decimal FullDayHours { get; set; }
        public string WeeklyOff { get; set; } = "";
        public string Duration { get; set; } = "";
        public bool IsOvernight { get; set; }
        public long EmployeeCount { get; set; }
    }

    #endregion

    #region Employee

    public static class HrLists
    {
        public static readonly string[] EmploymentTypes = { "Permanent", "Probation", "Contract", "Intern" };
        public static readonly string[] Statuses = { "Active", "Inactive", "Resigned", "Terminated" };
        public static readonly string[] WeekDays = { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };
    }

    public class EmployeeRow
    {
        public int EmployeeId { get; set; }
        public string EmpCode { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public string Mobile { get; set; } = "";
        public string Email { get; set; } = "";
        public string DepartmentName { get; set; } = "";
        public string DesignationName { get; set; } = "";
        public string UnitName { get; set; } = "";
        public string ShiftName { get; set; } = "";
        public string EmploymentType { get; set; } = "";
        public string DateOfJoining { get; set; } = "";
        public string Status { get; set; } = "";
    }

    /// <summary>Full employee record – used by the add/edit form (dates yyyy-MM-dd) and the details page.</summary>
    public class EmployeeModel
    {
        public int EmployeeId { get; set; }
        public string EmpCode { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public string? FatherName { get; set; }
        public string? Gender { get; set; }
        public string? DOB { get; set; }
        public string? BloodGroup { get; set; }
        public string? MaritalStatus { get; set; }
        public string Mobile { get; set; } = "";
        public string? AltMobile { get; set; }
        public string? Email { get; set; }
        public int DepartmentId { get; set; }
        public int DesignationId { get; set; }
        public int UnitId { get; set; }
        public int ShiftId { get; set; }
        public int ReportingTo { get; set; }
        public string EmploymentType { get; set; } = "Permanent";
        public string? DateOfJoining { get; set; }
        public string? DateOfLeaving { get; set; }
        public string Status { get; set; } = "Active";
        public string? Address { get; set; }
        public string? City { get; set; }
        public string? State { get; set; }
        public string? Pincode { get; set; }
        public string? AadhaarNo { get; set; }
        public string? PanNo { get; set; }
        public string? UanNo { get; set; }
        public string? EsicNo { get; set; }
        public string? BankName { get; set; }
        public string? BankAccountNo { get; set; }
        public string? IfscCode { get; set; }
        public string? EmergencyName { get; set; }
        public string? EmergencyMobile { get; set; }
        public string? Remarks { get; set; }

        // Display-only (details page)
        public string DepartmentName { get; set; } = "";
        public string DesignationName { get; set; } = "";
        public string UnitName { get; set; } = "";
        public string ShiftName { get; set; } = "";
        public string ShiftTiming { get; set; } = "";
        public string WeeklyOff { get; set; } = "";
        public string ReportingToName { get; set; } = "";
        public string CreatedOn { get; set; } = "";
        /// <summary>"/Employee/Photo/5?v=…" when a profile photo is uploaded, else "".</summary>
        public string PhotoUrl { get; set; } = "";

        // Employee login (employeemaster.Username / PasswordHash)
        public string? UserName { get; set; }

        /// <summary>Write-only: plain password typed in the form. Never loaded back; only its hash is stored.</summary>
        public string? Password { get; set; }
        public List<LookupItem> Team { get; set; } = new List<LookupItem>();
    }

    #endregion
}
