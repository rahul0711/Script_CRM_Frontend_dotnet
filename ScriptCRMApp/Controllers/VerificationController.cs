using System.Data;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using ScriptCRMApp.Models;

namespace ScriptCRMApp.Controllers
{
    /// <summary>Module 2: Customer Verification &amp; Eligibility</summary>
    public class VerificationController : BaseController
    {
        public IActionResult Index() => View();

        /// <summary>Entry page: verify a lead (picker when leadId=0).</summary>
        public IActionResult Entry(long leadId = 0)
        {
            ViewBag.LeadId = leadId;
            ViewBag.LeadText = LeadText(leadId);
            return View();
        }

        public IActionResult VerificationGetData(string? status)
        {
            string sql = @"select l.LeadId, IFNULL(l.LeadNo,'') LeadNo, l.CustomerName, l.Mobile, IFNULL(lt.LoanTypeName,'') LoanTypeName,
                                  l.RequiredAmount, l.Stage, IFNULL(v.PanNo,'') PanNo, IFNULL(v.CibilScore,0) CibilScore,
                                  IFNULL(v.EligibleAmount,0) EligibleAmount, IFNULL(v.FoirPct,0) FoirPct,
                                  IFNULL(v.EligibilityStatus,'Pending') EligibilityStatus,
                                  IFNULL(DATE_FORMAT(v.VerifiedOn,'%d-%b-%Y'),'') VerifiedOn
                           from leadmaster l
                           left join leadverification v on v.LeadId=l.LeadId
                           left join loantypemaster lt on lt.LoanTypeId=l.LoanTypeId
                           where l.CompanyId=@CID and l.IsActive=1 and l.Stage not in ('Lost')";
            if (HasFilter(status)) sql += " and IFNULL(v.EligibilityStatus,'Pending')=@Status";

            DataTable Dt = new DataTable();
            long total;
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.Parameters.AddWithValue("@Status", status ?? "");
                total = PrepareGrid(cmd, sql, new[] { "l.LeadNo", "l.CustomerName", "l.Mobile", "v.PanNo" },
                                    "field(IFNULL(v.EligibilityStatus,'Pending'),'Pending','Eligible','Not Eligible'), l.LeadId desc",
                                    new Dictionary<string, string> { { "VerifiedOn", "v.VerifiedOn" } });
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd))
                {
                    da.Fill(Dt);
                }
            }

            List<VerificationRow> list = new List<VerificationRow>();
            for (int i = 0; i < Dt.Rows.Count; i++)
            {
                VerificationRow r = new VerificationRow();
                r.LeadId = Convert.ToInt64(Dt.Rows[i]["LeadId"]);
                r.LeadNo = Dt.Rows[i]["LeadNo"].ToString()!;
                r.CustomerName = Dt.Rows[i]["CustomerName"].ToString()!;
                r.Mobile = Dt.Rows[i]["Mobile"].ToString()!;
                r.LoanTypeName = Dt.Rows[i]["LoanTypeName"].ToString()!;
                r.RequiredAmount = ToDec(Dt.Rows[i]["RequiredAmount"]);
                r.Stage = Dt.Rows[i]["Stage"].ToString()!;
                r.PanNo = Dt.Rows[i]["PanNo"].ToString()!;
                r.CibilScore = ToInt(Dt.Rows[i]["CibilScore"]);
                r.EligibleAmount = ToDec(Dt.Rows[i]["EligibleAmount"]);
                r.FoirPct = ToDec(Dt.Rows[i]["FoirPct"]);
                r.EligibilityStatus = Dt.Rows[i]["EligibilityStatus"].ToString()!;
                r.VerifiedOn = Dt.Rows[i]["VerifiedOn"].ToString()!;
                list.Add(r);
            }
            return GridJson(total, list);
        }

        /// <summary>Verification of a lead; falls back to the lead's own income/tenure when not yet verified.</summary>
        public IActionResult VerificationGet(long leadId)
        {
            DataTable Dt = GetTable(@"select l.LeadId, l.MonthlyIncome LeadIncome, IFNULL(l.TenureMonths,0) LeadTenure, v.*, IFNULL(u.UserName,'') VerifiedByName
                                      from leadmaster l
                                      left join leadverification v on v.LeadId=l.LeadId
                                      left join usermaster u on u.UserId=v.VerifiedBy
                                      where l.LeadId=@LeadId and l.CompanyId=@CID", ("@LeadId", leadId), ("@CID", CID));
            if (Dt.Rows.Count == 0) return JsonFail("Lead not found.");
            DataRow d = Dt.Rows[0];
            bool exists = d["VerificationId"] != DBNull.Value;

            VerificationModel m = new VerificationModel();
            m.LeadId = leadId;
            m.PanNo = d["PanNo"].ToString();
            m.PanVerified = ToBool(d["PanVerified"]);
            m.AadhaarLast4 = d["AadhaarLast4"].ToString();
            m.AadhaarVerified = ToBool(d["AadhaarVerified"]);
            m.AddressVerified = ToBool(d["AddressVerified"]);
            m.EmploymentVerified = ToBool(d["EmploymentVerified"]);
            m.CibilScore = ToInt(d["CibilScore"]);
            m.MonthlyIncome = exists ? ToDec(d["MonthlyIncome"]) : ToDec(d["LeadIncome"]);
            m.ExistingEmi = ToDec(d["ExistingEmi"]);
            m.FoirPct = exists ? ToDec(d["FoirPct"]) : 50;
            m.RoiAssumed = exists ? ToDec(d["RoiAssumed"]) : 10.5m;
            m.TenureMonths = exists ? ToInt(d["TenureMonths"]) : (ToInt(d["LeadTenure"]) == 0 ? 60 : ToInt(d["LeadTenure"]));
            m.EligibleAmount = ToDec(d["EligibleAmount"]);
            m.EligibilityStatus = exists ? d["EligibilityStatus"].ToString() : "Pending";
            m.Remarks = d["Remarks"].ToString();
            m.VerifiedByName = d["VerifiedByName"].ToString();
            m.VerifiedOn = d["VerifiedOn"] == DBNull.Value ? "" : Convert.ToDateTime(d["VerifiedOn"]).ToString("dd-MMM-yyyy hh:mm tt");
            return Json(new { success = true, data = m });
        }

        /// <summary>Loan amount whose EMI fits in (income x FOIR% - existing EMIs) for the given ROI/tenure.</summary>
        public static decimal CalcEligibleAmount(decimal income, decimal existingEmi, decimal foirPct, decimal roi, int tenure)
        {
            decimal emiCapacity = income * foirPct / 100m - existingEmi;
            if (emiCapacity <= 0 || tenure <= 0) return 0;
            if (roi <= 0) return Math.Round(emiCapacity * tenure, 0);
            double r = (double)roi / 12 / 100;
            double factor = (Math.Pow(1 + r, tenure) - 1) / (r * Math.Pow(1 + r, tenure));
            return Math.Round(emiCapacity * (decimal)factor, 0);
        }

        [HttpPost]
        public IActionResult VerificationSave(VerificationModel m)
        {
            if (m.LeadId == 0) return JsonFail("Select a lead.");
            string pan = (m.PanNo ?? "").Trim().ToUpper();
            if (pan != "" && !System.Text.RegularExpressions.Regex.IsMatch(pan, "^[A-Z]{5}[0-9]{4}[A-Z]$")) return JsonFail("Invalid PAN format (e.g. ABCDE1234F).");
            string aad = (m.AadhaarLast4 ?? "").Trim();
            if (aad != "" && !System.Text.RegularExpressions.Regex.IsMatch(aad, "^[0-9]{4}$")) return JsonFail("Enter last 4 digits of Aadhaar only.");
            if (m.CibilScore != 0 && (m.CibilScore < 300 || m.CibilScore > 900)) return JsonFail("CIBIL score must be between 300 and 900.");
            if (m.FoirPct < 0 || m.FoirPct > 100) return JsonFail("FOIR must be between 0 and 100.");

            m.EligibleAmount = CalcEligibleAmount(m.MonthlyIncome, m.ExistingEmi, m.FoirPct, m.RoiAssumed, m.TenureMonths);
            string[] allowed = { "Pending", "Eligible", "Not Eligible" };
            string status = allowed.Contains(m.EligibilityStatus) ? m.EligibilityStatus! : "Pending";

            using (MySqlConnection con = OpenCon())
            {
                // leadverification is one row per lead (unique key) – never let another company's lead be overwritten
                if (!Owns(con, "leadmaster", "LeadId", m.LeadId)) return JsonFail("Lead not found.");
                using (MySqlCommand cmd = new MySqlCommand(@"insert into leadverification
                        (CompanyId, LeadId, PanNo, PanVerified, AadhaarLast4, AadhaarVerified, AddressVerified, EmploymentVerified, CibilScore,
                         MonthlyIncome, ExistingEmi, FoirPct, RoiAssumed, TenureMonths, EligibleAmount, EligibilityStatus, Remarks, VerifiedBy, VerifiedOn)
                        values (@CID, @LeadId, @PanNo, @PanVerified, @Aadhaar, @AadhaarVerified, @AddressVerified, @EmploymentVerified, @Cibil,
                         @Income, @ExistingEmi, @Foir, @Roi, @Tenure, @Eligible, @Status, @Remarks, @UID, now())
                        on duplicate key update PanNo=@PanNo, PanVerified=@PanVerified, AadhaarLast4=@Aadhaar, AadhaarVerified=@AadhaarVerified,
                         AddressVerified=@AddressVerified, EmploymentVerified=@EmploymentVerified, CibilScore=@Cibil, MonthlyIncome=@Income,
                         ExistingEmi=@ExistingEmi, FoirPct=@Foir, RoiAssumed=@Roi, TenureMonths=@Tenure, EligibleAmount=@Eligible,
                         EligibilityStatus=@Status, Remarks=@Remarks, VerifiedBy=@UID, VerifiedOn=now()", con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@LeadId", m.LeadId);
                    cmd.Parameters.AddWithValue("@PanNo", DbStr(pan));
                    cmd.Parameters.AddWithValue("@PanVerified", m.PanVerified);
                    cmd.Parameters.AddWithValue("@Aadhaar", DbStr(aad));
                    cmd.Parameters.AddWithValue("@AadhaarVerified", m.AadhaarVerified);
                    cmd.Parameters.AddWithValue("@AddressVerified", m.AddressVerified);
                    cmd.Parameters.AddWithValue("@EmploymentVerified", m.EmploymentVerified);
                    cmd.Parameters.AddWithValue("@Cibil", m.CibilScore == 0 ? DBNull.Value : m.CibilScore);
                    cmd.Parameters.AddWithValue("@Income", m.MonthlyIncome);
                    cmd.Parameters.AddWithValue("@ExistingEmi", m.ExistingEmi);
                    cmd.Parameters.AddWithValue("@Foir", m.FoirPct);
                    cmd.Parameters.AddWithValue("@Roi", m.RoiAssumed);
                    cmd.Parameters.AddWithValue("@Tenure", m.TenureMonths == 0 ? DBNull.Value : m.TenureMonths);
                    cmd.Parameters.AddWithValue("@Eligible", m.EligibleAmount);
                    cmd.Parameters.AddWithValue("@Status", status);
                    cmd.Parameters.AddWithValue("@Remarks", DbStr(m.Remarks));
                    cmd.Parameters.AddWithValue("@UID", UID);
                    cmd.ExecuteNonQuery();
                }

                LogActivity(con, m.LeadId, "System", "Verification updated: " + status,
                            $"CIBIL {(m.CibilScore == 0 ? "-" : m.CibilScore.ToString())}, Eligible amount ₹{m.EligibleAmount:N0}");
                SetStage(con, m.LeadId, status == "Eligible" ? CrmStages.Documents : CrmStages.Verification);
            }
            return JsonOk("Verification saved. Eligible amount ₹" + m.EligibleAmount.ToString("N0"), m.EligibleAmount);
        }
    }
}
