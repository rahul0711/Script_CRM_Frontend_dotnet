namespace ScriptCRMApp.Models
{
    /// <summary>Loan pipeline stages (in order) + closed stages.</summary>
    public static class CrmStages
    {
        public const string NewLead = "New Lead";
        public const string Verification = "Verification";
        public const string Documents = "Documents";
        public const string Application = "Bank Application";
        public const string Approved = "Approved";
        public const string Disbursed = "Disbursed";
        public const string Rejected = "Rejected";
        public const string Lost = "Lost";

        /// <summary>Open pipeline, in order (Kanban columns).</summary>
        public static readonly string[] Pipeline = { NewLead, Verification, Documents, Application, Approved, Disbursed };
        public static readonly string[] All = { NewLead, Verification, Documents, Application, Approved, Disbursed, Rejected, Lost };

        public static int Order(string stage)
        {
            int i = Array.IndexOf(Pipeline, stage);
            return i >= 0 ? i : 99; // closed stages are terminal
        }
    }

    public class LookupItem
    {
        public string Id { get; set; } = "";
        public string Text { get; set; } = "";
    }

    #region Lead

    public class LeadRow
    {
        public long LeadId { get; set; }
        public string LeadNo { get; set; } = "";
        public string LeadDate { get; set; } = "";
        public string CustomerName { get; set; } = "";
        public string Mobile { get; set; } = "";
        public string City { get; set; } = "";
        public string LoanTypeName { get; set; } = "";
        public decimal RequiredAmount { get; set; }
        public string LeadSource { get; set; } = "";
        public string Priority { get; set; } = "";
        public string Stage { get; set; } = "";
        public string AssignedToName { get; set; } = "";
        public string NextFollowUp { get; set; } = "";
        public bool FollowUpOverdue { get; set; }
    }

    public class LeadModel
    {
        public long LeadId { get; set; }
        public string? LeadNo { get; set; }
        public string? LeadDate { get; set; }
        public string? CustomerName { get; set; }
        public string? Mobile { get; set; }
        public string? AltMobile { get; set; }
        public string? Email { get; set; }
        public string? DOB { get; set; }
        public string? Gender { get; set; }
        public string? Address { get; set; }
        public string? City { get; set; }
        public string? State { get; set; }
        public string? Pincode { get; set; }
        public int LoanTypeId { get; set; }
        public string? LoanTypeName { get; set; }
        public decimal RequiredAmount { get; set; }
        public int TenureMonths { get; set; }
        public string? Purpose { get; set; }
        public string? EmploymentType { get; set; }
        public string? EmployerName { get; set; }
        public decimal MonthlyIncome { get; set; }
        public string? LeadSource { get; set; }
        public string? Priority { get; set; }
        public int AssignedTo { get; set; }
        public string? AssignedToName { get; set; }
        public string? Stage { get; set; }
        public string? NextFollowUp { get; set; }
        public string? Remarks { get; set; }
        public string? CreatedOn { get; set; }
        /// <summary>"/Lead/Photo/5?v=…" when a profile photo is uploaded, else "". Display only.</summary>
        public string PhotoUrl { get; set; } = "";
    }

    public class BoardCard
    {
        public long LeadId { get; set; }
        public string LeadNo { get; set; } = "";
        public string CustomerName { get; set; } = "";
        public string LoanTypeName { get; set; } = "";
        public decimal RequiredAmount { get; set; }
        public string Priority { get; set; } = "";
        public string Stage { get; set; } = "";
        public string AssignedToName { get; set; } = "";
        public int DaysInPipeline { get; set; }
    }

    public class ActivityRow
    {
        public long ActivityId { get; set; }
        public string ActivityType { get; set; } = "";
        public string Subject { get; set; } = "";
        public string Description { get; set; } = "";
        public string ActivityDate { get; set; } = "";
        public bool IsCompleted { get; set; }
        public string CreatedByName { get; set; } = "";
        public long LeadId { get; set; }
        public string CustomerName { get; set; } = "";
    }

    public class ActivityModel
    {
        public long LeadId { get; set; }
        public string? ActivityType { get; set; }
        public string? Subject { get; set; }
        public string? Description { get; set; }
        public string? ActivityDate { get; set; }
    }

    #endregion

    #region Verification

    public class VerificationRow
    {
        public long LeadId { get; set; }
        public string LeadNo { get; set; } = "";
        public string CustomerName { get; set; } = "";
        public string Mobile { get; set; } = "";
        public string LoanTypeName { get; set; } = "";
        public decimal RequiredAmount { get; set; }
        public string Stage { get; set; } = "";
        public string PanNo { get; set; } = "";
        public int CibilScore { get; set; }
        public decimal EligibleAmount { get; set; }
        public decimal FoirPct { get; set; }
        public string EligibilityStatus { get; set; } = "";
        public string VerifiedOn { get; set; } = "";
    }

    public class VerificationModel
    {
        public long LeadId { get; set; }
        public string? PanNo { get; set; }
        public bool PanVerified { get; set; }
        public string? AadhaarLast4 { get; set; }
        public bool AadhaarVerified { get; set; }
        public bool AddressVerified { get; set; }
        public bool EmploymentVerified { get; set; }
        public int CibilScore { get; set; }
        public decimal MonthlyIncome { get; set; }
        public decimal ExistingEmi { get; set; }
        public decimal FoirPct { get; set; }
        public decimal RoiAssumed { get; set; }
        public int TenureMonths { get; set; }
        public decimal EligibleAmount { get; set; }
        public string? EligibilityStatus { get; set; }
        public string? Remarks { get; set; }
        public string? VerifiedByName { get; set; }
        public string? VerifiedOn { get; set; }
    }

    #endregion

    #region Documents

    public class DocumentRow
    {
        public long DocumentId { get; set; }
        public long LeadId { get; set; }
        public string LeadNo { get; set; } = "";
        public string CustomerName { get; set; } = "";
        public string DocTypeName { get; set; } = "";
        public bool IsMandatory { get; set; }
        public string FileName { get; set; } = "";
        public string FilePath { get; set; } = "";
        public string Status { get; set; } = "";
        public string Remarks { get; set; } = "";
        public string UploadedByName { get; set; } = "";
        public string UploadedOn { get; set; } = "";
    }

    public class DocChecklistRow
    {
        public int DocTypeId { get; set; }
        public string DocTypeName { get; set; } = "";
        public bool IsMandatory { get; set; }
        public int Received { get; set; }
        public int Verified { get; set; }
    }

    #endregion

    #region Application / Approval

    public class ApplicationRow
    {
        public long ApplicationId { get; set; }
        public long LeadId { get; set; }
        public string LeadNo { get; set; } = "";
        public string CustomerName { get; set; } = "";
        public string Mobile { get; set; } = "";
        public string LoanTypeName { get; set; } = "";
        public string BankName { get; set; } = "";
        public string BankType { get; set; } = "";
        public string ApplicationNo { get; set; } = "";
        public string LoginDate { get; set; } = "";
        public decimal AppliedAmount { get; set; }
        public int TenureMonths { get; set; }
        public string Status { get; set; } = "";
        public decimal SanctionAmount { get; set; }
        public decimal Roi { get; set; }
        public decimal ProcessingFee { get; set; }
        public string SanctionDate { get; set; } = "";
        public string DecisionDate { get; set; } = "";
        public string RejectionReason { get; set; } = "";
        public decimal DisbursedAmount { get; set; }
        public int AgeingDays { get; set; }
    }

    public class ApplicationModel
    {
        public long ApplicationId { get; set; }
        public long LeadId { get; set; }
        public int BankId { get; set; }
        public string? ApplicationNo { get; set; }
        public string? LoginDate { get; set; }
        public decimal AppliedAmount { get; set; }
        public int TenureMonths { get; set; }
        public string? Status { get; set; }
        public string? Remarks { get; set; }
    }

    public class DecisionModel
    {
        public long ApplicationId { get; set; }
        public string? Decision { get; set; }          // Approved / Rejected / Under Process
        public decimal SanctionAmount { get; set; }
        public decimal Roi { get; set; }
        public decimal ProcessingFee { get; set; }
        public int TenureMonths { get; set; }
        public string? DecisionDate { get; set; }
        public string? RejectionReason { get; set; }
        public string? Remarks { get; set; }
    }

    #endregion

    #region Disbursement

    public class DisbursementRow
    {
        public long DisbursementId { get; set; }
        public long ApplicationId { get; set; }
        public long LeadId { get; set; }
        public string LeadNo { get; set; } = "";
        public string CustomerName { get; set; } = "";
        public string BankName { get; set; } = "";
        public string LoanTypeName { get; set; } = "";
        public string DisbursementDate { get; set; } = "";
        public decimal SanctionAmount { get; set; }
        public decimal DisbursedAmount { get; set; }
        public string DisbursementType { get; set; } = "";
        public string LoanAccountNo { get; set; } = "";
        public string UtrNo { get; set; } = "";
        public decimal EmiAmount { get; set; }
        public decimal CommissionPct { get; set; }
        public decimal CommissionAmount { get; set; }
        public string CommissionStatus { get; set; } = "";
    }

    public class DisbursementModel
    {
        public long DisbursementId { get; set; }
        public long ApplicationId { get; set; }
        public string? DisbursementDate { get; set; }
        public decimal DisbursedAmount { get; set; }
        public string? DisbursementType { get; set; }
        public string? LoanAccountNo { get; set; }
        public string? UtrNo { get; set; }
        public decimal EmiAmount { get; set; }
        public string? EmiStartDate { get; set; }
        public decimal CommissionPct { get; set; }
        public decimal CommissionAmount { get; set; }
        public string? CommissionStatus { get; set; }
        public string? Remarks { get; set; }
    }

    #endregion

    #region Masters

    public class BankRow
    {
        public int BankId { get; set; }
        public string BankName { get; set; } = "";
        public string BankType { get; set; } = "";
        public string ContactPerson { get; set; } = "";
        public string ContactMobile { get; set; } = "";
        public string ContactEmail { get; set; } = "";
        public decimal CommissionPct { get; set; }
        public long ApplicationCount { get; set; }
    }

    public class LoanTypeRow
    {
        public int LoanTypeId { get; set; }
        public string LoanTypeName { get; set; } = "";
        public long LeadCount { get; set; }
    }

    public class DocTypeRow
    {
        public int DocTypeId { get; set; }
        public string DocTypeName { get; set; } = "";
        public bool IsMandatory { get; set; }
    }

    public class UserRow
    {
        public int UserId { get; set; }
        public string UserName { get; set; } = "";
        public string LoginId { get; set; } = "";
        public string Role { get; set; } = "";
        public string Mobile { get; set; } = "";
        public string Email { get; set; } = "";
        public bool IsActive { get; set; }
    }

    #endregion
}
