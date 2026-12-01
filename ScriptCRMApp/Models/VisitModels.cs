namespace ScriptCRMApp.Models
{
    public static class VisitLists
    {
        /// <summary>Suggestions for Visit Status (the user may also type their own).</summary>
        public static readonly string[] Statuses =
        {
            "Interested", "Follow-up Required", "Demo Scheduled", "Quotation Sent", "Documents Collected",
            "Converted", "Not Interested", "Client Not Available"
        };
    }

    public class VisitModel
    {
        public long VisitId { get; set; }
        public int EmployeeId { get; set; }
        public string? VisitDate { get; set; }   // yyyy-MM-dd
        public string? VisitTime { get; set; }   // HH:mm
        public long LeadId { get; set; }
        public string? ClientName { get; set; }
        public string? Address { get; set; }
        public string? ContactPerson { get; set; }
        public string? ContactNo { get; set; }
        public string? Email { get; set; }
        public string? VisitStatus { get; set; }
        public string? Remarks { get; set; }
    }

    public class VisitRow
    {
        public long VisitId { get; set; }
        public string VisitDate { get; set; } = "";
        public int EmployeeId { get; set; }
        public string EmployeeName { get; set; } = "";
        public long LeadId { get; set; }
        public string LeadText { get; set; } = "";
        public string ClientName { get; set; } = "";
        public string Address { get; set; } = "";
        public string ContactPerson { get; set; } = "";
        public string ContactNo { get; set; } = "";
        public string Email { get; set; } = "";
        public string VisitStatus { get; set; } = "";
        public string Remarks { get; set; } = "";
        public string CreatedByName { get; set; } = "";
        public string LeadNo { get; set; } = "";
        public string Latitude { get; set; } = "";     // "" when not captured
        public string Longitude { get; set; } = "";
        public bool HasPhoto { get; set; }
        public string Source { get; set; } = "Web";
    }
}
