using System.Data;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using ScriptCRMApp.Models;

namespace ScriptCRMApp.Controllers
{
    /// <summary>Module 6: Loan Disbursement (+ commission receivable from lender)</summary>
    public class DisbursementController : BaseController
    {
        public IActionResult Index() => View();

        /// <summary>Entry page: new disbursement (optionally for an application) or edit one.</summary>
        public IActionResult Entry(long id = 0, long applicationId = 0)
        {
            if (id > 0 && GetRow("select 1 from loandisbursement where DisbursementId=@Id and CompanyId=@CID and IsActive=1", ("@Id", id), ("@CID", CID)) == null)
                return RedirectToAction("Index");   // not in this company
            ViewBag.Id = id;
            ViewBag.ApplicationId = applicationId;
            return View();
        }

        public IActionResult DisbursementGetData(long? leadId, string? commissionStatus, string? bankId, string? fromDate, string? toDate)
        {
            string sql = @"select d.DisbursementId, d.ApplicationId, d.LeadId, IFNULL(l.LeadNo,'') LeadNo, l.CustomerName, b.BankName,
                                  IFNULL(lt.LoanTypeName,'') LoanTypeName, DATE_FORMAT(d.DisbursementDate,'%d-%b-%Y') DisbursementDate,
                                  IFNULL(a.SanctionAmount,0) SanctionAmount, d.DisbursedAmount, d.DisbursementType, IFNULL(d.LoanAccountNo,'') LoanAccountNo,
                                  IFNULL(d.UtrNo,'') UtrNo, IFNULL(d.EmiAmount,0) EmiAmount, d.CommissionPct, d.CommissionAmount, d.CommissionStatus
                           from loandisbursement d
                           join loanapplication a on a.ApplicationId=d.ApplicationId
                           join leadmaster l on l.LeadId=d.LeadId
                           join bankmaster b on b.BankId=a.BankId
                           left join loantypemaster lt on lt.LoanTypeId=l.LoanTypeId
                           where d.CompanyId=@CID and d.IsActive=1";
            if (leadId.HasValue && leadId > 0) sql += " and d.LeadId=@LeadId";
            if (HasFilter(commissionStatus)) sql += " and d.CommissionStatus=@CommissionStatus";
            if (HasFilter(bankId)) sql += " and a.BankId=@BankId";
            if (DbDate(fromDate) != DBNull.Value) sql += " and d.DisbursementDate>=@FromDate";
            if (DbDate(toDate) != DBNull.Value) sql += " and d.DisbursementDate<=@ToDate";

            DataTable Dt = new DataTable();
            long total;
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.Parameters.AddWithValue("@LeadId", leadId ?? 0);
                cmd.Parameters.AddWithValue("@CommissionStatus", commissionStatus ?? "");
                cmd.Parameters.AddWithValue("@BankId", ToInt(bankId));
                cmd.Parameters.AddWithValue("@FromDate", DbDate(fromDate));
                cmd.Parameters.AddWithValue("@ToDate", DbDate(toDate));
                total = PrepareGrid(cmd, sql, new[] { "l.LeadNo", "l.CustomerName", "b.BankName", "d.LoanAccountNo", "d.UtrNo" }, "d.DisbursementDate desc, d.DisbursementId desc",
                                    new Dictionary<string, string> { { "DisbursementDate", "d.DisbursementDate" } });
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd))
                {
                    da.Fill(Dt);
                }
            }

            List<DisbursementRow> list = new List<DisbursementRow>();
            for (int i = 0; i < Dt.Rows.Count; i++)
            {
                DisbursementRow r = new DisbursementRow();
                r.DisbursementId = Convert.ToInt64(Dt.Rows[i]["DisbursementId"]);
                r.ApplicationId = Convert.ToInt64(Dt.Rows[i]["ApplicationId"]);
                r.LeadId = Convert.ToInt64(Dt.Rows[i]["LeadId"]);
                r.LeadNo = Dt.Rows[i]["LeadNo"].ToString()!;
                r.CustomerName = Dt.Rows[i]["CustomerName"].ToString()!;
                r.BankName = Dt.Rows[i]["BankName"].ToString()!;
                r.LoanTypeName = Dt.Rows[i]["LoanTypeName"].ToString()!;
                r.DisbursementDate = Dt.Rows[i]["DisbursementDate"].ToString()!;
                r.SanctionAmount = ToDec(Dt.Rows[i]["SanctionAmount"]);
                r.DisbursedAmount = ToDec(Dt.Rows[i]["DisbursedAmount"]);
                r.DisbursementType = Dt.Rows[i]["DisbursementType"].ToString()!;
                r.LoanAccountNo = Dt.Rows[i]["LoanAccountNo"].ToString()!;
                r.UtrNo = Dt.Rows[i]["UtrNo"].ToString()!;
                r.EmiAmount = ToDec(Dt.Rows[i]["EmiAmount"]);
                r.CommissionPct = ToDec(Dt.Rows[i]["CommissionPct"]);
                r.CommissionAmount = ToDec(Dt.Rows[i]["CommissionAmount"]);
                r.CommissionStatus = Dt.Rows[i]["CommissionStatus"].ToString()!;
                list.Add(r);
            }
            return GridJson(total, list);
        }

        public IActionResult Summary()
        {
            DataTable Dt = GetTable(@"select count(*) Cnt, IFNULL(sum(DisbursedAmount),0) Disbursed, IFNULL(sum(CommissionAmount),0) Commission,
                                             IFNULL(sum(if(CommissionStatus='Received',CommissionAmount,0)),0) Received,
                                             IFNULL(sum(if(DisbursementDate>=DATE_FORMAT(CURDATE(),'%Y-%m-01'),DisbursedAmount,0)),0) ThisMonth
                                      from loandisbursement where CompanyId=@CID and IsActive=1", ("@CID", CID));
            DataRow d = Dt.Rows[0];
            return Json(new
            {
                Count = ToLong(d["Cnt"]),
                Disbursed = ToDec(d["Disbursed"]),
                ThisMonth = ToDec(d["ThisMonth"]),
                Commission = ToDec(d["Commission"]),
                CommissionReceived = ToDec(d["Received"]),
                CommissionPending = ToDec(d["Commission"]) - ToDec(d["Received"])
            });
        }

        /// <summary>Defaults for the disbursement form: sanction, balance, EMI estimate, lender commission %.</summary>
        public IActionResult ApplicationInfo(long applicationId)
        {
            DataTable Dt = GetTable(@"select a.ApplicationId, IFNULL(a.SanctionAmount,0) SanctionAmount, IFNULL(a.Roi,0) Roi, IFNULL(a.TenureMonths,0) TenureMonths,
                                             b.BankName, b.CommissionPct, l.CustomerName, IFNULL(l.LeadNo,'') LeadNo,
                                             IFNULL((select sum(d.DisbursedAmount) from loandisbursement d where d.ApplicationId=a.ApplicationId and d.IsActive=1),0) AlreadyDisbursed
                                      from loanapplication a
                                      join bankmaster b on b.BankId=a.BankId
                                      join leadmaster l on l.LeadId=a.LeadId
                                      where a.ApplicationId=@Id and a.CompanyId=@CID", ("@Id", applicationId), ("@CID", CID));
            if (Dt.Rows.Count == 0) return JsonFail("Application not found.");
            DataRow d = Dt.Rows[0];
            decimal sanction = ToDec(d["SanctionAmount"]), roi = ToDec(d["Roi"]);
            int tenure = ToInt(d["TenureMonths"]);
            return Json(new
            {
                success = true,
                data = new
                {
                    SanctionAmount = sanction,
                    AlreadyDisbursed = ToDec(d["AlreadyDisbursed"]),
                    Balance = sanction - ToDec(d["AlreadyDisbursed"]),
                    Roi = roi,
                    TenureMonths = tenure,
                    EmiEstimate = CalcEmi(sanction, roi, tenure),
                    BankName = d["BankName"].ToString(),
                    CommissionPct = ToDec(d["CommissionPct"]),
                    Customer = d["LeadNo"] + " - " + d["CustomerName"]
                }
            });
        }

        private static decimal CalcEmi(decimal principal, decimal roi, int tenure)
        {
            if (principal <= 0 || tenure <= 0) return 0;
            if (roi <= 0) return Math.Round(principal / tenure, 0);
            double r = (double)roi / 12 / 100;
            double emi = (double)principal * r * Math.Pow(1 + r, tenure) / (Math.Pow(1 + r, tenure) - 1);
            return Math.Round((decimal)emi, 0);
        }

        [HttpPost]
        public IActionResult DisbursementSave(DisbursementModel m)
        {
            if (m.ApplicationId == 0) return JsonFail("Select an approved application.");
            if (m.DisbursedAmount <= 0) return JsonFail("Enter disbursed amount.");
            if (DbDate(m.DisbursementDate) == DBNull.Value) return JsonFail("Enter disbursement date.");

            using (MySqlConnection con = OpenCon())
            {
                long leadId;
                decimal sanction, already;
                string status;
                using (MySqlCommand cmd = new MySqlCommand(@"select a.LeadId, IFNULL(a.SanctionAmount,0), a.Status,
                                                                   IFNULL((select sum(d.DisbursedAmount) from loandisbursement d where d.ApplicationId=a.ApplicationId and d.IsActive=1 and d.DisbursementId<>@DId),0)
                                                            from loanapplication a where a.ApplicationId=@Id and a.CompanyId=@CID and a.IsActive=1", con))
                {
                    cmd.Parameters.AddWithValue("@Id", m.ApplicationId);
                    cmd.Parameters.AddWithValue("@DId", m.DisbursementId);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    using (MySqlDataReader rd = cmd.ExecuteReader())
                    {
                        if (!rd.Read()) return JsonFail("Application not found.");
                        leadId = rd.GetInt64(0);
                        sanction = rd.GetDecimal(1);
                        status = rd.GetString(2);
                        already = rd.GetDecimal(3);
                    }
                }
                if (status != "Approved" && status != "Disbursed") return JsonFail("Only approved applications can be disbursed.");
                if (m.DisbursementId > 0)
                {
                    using (MySqlCommand cmd = new MySqlCommand("select count(*) from loandisbursement where DisbursementId=@DId and ApplicationId=@Id and CompanyId=@CID and IsActive=1", con))
                    {
                        cmd.Parameters.AddWithValue("@DId", m.DisbursementId);
                        cmd.Parameters.AddWithValue("@Id", m.ApplicationId);
                        cmd.Parameters.AddWithValue("@CID", CID);
                        if (ToInt(cmd.ExecuteScalar()) == 0) return JsonFail("Disbursement not found.");
                    }
                }
                if (already + m.DisbursedAmount > sanction)
                    return JsonFail($"Total disbursement (₹{already + m.DisbursedAmount:N0}) exceeds sanctioned amount (₹{sanction:N0}).");

                decimal commission = m.CommissionAmount > 0 ? m.CommissionAmount : Math.Round(m.DisbursedAmount * m.CommissionPct / 100m, 2);
                string type = already + m.DisbursedAmount < sanction ? "Partial" : "Full";

                string sql = m.DisbursementId == 0
                    ? @"insert into loandisbursement (CompanyId, ApplicationId, LeadId, DisbursementDate, DisbursedAmount, DisbursementType, LoanAccountNo, UtrNo,
                                                     EmiAmount, EmiStartDate, CommissionPct, CommissionAmount, CommissionStatus, Remarks, CreatedBy)
                        values (@CID, @AppId, @LeadId, @Date, @Amount, @Type, @LoanAc, @Utr, @Emi, @EmiStart, @CommPct, @Comm, @CommStatus, @Remarks, @UID)"
                    : @"update loandisbursement set DisbursementDate=@Date, DisbursedAmount=@Amount, DisbursementType=@Type, LoanAccountNo=@LoanAc, UtrNo=@Utr,
                               EmiAmount=@Emi, EmiStartDate=@EmiStart, CommissionPct=@CommPct, CommissionAmount=@Comm, CommissionStatus=@CommStatus, Remarks=@Remarks
                        where DisbursementId=@DId and CompanyId=@CID";
                using (MySqlCommand cmd = new MySqlCommand(sql, con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@UID", UID);
                    cmd.Parameters.AddWithValue("@DId", m.DisbursementId);
                    cmd.Parameters.AddWithValue("@AppId", m.ApplicationId);
                    cmd.Parameters.AddWithValue("@LeadId", leadId);
                    cmd.Parameters.AddWithValue("@Date", DbDate(m.DisbursementDate));
                    cmd.Parameters.AddWithValue("@Amount", m.DisbursedAmount);
                    cmd.Parameters.AddWithValue("@Type", type);
                    cmd.Parameters.AddWithValue("@LoanAc", DbStr(m.LoanAccountNo));
                    cmd.Parameters.AddWithValue("@Utr", DbStr(m.UtrNo));
                    cmd.Parameters.AddWithValue("@Emi", m.EmiAmount == 0 ? DBNull.Value : m.EmiAmount);
                    cmd.Parameters.AddWithValue("@EmiStart", DbDate(m.EmiStartDate));
                    cmd.Parameters.AddWithValue("@CommPct", m.CommissionPct);
                    cmd.Parameters.AddWithValue("@Comm", commission);
                    cmd.Parameters.AddWithValue("@CommStatus", m.CommissionStatus == "Received" ? "Received" : "Pending");
                    cmd.Parameters.AddWithValue("@Remarks", DbStr(m.Remarks));
                    cmd.ExecuteNonQuery();
                }

                using (MySqlCommand cmd = new MySqlCommand("update loanapplication set Status=@Status where ApplicationId=@Id and CompanyId=@CID", con))
                {
                    cmd.Parameters.AddWithValue("@Status", type == "Full" ? "Disbursed" : "Approved");
                    cmd.Parameters.AddWithValue("@Id", m.ApplicationId);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.ExecuteNonQuery();
                }

                if (m.DisbursementId == 0)
                {
                    LogActivity(con, leadId, "System", type + " disbursement ₹" + m.DisbursedAmount.ToString("N0"),
                                "Loan A/c " + (m.LoanAccountNo ?? "-") + ", UTR " + (m.UtrNo ?? "-"));
                    SetStage(con, leadId, CrmStages.Disbursed);
                }
            }
            return JsonOk("Disbursement saved.");
        }

        public IActionResult DisbursementGet(long id)
        {
            DataTable Dt = GetTable(@"select d.*, DATE_FORMAT(d.DisbursementDate,'%Y-%m-%d') DDate, DATE_FORMAT(d.EmiStartDate,'%Y-%m-%d') EDate
                                      from loandisbursement d where d.DisbursementId=@Id and d.CompanyId=@CID and d.IsActive=1", ("@Id", id), ("@CID", CID));
            if (Dt.Rows.Count == 0) return JsonFail("Disbursement not found.");
            DataRow d = Dt.Rows[0];
            DisbursementModel m = new DisbursementModel();
            m.DisbursementId = ToLong(d["DisbursementId"]);
            m.ApplicationId = ToLong(d["ApplicationId"]);
            m.DisbursementDate = d["DDate"].ToString();
            m.DisbursedAmount = ToDec(d["DisbursedAmount"]);
            m.DisbursementType = d["DisbursementType"].ToString();
            m.LoanAccountNo = d["LoanAccountNo"].ToString();
            m.UtrNo = d["UtrNo"].ToString();
            m.EmiAmount = ToDec(d["EmiAmount"]);
            m.EmiStartDate = d["EDate"].ToString();
            m.CommissionPct = ToDec(d["CommissionPct"]);
            m.CommissionAmount = ToDec(d["CommissionAmount"]);
            m.CommissionStatus = d["CommissionStatus"].ToString();
            m.Remarks = d["Remarks"].ToString();
            return Json(new { success = true, data = m });
        }

        [HttpPost]
        public IActionResult CommissionReceived(long id)
        {
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("update loandisbursement set CommissionStatus='Received' where DisbursementId=@Id and CompanyId=@CID", con))
            {
                cmd.Parameters.AddWithValue("@Id", id);
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.ExecuteNonQuery();
            }
            return JsonOk("Commission marked as received.");
        }
    }
}
