namespace ScriptCRMApp.Models
{
    #region Employee API (mobile / Postman) – request bodies

    /// <summary>POST /api/employee/login</summary>
    public class EmployeeLoginRequest
    {
        public string? Username { get; set; }
        public string? Password { get; set; }
    }

    /// <summary>POST /api/employee/tasks/{id}/accept (body is optional)</summary>
    public class TaskAcceptRequest
    {
        public string? Remarks { get; set; }
    }

    /// <summary>POST /api/employee/tasks/{id}/status</summary>
    public class TaskStatusRequest
    {
        /// <summary>"Completed" or "Cancelled" ("complete" / "cancel" also accepted).</summary>
        public string? Status { get; set; }

        /// <summary>Required: what was done, or why the task is cancelled.</summary>
        public string? Remarks { get; set; }

        // Client Visit completion only
        /// <summary>yyyy-MM-ddTHH:mm – required to complete a Client Visit (unless already recorded).</summary>
        public string? CheckIn { get; set; }
        /// <summary>yyyy-MM-ddTHH:mm – optional.</summary>
        public string? CheckOut { get; set; }
        /// <summary>One of TaskLists.VisitOutcomes – required to complete a Client Visit.</summary>
        public string? Outcome { get; set; }
    }

    #endregion
}

namespace ScriptCRMApp.Models
{
    /// <summary>POST /api/employee/attendance/punch (body is optional)</summary>
    public class PunchRequest
    {
        /// <summary>"In" or "Out". Leave empty to let the server decide (it alternates In / Out).
        /// When given, it must match the expected next punch – this blocks accidental double taps.</summary>
        public string? Type { get; set; }

        /// <summary>Optional note, max 300 characters.</summary>
        public string? Remarks { get; set; }
    }
}

namespace ScriptCRMApp.Models
{
    /// <summary>POST /api/employee/followups/{id}/complete</summary>
    public class FollowupCompleteRequest
    {
        /// <summary>"Done" or "Cancelled" ("done", "complete", "completed", "cancel", "canceled" also accepted).</summary>
        public string? Action { get; set; }

        /// <summary>Required when Done: one of FollowupLists.Outcomes.</summary>
        public string? Outcome { get; set; }

        /// <summary>Required: what was discussed / why cancelled. Max 1000.</summary>
        public string? Remarks { get; set; }

        /// <summary>Optional: book the next follow-up of this lead (assigned to me).</summary>
        public FollowupNextRequest? Next { get; set; }

        /// <summary>Optional: close the lead as Lost. Only with action Done and outcome "Not Interested" or "Wrong Number".</summary>
        public bool CloseLead { get; set; }
    }

    public class FollowupNextRequest
    {
        /// <summary>yyyy-MM-ddTHH:mm, not in the past.</summary>
        public string? Date { get; set; }
        /// <summary>Call / WhatsApp / Meeting / Visit / Email / SMS. Default: same type as the current follow-up.</summary>
        public string? Type { get; set; }
        /// <summary>Optional, max 300.</summary>
        public string? Purpose { get; set; }
    }

    /// <summary>POST /api/employee/followups/{id}/reschedule</summary>
    public class FollowupRescheduleRequest
    {
        /// <summary>New date-time, yyyy-MM-ddTHH:mm, not in the past.</summary>
        public string? Date { get; set; }
        /// <summary>Optional: change the type.</summary>
        public string? Type { get; set; }
        /// <summary>Optional: change the purpose (max 300).</summary>
        public string? Purpose { get; set; }
        /// <summary>Optional: why it is moved (max 300) – shown in the lead's timeline.</summary>
        public string? Reason { get; set; }
    }
}
