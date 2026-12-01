namespace ScriptCRMApp.Models
{
    public static class TaskLists
    {
        public const string ClientVisit = "Client Visit";
        public static readonly string[] Types = { ClientVisit, "Lead Follow-up", "Call", "Meeting", "Document Collection", "Other" };
        public static readonly string[] Priorities = { "High", "Medium", "Low" };
        public static readonly string[] Statuses = { "Open", "In Progress", "Completed", "Cancelled" };
        public static readonly string[] VisitOutcomes =
        {
            "Interested", "Documents Collected", "Follow-up Required", "Not Interested", "Customer Not Available", "Converted"
        };
    }

    /// <summary>Task list / register row.</summary>
    public class TaskRow
    {
        public long TaskId { get; set; }
        public string TaskNo { get; set; } = "";
        public string TaskType { get; set; } = "";
        public string Title { get; set; } = "";
        public long LeadId { get; set; }
        public string LeadText { get; set; } = "";
        public int AssignedTo { get; set; }
        public string EmployeeName { get; set; } = "";
        public string Priority { get; set; } = "";
        public string DueDate { get; set; } = "";
        public string Status { get; set; } = "";
        public bool IsOverdue { get; set; }
        public string CompletedOn { get; set; } = "";
        public string VisitOutcome { get; set; } = "";
        public string AssignedByName { get; set; } = "";
        public string CreatedOn { get; set; } = "";
        public string ContactPerson { get; set; } = "";
        public string ContactMobile { get; set; } = "";
        public string VisitCity { get; set; } = "";
    }

    /// <summary>Add / edit form + detail page.</summary>
    public class TaskModel
    {
        public long TaskId { get; set; }
        public string TaskNo { get; set; } = "";
        public string TaskType { get; set; } = "";
        public string Title { get; set; } = "";
        public string? Description { get; set; }
        public long LeadId { get; set; }
        public int AssignedTo { get; set; }
        public string Priority { get; set; } = "Medium";
        /// <summary>yyyy-MM-ddTHH:mm</summary>
        public string? DueDate { get; set; }
        public string Status { get; set; } = "Open";
        public string? VisitAddress { get; set; }
        public string? VisitCity { get; set; }
        public string? ContactPerson { get; set; }
        public string? ContactMobile { get; set; }

        // read-only (detail page)
        public string LeadText { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public string EmployeeMobile { get; set; } = "";
        public string CheckInTime { get; set; } = "";
        public string CheckOutTime { get; set; } = "";
        public string VisitOutcome { get; set; } = "";
        public string CompletionRemarks { get; set; } = "";
        public string StartedOn { get; set; } = "";
        public string CompletedOn { get; set; } = "";
        public string AssignedByName { get; set; } = "";
        public string CreatedOn { get; set; } = "";
        public bool IsOverdue { get; set; }
    }

    public class TaskHistoryRow
    {
        public string Status { get; set; } = "";
        public string Remarks { get; set; } = "";
        public string UpdatedByName { get; set; } = "";
        public string UpdatedOn { get; set; } = "";
    }

    /// <summary>One line of the task report (per employee or per task type).</summary>
    public class TaskReportRow
    {
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        public string Sub { get; set; } = "";
        public long Total { get; set; }
        public long Open { get; set; }
        public long InProgress { get; set; }
        public long Completed { get; set; }
        public long Cancelled { get; set; }
        public long Overdue { get; set; }
        public long OnTime { get; set; }
        public decimal CompletionPct { get; set; }
        public decimal OnTimePct { get; set; }
        public decimal AvgHours { get; set; }
    }
}
