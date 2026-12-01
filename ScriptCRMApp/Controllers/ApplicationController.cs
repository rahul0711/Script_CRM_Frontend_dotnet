using System.Data;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using ScriptCRMApp.Models;

namespace ScriptCRMApp.Controllers
{
    /// <summary>Module 4: Bank / NBFC Application (login of the file with one or more lenders)</summary>
    public class ApplicationController : BaseController
    {
        public IActionResult Index() => View();

        /// <param name="status">Any status, or "Pending" = Logged + Under Process</param>
        /// <summary>Entry page: new (optionally for a lead) or edit an application.</summary>
        public IActionResult Entry(long id = 0, long leadId = 0)
        {
            if (id > 0 && GetRow("select 1 from loanapplication where ApplicationId=@Id and CompanyId=@CID and IsActive=1", ("@Id", id), ("@CID", CID)) == null)
                return RedirectToAction("Index");   // not in this company
            ViewBag.Id = id;
            ViewBag.LeadId = leadId;
            ViewBag.LeadText = LeadText(leadId);
            return View();
        }

        public IActionResult ApplicationGetData(long? leadId, string? status, string? bankId, long? applicationId)
        {
            string sql = @"select a.ApplicationId, a.LeadId, IFNULL(l.LeadNo,'') LeadNo, l.CustomerName, l.Mobile, IFNULL(lt.LoanTypeName,'') LoanTypeName,
                                  b.BankName, b.BankType, IFNULL(a.ApplicationNo,'') ApplicationNo, DATE_FORMAT(a.LoginDate,'%d-%b-%Y') LoginDate,
                                  a.AppliedAmount, IFNULL(a.TenureMonths,0) TenureMonths, a.Status, IFNULL(a.SanctionAmount,0) SanctionAmount,
                                  IFNULL(a.Roi,0) Roi, IFNULL(a.ProcessingFee,0) ProcessingFee,
                                  IFNULL(DATE_FORMAT(a.SanctionDate,'%d-%b-%Y'),'') SanctionDate, IFNULL(DATE_FORMAT(a.DecisionDate,'%d-%b-%Y'),'') DecisionDate,
                                  IFNULL(a.RejectionReason,'') RejectionReason,
                                  IFNULL((select sum(d.DisbursedAmount) from loandisbursement d where d.ApplicationId=a.ApplicationId and d.IsActive=1),0) DisbursedAmount,
                                  DATEDIFF(IFNULL(a.DecisionDate,CURDATE()), a.LoginDate) AgeingDays
                           from loanapplication a
                           join leadmaster l on l.LeadId=a.LeadId
                           join bankmaster b on b.BankId=a.BankId
                           left join loantypemaster lt on lt.LoanTypeId=l.LoanTypeId
                           where a.CompanyId=@CID and a.IsActive=1 and l.IsActive=1";
            if (leadId.HasValue && leadId > 0) sql += " and a.LeadId=@LeadId";
            if (status == "Pending") sql += " and a.Status in ('Logged','Under Process')";
            else if (HasFilter(status)) sql += " and a.Status=@Status";
            if (HasFilter(bankId)) sql += " and a.BankId=@BankId";
            if (applicationId.HasValue && applicationId > 0) sql += " and a.ApplicationId=@AppId";

            DataTable Dt = new DataTable();
            long total;
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.Parameters.AddWithValue("@LeadId", leadId ?? 0);
                cmd.Parameters.AddWithValue("@Status", status ?? "");
                cmd.Parameters.AddWithValue("@BankId", ToInt(bankId));
                cmd.Parameters.AddWithValue("@AppId", applicationId ?? 0);
                total = PrepareGrid(cmd, sql, new[] { "l.LeadNo", "l.CustomerName", "l.Mobile", "b.BankName", "a.ApplicationNo" }, "a.ApplicationId desc",
                                    new Dictionary<string, string> { { "LoginDate", "a.LoginDate" }, { "SanctionDate", "a.SanctionDate" }, { "DecisionDate", "a.DecisionDate" } });
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd))
                {
                    da.Fill(Dt);
                }
            }

            List<ApplicationRow> list = new List<ApplicationRow>();
            for (int i = 0; i < Dt.Rows.Count; i++)
            {
                ApplicationRow r = new ApplicationRow();
                r.ApplicationId = Convert.ToInt64(Dt.Rows[i]["ApplicationId"]);
                r.LeadId = Convert.ToInt64(Dt.Rows[i]["LeadId"]);
                r.LeadNo = Dt.Rows[i]["LeadNo"].ToString()!;
                r.CustomerName = Dt.Rows[i]["CustomerName"].ToString()!;
                r.Mobile = Dt.Rows[i]["Mobile"].ToString()!;
                r.LoanTypeName = Dt.Rows[i]["LoanTypeName"].ToString()!;
                r.BankName = Dt.Rows[i]["BankName"].ToString()!;
                r.BankType = Dt.Rows[i]["BankType"].ToString()!;
                r.ApplicationNo = Dt.Rows[i]["ApplicationNo"].ToString()!;
                r.LoginDate = Dt.Rows[i]["LoginDate"].ToString()!;
                r.AppliedAmount = ToDec(Dt.Rows[i]["AppliedAmount"]);
                r.TenureMonths = ToInt(Dt.Rows[i]["TenureMonths"]);
                r.Status = Dt.Rows[i]["Status"].ToString()!;
                r.SanctionAmount = ToDec(Dt.Rows[i]["SanctionAmount"]);
                r.Roi = ToDec(Dt.Rows[i]["Roi"]);
                r.ProcessingFee = ToDec(Dt.Rows[i]["ProcessingFee"]);
                r.SanctionDate = Dt.Rows[i]["SanctionDate"].ToString()!;
                r.DecisionDate = Dt.Rows[i]["DecisionDate"].ToString()!;
                r.RejectionReason = Dt.Rows[i]["RejectionReason"].ToString()!;
                r.DisbursedAmount = ToDec(Dt.Rows[i]["DisbursedAmount"]);
                r.AgeingDays = ToInt(Dt.Rows[i]["AgeingDays"]);
                list.Add(r);
            }
            return GridJson(total, list);
        }

        public IActionResult ApplicationGet(long id)
        {
            DataTable Dt = GetTable(@"select a.ApplicationId, a.LeadId, a.BankId, IFNULL(a.ApplicationNo,'') ApplicationNo, DATE_FORMAT(a.LoginDate,'%Y-%m-%d') LoginDate,
                                             a.AppliedAmount, IFNULL(a.TenureMonths,0) TenureMonths, a.Status, IFNULL(a.Remarks,'') Remarks,
                                             concat(IFNULL(l.LeadNo,''),' - ',l.CustomerName,' (',l.Mobile,')') LeadText
                                      from loanapplication a join leadmaster l on l.LeadId=a.LeadId
                                      where a.ApplicationId=@Id and a.CompanyId=@CID", ("@Id", id), ("@CID", CID));
            if (Dt.Rows.Count == 0) return JsonFail("Application not found.");
            DataRow d = Dt.Rows[0];
            return Json(new
            {
                success = true,
                data = new
                {
                    ApplicationId = ToLong(d["ApplicationId"]),
                    LeadId = ToLong(d["LeadId"]),
                    LeadText = d["LeadText"].ToString(),
                    BankId = ToInt(d["BankId"]),
                    ApplicationNo = d["ApplicationNo"].ToString(),
                    LoginDate = d["LoginDate"].ToString(),
                    AppliedAmount = ToDec(d["AppliedAmount"]),
                    TenureMonths = ToInt(d["TenureMonths"]),
                    Status = d["Status"].ToString(),
                    Remarks = d["Remarks"].ToString()
                }
            });
        }

        [HttpPost]
        public IActionResult ApplicationSave(ApplicationModel m)
        {
            if (m.LeadId == 0) return JsonFail("Select a lead.");
            if (m.BankId == 0) return JsonFail("Select Bank / NBFC.");
            if (m.AppliedAmount <= 0) return JsonFail("Enter applied amount.");

            using (MySqlConnection con = OpenCon())
            {
                if (!Owns(con, "leadmaster", "LeadId", m.LeadId)) return JsonFail("Lead not found.");
                if (!Owns(con, "bankmaster", "BankId", m.BankId)) return JsonFail("Select a valid Bank / NBFC.");
                if (m.ApplicationId > 0 && !Owns(con, "loanapplication", "ApplicationId", m.ApplicationId)) return JsonFail("Application not found.");

                // Prevent logging the same lead twice with one lender while the earlier file is still open
                using (MySqlCommand cmd = new MySqlCommand(@"select count(*) from loanapplication where CompanyId=@CID and IsActive=1 and LeadId=@LeadId and BankId=@BankId
                                                            and ApplicationId<>@Id and Status in ('Logged','Under Process','Approved')", con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@LeadId", m.LeadId);
                    cmd.Parameters.AddWithValue("@BankId", m.BankId);
                    cmd.Parameters.AddWithValue("@Id", m.ApplicationId);
                    if (ToInt(cmd.ExecuteScalar()) > 0) return JsonFail("An open application already exists for this lead with the selected lender.");
                }

                string sql = m.ApplicationId == 0
                    ? @"insert into loanapplication (CompanyId, LeadId, BankId, ApplicationNo, LoginDate, AppliedAmount, TenureMonths, Status, Remarks, CreatedBy)
                        select @CID, LeadId, @BankId, @ApplicationNo, IFNULL(@LoginDate,CURDATE()), @AppliedAmount, @Tenure, @Status, @Remarks, @UID
                        from leadmaster where LeadId=@LeadId and CompanyId=@CID"
                    : @"update loanapplication set BankId=@BankId, ApplicationNo=@ApplicationNo, LoginDate=IFNULL(@LoginDate,LoginDate),
                               AppliedAmount=@AppliedAmount, TenureMonths=@Tenure, Status=if(Status in ('Logged','Under Process'), @Status, Status), Remarks=@Remarks
                        where ApplicationId=@Id and CompanyId=@CID";

                string status = m.Status == "Under Process" ? "Under Process" : "Logged";
                using (MySqlCommand cmd = new MySqlCommand(sql, con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@UID", UID);
                    cmd.Parameters.AddWithValue("@Id", m.ApplicationId);
                    cmd.Parameters.AddWithValue("@LeadId", m.LeadId);
                    cmd.Parameters.AddWithValue("@BankId", m.BankId);
                    cmd.Parameters.AddWithValue("@ApplicationNo", DbStr(m.ApplicationNo));
                    cmd.Parameters.AddWithValue("@LoginDate", DbDate(m.LoginDate));
                    cmd.Parameters.AddWithValue("@AppliedAmount", m.AppliedAmount);
                    cmd.Parameters.AddWithValue("@Tenure", m.TenureMonths == 0 ? DBNull.Value : m.TenureMonths);
                    cmd.Parameters.AddWithValue("@Status", status);
                    cmd.Parameters.AddWithValue("@Remarks", DbStr(m.Remarks));
                    if (cmd.ExecuteNonQuery() == 0) return JsonFail("Lead / application not found.");
                }

                if (m.ApplicationId == 0)
                {
                    string bank;
                    using (MySqlCommand cmd = new MySqlCommand("select BankName from bankmaster where BankId=@BankId and CompanyId=@CID", con))
                    {
                        cmd.Parameters.AddWithValue("@BankId", m.BankId);
                        cmd.Parameters.AddWithValue("@CID", CID);
                        bank = Convert.ToString(cmd.ExecuteScalar()) ?? "";
                    }
                    LogActivity(con, m.LeadId, "System", "File logged with " + bank, "Applied ₹" + m.AppliedAmount.ToString("N0") +
                                (string.IsNullOrWhiteSpace(m.ApplicationNo) ? "" : ", Ref " + m.ApplicationNo));
                    SetStage(con, m.LeadId, CrmStages.Application);
                }
            }
            return JsonOk(m.ApplicationId == 0 ? "Application logged." : "Application updated.");
        }

        [HttpPost]
        public IActionResult ApplicationWithdraw(long id)
        {
            using (MySqlConnection con = OpenCon())
            {
                long leadId = ToLong(GetTable("select LeadId from loanapplication where ApplicationId=@Id and CompanyId=@CID", ("@Id", id), ("@CID", CID)).Rows.Cast<DataRow>().Select(r => r[0]).FirstOrDefault());
                if (leadId == 0) return JsonFail("Application not found.");
                using (MySqlCommand cmd = new MySqlCommand("update loanapplication set Status='Withdrawn' where ApplicationId=@Id and CompanyId=@CID and Status in ('Logged','Under Process')", con))
                {
                    cmd.Parameters.AddWithValue("@Id", id);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    if (cmd.ExecuteNonQuery() == 0) return JsonFail("Only Logged / Under Process applications can be withdrawn.");
                }
                LogActivity(con, leadId, "System", "Application withdrawn");
            }
            return JsonOk("Application withdrawn.");
        }
    }
}
