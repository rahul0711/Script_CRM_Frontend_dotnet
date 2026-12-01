using System.Data;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using ScriptCRMApp.Models;

namespace ScriptCRMApp.Controllers
{
    /// <summary>Masters: Bank/NBFC, Loan Type, Document Type, Users</summary>
    public class MasterController : BaseController
    {
        public IActionResult Bank() => View();
        public IActionResult LoanType() => View();
        public IActionResult DocType() => View();
        public IActionResult Users() => View();

        #region Entry pages (add / edit)

        /// <summary>Shows the entry page; for an edit, loads the record into ViewBag.Data (redirects to the list if missing).</summary>
        private IActionResult EntryPage(long id, string listAction, string sql)
        {
            ViewBag.Id = id;
            if (id > 0)
            {
                ViewBag.Data = GetRow(sql, ("@Id", id), ("@CID", CID));
                if (ViewBag.Data == null) return RedirectToAction(listAction);
            }
            return View();
        }

        public IActionResult BankEntry(long id = 0) => EntryPage(id, "Bank",
            "select BankId, BankName, BankType, ContactPerson, ContactMobile, ContactEmail, CommissionPct from bankmaster where BankId=@Id and CompanyId=@CID and IsActive=1");

        public IActionResult LoanTypeEntry(long id = 0) => EntryPage(id, "LoanType",
            "select LoanTypeId, LoanTypeName from loantypemaster where LoanTypeId=@Id and CompanyId=@CID and IsActive=1");

        public IActionResult DocTypeEntry(long id = 0) => EntryPage(id, "DocType",
            "select DocTypeId, DocTypeName, IsMandatory from documenttypemaster where DocTypeId=@Id and CompanyId=@CID and IsActive=1");

        public IActionResult UserEntry(long id = 0) => EntryPage(id, "Users",
            "select UserId, UserName, LoginId, Role, Mobile, Email, IsActive from usermaster where UserId=@Id and CompanyId=@CID");

        #endregion

        private IActionResult SoftDelete(string table, string key, long id)
        {
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand($"update {table} set IsActive=0 where {key}=@Id and CompanyId=@CID", con))
            {
                cmd.Parameters.AddWithValue("@Id", id);
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.ExecuteNonQuery();
            }
            return JsonOk("Record deleted.");
        }

        private bool Exists(MySqlConnection con, string table, string key, string nameCol, string name, long id)
        {
            using (MySqlCommand cmd = new MySqlCommand($"select count(*) from {table} where CompanyId=@CID and IsActive=1 and {nameCol}=@Name and {key}<>@Id", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.Parameters.AddWithValue("@Name", name.Trim());
                cmd.Parameters.AddWithValue("@Id", id);
                return ToInt(cmd.ExecuteScalar()) > 0;
            }
        }

        #region Bank / NBFC

        public IActionResult BankGetData()
        {
            string sql = @"select b.BankId, b.BankName, b.BankType, IFNULL(b.ContactPerson,'') ContactPerson, IFNULL(b.ContactMobile,'') ContactMobile,
                                  IFNULL(b.ContactEmail,'') ContactEmail, b.CommissionPct,
                                  (select count(*) from loanapplication a where a.BankId=b.BankId and a.IsActive=1) ApplicationCount
                           from bankmaster b where b.CompanyId=@CID and b.IsActive=1";
            DataTable Dt = new DataTable();
            long total;
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                total = PrepareGrid(cmd, sql, new[] { "b.BankName", "b.BankType", "b.ContactPerson" }, "b.BankName");
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd))
                {
                    da.Fill(Dt);
                }
            }
            List<BankRow> list = new List<BankRow>();
            for (int i = 0; i < Dt.Rows.Count; i++)
            {
                BankRow r = new BankRow();
                r.BankId = ToInt(Dt.Rows[i]["BankId"]);
                r.BankName = Dt.Rows[i]["BankName"].ToString()!;
                r.BankType = Dt.Rows[i]["BankType"].ToString()!;
                r.ContactPerson = Dt.Rows[i]["ContactPerson"].ToString()!;
                r.ContactMobile = Dt.Rows[i]["ContactMobile"].ToString()!;
                r.ContactEmail = Dt.Rows[i]["ContactEmail"].ToString()!;
                r.CommissionPct = ToDec(Dt.Rows[i]["CommissionPct"]);
                r.ApplicationCount = ToLong(Dt.Rows[i]["ApplicationCount"]);
                list.Add(r);
            }
            return GridJson(total, list);
        }

        [HttpPost]
        public IActionResult BankSave(BankRow m)
        {
            if (string.IsNullOrWhiteSpace(m.BankName)) return JsonFail("Enter bank / NBFC name.");
            if (m.CommissionPct < 0 || m.CommissionPct > 10) return JsonFail("Commission % must be between 0 and 10.");
            using (MySqlConnection con = OpenCon())
            {
                if (m.BankId > 0 && !Owns(con, "bankmaster", "BankId", m.BankId)) return JsonFail("Record not found.");
                if (Exists(con, "bankmaster", "BankId", "BankName", m.BankName, m.BankId)) return JsonFail("Bank already exists.");
                string sql = m.BankId == 0
                    ? "insert into bankmaster (CompanyId, BankName, BankType, ContactPerson, ContactMobile, ContactEmail, CommissionPct) values (@CID, @Name, @Type, @Person, @Mobile, @Email, @Pct)"
                    : "update bankmaster set BankName=@Name, BankType=@Type, ContactPerson=@Person, ContactMobile=@Mobile, ContactEmail=@Email, CommissionPct=@Pct where BankId=@Id and CompanyId=@CID";
                using (MySqlCommand cmd = new MySqlCommand(sql, con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@Id", m.BankId);
                    cmd.Parameters.AddWithValue("@Name", m.BankName.Trim());
                    cmd.Parameters.AddWithValue("@Type", m.BankType == "NBFC" ? "NBFC" : "Bank");
                    cmd.Parameters.AddWithValue("@Person", DbStr(m.ContactPerson));
                    cmd.Parameters.AddWithValue("@Mobile", DbStr(m.ContactMobile));
                    cmd.Parameters.AddWithValue("@Email", DbStr(m.ContactEmail));
                    cmd.Parameters.AddWithValue("@Pct", m.CommissionPct);
                    cmd.ExecuteNonQuery();
                }
            }
            return JsonOk("Bank saved.");
        }

        [HttpPost] public IActionResult BankDelete(long id) => SoftDelete("bankmaster", "BankId", id);

        #endregion

        #region Loan Type

        public IActionResult LoanTypeGetData()
        {
            string sql = @"select t.LoanTypeId, t.LoanTypeName, (select count(*) from leadmaster l where l.LoanTypeId=t.LoanTypeId and l.IsActive=1) LeadCount
                           from loantypemaster t where t.CompanyId=@CID and t.IsActive=1";
            DataTable Dt = new DataTable();
            long total;
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                total = PrepareGrid(cmd, sql, new[] { "t.LoanTypeName" }, "t.LoanTypeName");
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd))
                {
                    da.Fill(Dt);
                }
            }
            List<LoanTypeRow> list = new List<LoanTypeRow>();
            for (int i = 0; i < Dt.Rows.Count; i++)
            {
                LoanTypeRow r = new LoanTypeRow();
                r.LoanTypeId = ToInt(Dt.Rows[i]["LoanTypeId"]);
                r.LoanTypeName = Dt.Rows[i]["LoanTypeName"].ToString()!;
                r.LeadCount = ToLong(Dt.Rows[i]["LeadCount"]);
                list.Add(r);
            }
            return GridJson(total, list);
        }

        [HttpPost]
        public IActionResult LoanTypeSave(LoanTypeRow m)
        {
            if (string.IsNullOrWhiteSpace(m.LoanTypeName)) return JsonFail("Enter loan type.");
            using (MySqlConnection con = OpenCon())
            {
                if (m.LoanTypeId > 0 && !Owns(con, "loantypemaster", "LoanTypeId", m.LoanTypeId)) return JsonFail("Record not found.");
                if (Exists(con, "loantypemaster", "LoanTypeId", "LoanTypeName", m.LoanTypeName, m.LoanTypeId)) return JsonFail("Loan type already exists.");
                string sql = m.LoanTypeId == 0
                    ? "insert into loantypemaster (CompanyId, LoanTypeName) values (@CID, @Name)"
                    : "update loantypemaster set LoanTypeName=@Name where LoanTypeId=@Id and CompanyId=@CID";
                using (MySqlCommand cmd = new MySqlCommand(sql, con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@Id", m.LoanTypeId);
                    cmd.Parameters.AddWithValue("@Name", m.LoanTypeName.Trim());
                    cmd.ExecuteNonQuery();
                }
            }
            return JsonOk("Loan type saved.");
        }

        [HttpPost] public IActionResult LoanTypeDelete(long id) => SoftDelete("loantypemaster", "LoanTypeId", id);

        #endregion

        #region Document Type

        public IActionResult DocTypeGetData()
        {
            string sql = "select DocTypeId, DocTypeName, IsMandatory from documenttypemaster where CompanyId=@CID and IsActive=1";
            DataTable Dt = new DataTable();
            long total;
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                total = PrepareGrid(cmd, sql, new[] { "DocTypeName" }, "IsMandatory desc, DocTypeName");
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd))
                {
                    da.Fill(Dt);
                }
            }
            List<DocTypeRow> list = new List<DocTypeRow>();
            for (int i = 0; i < Dt.Rows.Count; i++)
            {
                DocTypeRow r = new DocTypeRow();
                r.DocTypeId = ToInt(Dt.Rows[i]["DocTypeId"]);
                r.DocTypeName = Dt.Rows[i]["DocTypeName"].ToString()!;
                r.IsMandatory = ToBool(Dt.Rows[i]["IsMandatory"]);
                list.Add(r);
            }
            return GridJson(total, list);
        }

        [HttpPost]
        public IActionResult DocTypeSave(DocTypeRow m)
        {
            if (string.IsNullOrWhiteSpace(m.DocTypeName)) return JsonFail("Enter document type.");
            using (MySqlConnection con = OpenCon())
            {
                if (m.DocTypeId > 0 && !Owns(con, "documenttypemaster", "DocTypeId", m.DocTypeId)) return JsonFail("Record not found.");
                if (Exists(con, "documenttypemaster", "DocTypeId", "DocTypeName", m.DocTypeName, m.DocTypeId)) return JsonFail("Document type already exists.");
                string sql = m.DocTypeId == 0
                    ? "insert into documenttypemaster (CompanyId, DocTypeName, IsMandatory) values (@CID, @Name, @Mandatory)"
                    : "update documenttypemaster set DocTypeName=@Name, IsMandatory=@Mandatory where DocTypeId=@Id and CompanyId=@CID";
                using (MySqlCommand cmd = new MySqlCommand(sql, con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@Id", m.DocTypeId);
                    cmd.Parameters.AddWithValue("@Name", m.DocTypeName.Trim());
                    cmd.Parameters.AddWithValue("@Mandatory", m.IsMandatory);
                    cmd.ExecuteNonQuery();
                }
            }
            return JsonOk("Document type saved.");
        }

        [HttpPost] public IActionResult DocTypeDelete(long id) => SoftDelete("documenttypemaster", "DocTypeId", id);

        #endregion

        #region Users

        public IActionResult UserGetData()
        {
            string sql = "select UserId, UserName, LoginId, Role, IFNULL(Mobile,'') Mobile, IFNULL(Email,'') Email, IsActive from usermaster where CompanyId=@CID";
            DataTable Dt = new DataTable();
            long total;
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                total = PrepareGrid(cmd, sql, new[] { "UserName", "LoginId", "Role", "Mobile" }, "IsActive desc, UserName");
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd))
                {
                    da.Fill(Dt);
                }
            }
            List<UserRow> list = new List<UserRow>();
            for (int i = 0; i < Dt.Rows.Count; i++)
            {
                UserRow r = new UserRow();
                r.UserId = ToInt(Dt.Rows[i]["UserId"]);
                r.UserName = Dt.Rows[i]["UserName"].ToString()!;
                r.LoginId = Dt.Rows[i]["LoginId"].ToString()!;
                r.Role = Dt.Rows[i]["Role"].ToString()!;
                r.Mobile = Dt.Rows[i]["Mobile"].ToString()!;
                r.Email = Dt.Rows[i]["Email"].ToString()!;
                r.IsActive = ToBool(Dt.Rows[i]["IsActive"]);
                list.Add(r);
            }
            return GridJson(total, list);
        }

        [HttpPost]
        public IActionResult UserSave(UserRow m, string? password)
        {
            if (UserRole != "Admin") return JsonFail("Only Admin can manage users.");
            if (string.IsNullOrWhiteSpace(m.UserName) || string.IsNullOrWhiteSpace(m.LoginId)) return JsonFail("Enter name and login id.");
            if (m.UserId == 0 && (password ?? "").Length < 6) return JsonFail("Password must be at least 6 characters.");
            if (m.UserId != 0 && !string.IsNullOrEmpty(password) && password.Length < 6) return JsonFail("Password must be at least 6 characters.");
            string[] roles = { "Admin", "Manager", "Executive" };
            if (!roles.Contains(m.Role)) return JsonFail("Select role.");

            using (MySqlConnection con = OpenCon())
            {
                if (m.UserId > 0 && !Owns(con, "usermaster", "UserId", m.UserId, activeOnly: false)) return JsonFail("User not found.");
                // Usernames are unique across ALL companies: login is by username only, and it decides the company
                using (MySqlCommand cmd = new MySqlCommand("select count(*) from usermaster where LoginId=@LoginId and UserId<>@Id", con))
                {
                    cmd.Parameters.AddWithValue("@LoginId", m.LoginId.Trim());
                    cmd.Parameters.AddWithValue("@Id", m.UserId);
                    if (ToInt(cmd.ExecuteScalar()) > 0) return JsonFail("Login id already taken.");
                }
                string sql = m.UserId == 0
                    ? "insert into usermaster (CompanyId, UserName, LoginId, Password, Role, Mobile, Email, IsActive) values (@CID, @Name, @LoginId, @Pwd, @Role, @Mobile, @Email, @Active)"
                    : @"update usermaster set UserName=@Name, LoginId=@LoginId, Role=@Role, Mobile=@Mobile, Email=@Email, IsActive=@Active,
                               Password=if(@Pwd='', Password, @Pwd)
                        where UserId=@Id and CompanyId=@CID";
                using (MySqlCommand cmd = new MySqlCommand(sql, con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@Id", m.UserId);
                    cmd.Parameters.AddWithValue("@Name", m.UserName.Trim());
                    cmd.Parameters.AddWithValue("@LoginId", m.LoginId.Trim());
                    cmd.Parameters.AddWithValue("@Pwd", password ?? "");
                    cmd.Parameters.AddWithValue("@Role", m.Role);
                    cmd.Parameters.AddWithValue("@Mobile", DbStr(m.Mobile));
                    cmd.Parameters.AddWithValue("@Email", DbStr(m.Email));
                    cmd.Parameters.AddWithValue("@Active", m.UserId.ToString() == UID ? true : m.IsActive);
                    cmd.ExecuteNonQuery();
                }
            }
            return JsonOk("User saved.");
        }

        #endregion
    }
}
