using System.Data;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using ScriptCRMApp.Models;

namespace ScriptCRMApp.Controllers
{
    /// <summary>Dropdown sources (returns [{Id, Text}]).</summary>
    public class LookupController : BaseController
    {
        private IActionResult ToLookup(DataTable Dt)
        {
            List<LookupItem> list = new List<LookupItem>();
            for (int i = 0; i < Dt.Rows.Count; i++)
            {
                LookupItem r = new LookupItem();
                r.Id = Dt.Rows[i]["Id"].ToString()!;
                r.Text = Dt.Rows[i]["Text"].ToString()!;
                list.Add(r);
            }
            return Json(list);
        }

        public IActionResult LoanTypes() =>
            ToLookup(GetTable("select LoanTypeId Id, LoanTypeName Text from loantypemaster where CompanyId=@CID and IsActive=1 order by LoanTypeName", ("@CID", CID)));

        public IActionResult Banks() =>
            ToLookup(GetTable("select BankId Id, concat(BankName,' (',BankType,')') Text from bankmaster where CompanyId=@CID and IsActive=1 order by BankName", ("@CID", CID)));

        public IActionResult DocTypes() =>
            ToLookup(GetTable("select DocTypeId Id, concat(DocTypeName, if(IsMandatory=1,' *','')) Text from documenttypemaster where CompanyId=@CID and IsActive=1 order by IsMandatory desc, DocTypeName", ("@CID", CID)));

        public IActionResult Users() =>
            ToLookup(GetTable("select UserId Id, UserName Text from usermaster where CompanyId=@CID and IsActive=1 order by UserName", ("@CID", CID)));

        /// <summary>Searchable lead picker. Optional stage filter (comma separated).</summary>
        public IActionResult Leads(string? q, string? stages)
        {
            string sql = @"select LeadId Id, concat(IFNULL(LeadNo,''),' - ',CustomerName,' (',Mobile,')') Text
                           from leadmaster where CompanyId=@CID and IsActive=1";
            if (!string.IsNullOrWhiteSpace(q)) sql += " and (CustomerName like @Q or Mobile like @Q or LeadNo like @Q)";

            List<string> st = (stages ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            if (st.Count > 0) sql += " and Stage in (" + string.Join(",", st.Select((s, i) => "@S" + i)) + ")";
            sql += " order by LeadId desc limit 30";

            List<(string, object?)> prms = new List<(string, object?)> { ("@CID", CID), ("@Q", "%" + (q ?? "").Trim() + "%") };
            for (int i = 0; i < st.Count; i++) prms.Add(("@S" + i, st[i]));
            return ToLookup(GetTable(sql, prms.ToArray()));
        }

        /// <summary>Approved applications that can still be disbursed.</summary>
        public IActionResult ApprovedApplications(string? q)
        {
            string sql = @"select a.ApplicationId Id,
                                  concat(IFNULL(l.LeadNo,''),' - ',l.CustomerName,' | ',b.BankName,' | Sanctioned ',FORMAT(IFNULL(a.SanctionAmount,0),0)) Text
                           from loanapplication a
                           join leadmaster l on l.LeadId=a.LeadId
                           join bankmaster b on b.BankId=a.BankId
                           where a.CompanyId=@CID and a.IsActive=1 and a.Status in ('Approved','Disbursed')
                             and IFNULL(a.SanctionAmount,0) > IFNULL((select sum(d.DisbursedAmount) from loandisbursement d where d.ApplicationId=a.ApplicationId and d.IsActive=1),0)";
            if (!string.IsNullOrWhiteSpace(q)) sql += " and (l.CustomerName like @Q or l.LeadNo like @Q or b.BankName like @Q)";
            sql += " order by a.ApplicationId desc limit 30";
            return ToLookup(GetTable(sql, ("@CID", CID), ("@Q", "%" + (q ?? "").Trim() + "%")));
        }

        #region HR

        public IActionResult Departments() =>
            ToLookup(GetTable("select DepartmentId Id, DepartmentName Text from departmentmaster where CompanyId=@CID and IsActive=1 order by DepartmentName", ("@CID", CID)));

        public IActionResult Designations() =>
            ToLookup(GetTable("select DesignationId Id, DesignationName Text from designationmaster where CompanyId=@CID and IsActive=1 order by DesignationName", ("@CID", CID)));

        public IActionResult Units() =>
            ToLookup(GetTable("select UnitId Id, concat(UnitName, IFNULL(concat(' (',UnitCode,')'),'')) Text from unitmaster where CompanyId=@CID and IsActive=1 order by UnitName", ("@CID", CID)));

        public IActionResult Shifts() =>
            ToLookup(GetTable(@"select ShiftId Id, concat(ShiftName,' (',TIME_FORMAT(StartTime,'%h:%i %p'),' – ',TIME_FORMAT(EndTime,'%h:%i %p'),')') Text
                                from shiftmaster where CompanyId=@CID and IsActive=1 order by StartTime", ("@CID", CID)));

        /// <summary>Searchable employee picker (Active employees unless all=true).</summary>
        public IActionResult Employees(string? q, bool all = false)
        {
            string sql = @"select EmployeeId Id, concat(EmployeeName,' (',EmpCode,')', if(Status='Active','',concat(' – ',Status))) Text
                           from employeemaster where CompanyId=@CID and IsActive=1";
            if (!all) sql += " and Status='Active'";
            if (!string.IsNullOrWhiteSpace(q)) sql += " and (EmployeeName like @Q or EmpCode like @Q or Mobile like @Q)";
            sql += " order by EmployeeName limit 30";
            return ToLookup(GetTable(sql, ("@CID", CID), ("@Q", "%" + (q ?? "").Trim() + "%")));
        }

        #endregion

        public IActionResult Stages() =>
            Json(CrmStages.All.Select(s => new LookupItem { Id = s, Text = s }).ToList());
    }
}
