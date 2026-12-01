using System.Data;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using ScriptCRMApp.Models;

namespace ScriptCRMApp.Controllers
{
    /// <summary>Module 5: Approval / Rejection of bank applications (grid data comes from Application/ApplicationGetData)</summary>
    public class ApprovalController : BaseController
    {
        public IActionResult Index() => View();

        /// <summary>Entry page: record the bank decision for an application.</summary>
        public IActionResult Decide(long id, string? preset)
        {
            if (id <= 0) return RedirectToAction("Index");
            ViewBag.Id = id;
            ViewBag.Preset = preset is "Approved" or "Rejected" or "Under Process" ? preset : "Approved";
            return View();
        }

        public IActionResult Summary()
        {
            DataTable Dt = GetTable(@"select
                                        sum(Status in ('Logged','Under Process')) Pending,
                                        sum(Status='Approved' or Status='Disbursed') Approved,
                                        sum(Status='Rejected') Rejected,
                                        IFNULL(sum(if(Status in ('Approved','Disbursed'), SanctionAmount, 0)),0) SanctionValue,
                                        IFNULL(round(avg(if(DecisionDate is not null, DATEDIFF(DecisionDate, LoginDate), null)),1),0) AvgTat
                                      from loanapplication where CompanyId=@CID and IsActive=1", ("@CID", CID));
            DataRow d = Dt.Rows[0];
            long approved = ToLong(d["Approved"]), rejected = ToLong(d["Rejected"]);
            return Json(new
            {
                Pending = ToLong(d["Pending"]),
                Approved = approved,
                Rejected = rejected,
                SanctionValue = ToDec(d["SanctionValue"]),
                AvgTat = ToDec(d["AvgTat"]),
                ApprovalRate = approved + rejected == 0 ? 0 : Math.Round(approved * 100m / (approved + rejected), 1)
            });
        }

        [HttpPost]
        public IActionResult Decision(DecisionModel m)
        {
            string[] allowed = { "Under Process", "Approved", "Rejected" };
            if (!allowed.Contains(m.Decision)) return JsonFail("Select a decision.");
            if (m.Decision == "Approved" && m.SanctionAmount <= 0) return JsonFail("Enter sanctioned amount.");
            if (m.Decision == "Approved" && (m.Roi <= 0 || m.Roi > 50)) return JsonFail("Enter a valid rate of interest.");
            if (m.Decision == "Rejected" && string.IsNullOrWhiteSpace(m.RejectionReason)) return JsonFail("Enter rejection reason.");

            using (MySqlConnection con = OpenCon())
            {
                long leadId;
                string current, bank;
                using (MySqlCommand cmd = new MySqlCommand(@"select a.LeadId, a.Status, b.BankName from loanapplication a join bankmaster b on b.BankId=a.BankId
                                                            where a.ApplicationId=@Id and a.CompanyId=@CID and a.IsActive=1", con))
                {
                    cmd.Parameters.AddWithValue("@Id", m.ApplicationId);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    using (MySqlDataReader rd = cmd.ExecuteReader())
                    {
                        if (!rd.Read()) return JsonFail("Application not found.");
                        leadId = rd.GetInt64(0);
                        current = rd.GetString(1);
                        bank = rd.GetString(2);
                    }
                }
                if (current == "Disbursed" || current == "Withdrawn") return JsonFail("Application is already " + current + ".");

                string sql = m.Decision switch
                {
                    "Approved" => @"update loanapplication set Status='Approved', SanctionAmount=@Sanction, Roi=@Roi, ProcessingFee=@Fee,
                                           TenureMonths=IFNULL(@Tenure,TenureMonths), SanctionDate=IFNULL(@Date,CURDATE()), DecisionDate=IFNULL(@Date,CURDATE()),
                                           RejectionReason=null, Remarks=IFNULL(@Remarks,Remarks)
                                    where ApplicationId=@Id and CompanyId=@CID",
                    "Rejected" => @"update loanapplication set Status='Rejected', RejectionReason=@Reason, DecisionDate=IFNULL(@Date,CURDATE()),
                                           SanctionAmount=null, SanctionDate=null, Remarks=IFNULL(@Remarks,Remarks)
                                    where ApplicationId=@Id and CompanyId=@CID",
                    _ => @"update loanapplication set Status='Under Process', Remarks=IFNULL(@Remarks,Remarks) where ApplicationId=@Id and CompanyId=@CID"
                };
                using (MySqlCommand cmd = new MySqlCommand(sql, con))
                {
                    cmd.Parameters.AddWithValue("@Id", m.ApplicationId);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@Sanction", m.SanctionAmount);
                    cmd.Parameters.AddWithValue("@Roi", m.Roi);
                    cmd.Parameters.AddWithValue("@Fee", m.ProcessingFee);
                    cmd.Parameters.AddWithValue("@Tenure", m.TenureMonths == 0 ? DBNull.Value : m.TenureMonths);
                    cmd.Parameters.AddWithValue("@Date", DbDate(m.DecisionDate));
                    cmd.Parameters.AddWithValue("@Reason", DbStr(m.RejectionReason));
                    cmd.Parameters.AddWithValue("@Remarks", DbStr(m.Remarks));
                    cmd.ExecuteNonQuery();
                }

                if (m.Decision == "Approved")
                {
                    LogActivity(con, leadId, "System", "Sanctioned by " + bank,
                                $"₹{m.SanctionAmount:N0} @ {m.Roi}%" + (m.TenureMonths > 0 ? $" for {m.TenureMonths} months" : ""));
                    SetStage(con, leadId, CrmStages.Approved);
                }
                else if (m.Decision == "Rejected")
                {
                    LogActivity(con, leadId, "System", "Rejected by " + bank, m.RejectionReason);
                    // Lead is rejected only when no other lender is still open / approved
                    using (MySqlCommand cmd = new MySqlCommand(@"select count(*) from loanapplication where CompanyId=@CID and LeadId=@LeadId and IsActive=1
                                                                and Status in ('Logged','Under Process','Approved','Disbursed')", con))
                    {
                        cmd.Parameters.AddWithValue("@CID", CID);
                        cmd.Parameters.AddWithValue("@LeadId", leadId);
                        if (ToInt(cmd.ExecuteScalar()) == 0) SetStage(con, leadId, CrmStages.Rejected, forwardOnly: false);
                    }
                }
                else
                {
                    LogActivity(con, leadId, "System", bank + ": application under process", m.Remarks);
                }
            }
            return JsonOk("Application marked " + m.Decision + ".");
        }
    }
}
