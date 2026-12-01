using System.Data;
using Microsoft.AspNetCore.Mvc;
using ScriptCRMApp.Models;

namespace ScriptCRMApp.Controllers
{
    public class DashboardController : BaseController
    {
        public IActionResult Index() => View();

        public IActionResult DashboardData()
        {
            // KPI tiles
            DataRow k = GetTable(@"select
                    (select count(*) from leadmaster where CompanyId=@CID and IsActive=1 and LeadDate>=DATE_FORMAT(CURDATE(),'%Y-%m-01')) LeadsThisMonth,
                    (select count(*) from leadmaster where CompanyId=@CID and IsActive=1 and Stage not in ('Disbursed','Rejected','Lost')) OpenLeads,
                    (select IFNULL(sum(RequiredAmount),0) from leadmaster where CompanyId=@CID and IsActive=1 and Stage not in ('Disbursed','Rejected','Lost')) PipelineValue,
                    (select count(*) from loanapplication where CompanyId=@CID and IsActive=1 and Status in ('Logged','Under Process')) PendingDecisions,
                    (select IFNULL(sum(DisbursedAmount),0) from loandisbursement where CompanyId=@CID and IsActive=1 and DisbursementDate>=DATE_FORMAT(CURDATE(),'%Y-%m-01')) DisbursedThisMonth,
                    (select IFNULL(sum(CommissionAmount),0) from loandisbursement where CompanyId=@CID and IsActive=1 and CommissionStatus='Pending') CommissionPending,
                    (select count(*) from leadmaster where CompanyId=@CID and IsActive=1 and Stage='Disbursed') Converted,
                    (select count(*) from leadmaster where CompanyId=@CID and IsActive=1) TotalLeads", ("@CID", CID)).Rows[0];

            // Pipeline funnel
            DataTable st = GetTable("select Stage, count(*) Cnt, IFNULL(sum(RequiredAmount),0) Amt from leadmaster where CompanyId=@CID and IsActive=1 group by Stage", ("@CID", CID));
            var funnel = CrmStages.All.Select(s =>
            {
                DataRow? r = st.Rows.Cast<DataRow>().FirstOrDefault(x => x["Stage"].ToString() == s);
                return new { Stage = s, Count = r == null ? 0 : ToLong(r["Cnt"]), Amount = r == null ? 0 : ToDec(r["Amt"]) };
            }).ToList();

            // Disbursement trend, last 6 months
            DataTable tr = GetTable(@"select DATE_FORMAT(DisbursementDate,'%Y-%m') Ym, IFNULL(sum(DisbursedAmount),0) Amt, count(*) Cnt
                                      from loandisbursement where CompanyId=@CID and IsActive=1
                                        and DisbursementDate >= DATE_SUB(DATE_FORMAT(CURDATE(),'%Y-%m-01'), INTERVAL 5 MONTH)
                                      group by Ym", ("@CID", CID));
            DateTime m0 = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-5);
            var trend = Enumerable.Range(0, 6).Select(i =>
            {
                DateTime m = m0.AddMonths(i);
                DataRow? r = tr.Rows.Cast<DataRow>().FirstOrDefault(x => x["Ym"].ToString() == m.ToString("yyyy-MM"));
                return new { Month = m.ToString("MMM yy"), Amount = r == null ? 0 : ToDec(r["Amt"]), Count = r == null ? 0 : ToLong(r["Cnt"]) };
            }).ToList();

            // Lead sources
            DataTable src = GetTable(@"select IFNULL(LeadSource,'Unknown') Src, count(*) Cnt from leadmaster where CompanyId=@CID and IsActive=1
                                       group by Src order by Cnt desc limit 6", ("@CID", CID));
            var sources = src.Rows.Cast<DataRow>().Select(r => new { Source = r["Src"].ToString(), Count = ToLong(r["Cnt"]) }).ToList();

            // Bank wise approvals
            DataTable bk = GetTable(@"select b.BankName, sum(a.Status in ('Approved','Disbursed')) Approved, sum(a.Status='Rejected') Rejected,
                                             sum(a.Status in ('Logged','Under Process')) Pending
                                      from loanapplication a join bankmaster b on b.BankId=a.BankId
                                      where a.CompanyId=@CID and a.IsActive=1 group by b.BankName order by count(*) desc limit 8", ("@CID", CID));
            var banks = bk.Rows.Cast<DataRow>().Select(r => new
            {
                BankName = r["BankName"].ToString(),
                Approved = ToLong(r["Approved"]),
                Rejected = ToLong(r["Rejected"]),
                Pending = ToLong(r["Pending"])
            }).ToList();

            // Follow-ups due (overdue + today)
            DataTable fu = GetTable(@"select l.LeadId, l.CustomerName, l.Mobile, l.Stage, DATE_FORMAT(l.NextFollowUp,'%d-%b %h:%i %p') Due,
                                             l.NextFollowUp < NOW() Overdue
                                      from leadmaster l where l.CompanyId=@CID and l.IsActive=1 and l.NextFollowUp is not null
                                        and l.NextFollowUp < DATE_ADD(CURDATE(), INTERVAL 1 DAY) and l.Stage not in ('Disbursed','Rejected','Lost')
                                      order by l.NextFollowUp limit 10", ("@CID", CID));
            var followUps = fu.Rows.Cast<DataRow>().Select(r => new
            {
                LeadId = ToLong(r["LeadId"]),
                CustomerName = r["CustomerName"].ToString(),
                Mobile = r["Mobile"].ToString(),
                Stage = r["Stage"].ToString(),
                Due = r["Due"].ToString(),
                Overdue = ToBool(r["Overdue"])
            }).ToList();

            // Recent activity feed
            DataTable ac = GetTable(@"select a.LeadId, l.CustomerName, a.ActivityType, IFNULL(a.Subject,'') Subject, IFNULL(u.UserName,'') UserName,
                                             DATE_FORMAT(a.CreatedOn,'%d-%b %h:%i %p') CreatedOn
                                      from leadactivity a join leadmaster l on l.LeadId=a.LeadId left join usermaster u on u.UserId=a.CreatedBy
                                      where a.CompanyId=@CID and l.IsActive=1 order by a.ActivityId desc limit 12", ("@CID", CID));
            var recent = ac.Rows.Cast<DataRow>().Select(r => new
            {
                LeadId = ToLong(r["LeadId"]),
                CustomerName = r["CustomerName"].ToString(),
                ActivityType = r["ActivityType"].ToString(),
                Subject = r["Subject"].ToString(),
                UserName = r["UserName"].ToString(),
                CreatedOn = r["CreatedOn"].ToString()
            }).ToList();

            long totalLeads = ToLong(k["TotalLeads"]);
            return Json(new
            {
                kpi = new
                {
                    LeadsThisMonth = ToLong(k["LeadsThisMonth"]),
                    OpenLeads = ToLong(k["OpenLeads"]),
                    PipelineValue = ToDec(k["PipelineValue"]),
                    PendingDecisions = ToLong(k["PendingDecisions"]),
                    DisbursedThisMonth = ToDec(k["DisbursedThisMonth"]),
                    CommissionPending = ToDec(k["CommissionPending"]),
                    ConversionRate = totalLeads == 0 ? 0 : Math.Round(ToLong(k["Converted"]) * 100m / totalLeads, 1)
                },
                funnel, trend, sources, banks, followUps, recent
            });
        }
    }
}
