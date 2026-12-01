namespace ScriptCRMApp.Models
{
    public static class FollowupLists
    {
        public static readonly string[] Types = { "Call", "WhatsApp", "Meeting", "Visit", "Email", "SMS" };
        public static readonly string[] Statuses = { "Pending", "Done", "Cancelled" };
        public static readonly string[] Outcomes =
        {
            "Interested", "Call Back Later", "Documents Pending", "Not Reachable", "Busy / No Answer",
            "Not Interested", "Converted", "Wrong Number"
        };
        /// <summary>Outcomes after which no further follow-up is normally needed.</summary>
        public static readonly string[] ClosingOutcomes = { "Not Interested", "Converted", "Wrong Number" };
    }

    /// <summary>Follow-up list row.</summary>
    public class FollowupRow
    {
        public long FollowUpId { get; set; }
        public long LeadId { get; set; }
        public string LeadNo { get; set; } = "";
        public string CustomerName { get; set; } = "";
        public string Mobile { get; set; } = "";
        public string Stage { get; set; } = "";
        public string LeadPriority { get; set; } = "";
        public string FollowUpType { get; set; } = "";
        public string FollowUpDate { get; set; } = "";
        public int AssignedTo { get; set; }
        public string EmployeeName { get; set; } = "";
        public string Purpose { get; set; } = "";
        public string Status { get; set; } = "";
        public bool IsOverdue { get; set; }
        public string Outcome { get; set; } = "";
        public string Remarks { get; set; } = "";
        public string DoneOn { get; set; } = "";
        public string DoneByName { get; set; } = "";
        public string CreatedByName { get; set; } = "";
    }

    /// <summary>Schedule / reschedule form.</summary>
    public class FollowupModel
    {
        public long FollowUpId { get; set; }
        public long LeadId { get; set; }
        public string FollowUpType { get; set; } = "Call";
        /// <summary>yyyy-MM-ddTHH:mm</summary>
        public string? FollowUpDate { get; set; }
        public int AssignedTo { get; set; }
        public string? Purpose { get; set; }
    }

    /// <summary>Lead-wise follow-up summary row.</summary>
    public class FollowupLeadRow
    {
        public long LeadId { get; set; }
        public string LeadNo { get; set; } = "";
        public string CustomerName { get; set; } = "";
        public string Mobile { get; set; } = "";
        public string Stage { get; set; } = "";
        public string Priority { get; set; } = "";
        public string OwnerName { get; set; } = "";
        public long Total { get; set; }
        public long Done { get; set; }
        public long Pending { get; set; }
        public long Overdue { get; set; }
        public string LastDate { get; set; } = "";
        public string LastOutcome { get; set; } = "";
        public string NextDate { get; set; } = "";
        public string NextType { get; set; } = "";
        public string NextEmployee { get; set; } = "";
        public long NextId { get; set; }
        public bool NextOverdue { get; set; }
    }
}
