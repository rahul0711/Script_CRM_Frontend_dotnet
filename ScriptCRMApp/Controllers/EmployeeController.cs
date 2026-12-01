using Microsoft.AspNetCore.Identity;
using System.Data;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using ScriptCRMApp.Models;

namespace ScriptCRMApp.Controllers
{
    /// <summary>Employee Master (grid + add/edit) and Employee Details (profile page).</summary>
    public class EmployeeController : BaseController
    {
        public IActionResult Index() => View();

        /// <summary>Entry page: add (id=0) or edit an employee.</summary>
        public IActionResult Entry(int id = 0)
        {
            if (id > 0 && LoadEmployee(id) == null) return RedirectToAction("Index");   // not in this company
            ViewBag.Id = id;
            return View();
        }

        /// <summary>Profile page. Without an id it shows an employee picker.</summary>
        public IActionResult Details(int? id)
        {
            if (id == null || id == 0) return View((EmployeeModel?)null);
            EmployeeModel? m = LoadEmployee(id.Value);
            if (m == null) return RedirectToAction("Details", new { id = (int?)null });
            return View(m);
        }

        #region Grid

        public IActionResult EmployeeGetData(string? status, int departmentId = 0, int designationId = 0, int unitId = 0)
        {
            string sql = @"select e.EmployeeId, e.EmpCode, e.EmployeeName, e.Mobile, IFNULL(e.Email,'') Email,
                                  IFNULL(d.DepartmentName,'') DepartmentName, IFNULL(g.DesignationName,'') DesignationName,
                                  IFNULL(u.UnitName,'') UnitName, IFNULL(s.ShiftName,'') ShiftName, e.EmploymentType,
                                  IFNULL(DATE_FORMAT(e.DateOfJoining,'%d-%b-%Y'),'') DateOfJoiningText, e.DateOfJoining, e.Status
                           from employeemaster e
                           left join departmentmaster d on d.DepartmentId=e.DepartmentId
                           left join designationmaster g on g.DesignationId=e.DesignationId
                           left join unitmaster u on u.UnitId=e.UnitId
                           left join shiftmaster s on s.ShiftId=e.ShiftId
                           where e.CompanyId=@CID and e.IsActive=1";
            DataTable Dt = new DataTable();
            long total;
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                if (HasFilter(status)) { sql += " and e.Status=@Status"; cmd.Parameters.AddWithValue("@Status", status); }
                if (departmentId > 0) { sql += " and e.DepartmentId=@Dept"; cmd.Parameters.AddWithValue("@Dept", departmentId); }
                if (designationId > 0) { sql += " and e.DesignationId=@Desig"; cmd.Parameters.AddWithValue("@Desig", designationId); }
                if (unitId > 0) { sql += " and e.UnitId=@Unit"; cmd.Parameters.AddWithValue("@Unit", unitId); }

                total = PrepareGrid(cmd, sql, new[] { "e.EmpCode", "e.EmployeeName", "e.Mobile", "e.Email", "d.DepartmentName", "g.DesignationName" },
                                    "e.EmployeeName", new Dictionary<string, string> { { "DateOfJoining", "e.DateOfJoining" } });
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd))
                {
                    da.Fill(Dt);
                }
            }
            List<EmployeeRow> list = new List<EmployeeRow>();
            for (int i = 0; i < Dt.Rows.Count; i++)
            {
                EmployeeRow r = new EmployeeRow();
                r.EmployeeId = ToInt(Dt.Rows[i]["EmployeeId"]);
                r.EmpCode = Dt.Rows[i]["EmpCode"].ToString()!;
                r.EmployeeName = Dt.Rows[i]["EmployeeName"].ToString()!;
                r.Mobile = Dt.Rows[i]["Mobile"].ToString()!;
                r.Email = Dt.Rows[i]["Email"].ToString()!;
                r.DepartmentName = Dt.Rows[i]["DepartmentName"].ToString()!;
                r.DesignationName = Dt.Rows[i]["DesignationName"].ToString()!;
                r.UnitName = Dt.Rows[i]["UnitName"].ToString()!;
                r.ShiftName = Dt.Rows[i]["ShiftName"].ToString()!;
                r.EmploymentType = Dt.Rows[i]["EmploymentType"].ToString()!;
                r.DateOfJoining = Dt.Rows[i]["DateOfJoiningText"].ToString()!;
                r.Status = Dt.Rows[i]["Status"].ToString()!;
                list.Add(r);
            }
            return GridJson(total, list);
        }

        /// <summary>Employee count per status for the tabs above the grid.</summary>
        public IActionResult StatusCounts()
        {
            DataTable Dt = GetTable("select Status, count(*) Cnt from employeemaster where CompanyId=@CID and IsActive=1 group by Status", ("@CID", CID));
            Dictionary<string, long> d = new Dictionary<string, long>();
            for (int i = 0; i < Dt.Rows.Count; i++) d[Dt.Rows[i]["Status"].ToString()!] = ToLong(Dt.Rows[i]["Cnt"]);
            return Json(d);
        }

        #endregion

        #region Load

        private EmployeeModel? LoadEmployee(int id)
        {
            DataTable Dt = GetTable(@"select e.*,
                                             IFNULL(DATE_FORMAT(e.DOB,'%Y-%m-%d'),'') DOBText,
                                             IFNULL(DATE_FORMAT(e.DateOfJoining,'%Y-%m-%d'),'') DojText,
                                             IFNULL(DATE_FORMAT(e.DateOfLeaving,'%Y-%m-%d'),'') DolText,
                                             DATE_FORMAT(e.CreatedOn,'%d-%b-%Y') CreatedOnText,
                                             IFNULL(d.DepartmentName,'') DepartmentName, IFNULL(g.DesignationName,'') DesignationName,
                                             IFNULL(u.UnitName,'') UnitName, IFNULL(s.ShiftName,'') ShiftName,
                                             IFNULL(concat(TIME_FORMAT(s.StartTime,'%h:%i %p'),' – ',TIME_FORMAT(s.EndTime,'%h:%i %p')),'') ShiftTiming,
                                             IFNULL(s.WeeklyOff,'') WeeklyOff,
                                             IFNULL(concat(r.EmployeeName,' (',r.EmpCode,')'),'') ReportingToName
                                      from employeemaster e
                                      left join departmentmaster d on d.DepartmentId=e.DepartmentId
                                      left join designationmaster g on g.DesignationId=e.DesignationId
                                      left join unitmaster u on u.UnitId=e.UnitId
                                      left join shiftmaster s on s.ShiftId=e.ShiftId
                                      left join employeemaster r on r.EmployeeId=e.ReportingTo
                                      where e.EmployeeId=@Id and e.CompanyId=@CID and e.IsActive=1", ("@Id", id), ("@CID", CID));
            if (Dt.Rows.Count == 0) return null;
            DataRow x = Dt.Rows[0];
            string? S(string col) => x[col] == DBNull.Value ? null : x[col].ToString();

            EmployeeModel m = new EmployeeModel();
            m.EmployeeId = ToInt(x["EmployeeId"]);
            m.EmpCode = x["EmpCode"].ToString()!;
            m.EmployeeName = x["EmployeeName"].ToString()!;
            m.FatherName = S("FatherName");
            m.Gender = S("Gender");
            m.DOB = S("DOBText");
            m.BloodGroup = S("BloodGroup");
            m.MaritalStatus = S("MaritalStatus");
            m.Mobile = x["Mobile"].ToString()!;
            m.AltMobile = S("AltMobile");
            m.Email = S("Email");
            m.DepartmentId = ToInt(x["DepartmentId"]);
            m.DesignationId = ToInt(x["DesignationId"]);
            m.UnitId = ToInt(x["UnitId"]);
            m.ShiftId = ToInt(x["ShiftId"]);
            m.ReportingTo = ToInt(x["ReportingTo"]);
            m.EmploymentType = x["EmploymentType"].ToString()!;
            m.DateOfJoining = S("DojText");
            m.DateOfLeaving = S("DolText");
            m.Status = x["Status"].ToString()!;
            m.Address = S("Address");
            m.City = S("City");
            m.State = S("State");
            m.Pincode = S("Pincode");
            m.AadhaarNo = S("AadhaarNo");
            m.PanNo = S("PanNo");
            m.UanNo = S("UanNo");
            m.EsicNo = S("EsicNo");
            m.BankName = S("BankName");
            m.BankAccountNo = S("BankAccountNo");
            m.IfscCode = S("IfscCode");
            m.EmergencyName = S("EmergencyName");
            m.EmergencyMobile = S("EmergencyMobile");
            m.Remarks = S("Remarks");
            m.DepartmentName = x["DepartmentName"].ToString()!;
            m.DesignationName = x["DesignationName"].ToString()!;
            m.UnitName = x["UnitName"].ToString()!;
            m.ShiftName = x["ShiftName"].ToString()!;
            m.ShiftTiming = x["ShiftTiming"].ToString()!;
            m.WeeklyOff = x["WeeklyOff"].ToString()!;
            m.ReportingToName = x["ReportingToName"].ToString()!;
            m.CreatedOn = x["CreatedOnText"].ToString()!;
            m.PhotoUrl = PhotoUrl("Employee", m.EmployeeId, x["PhotoPath"]);
            m.UserName = S("Username");
            // PasswordHash is never sent to the browser; leave Password blank (blank = keep current on save)

            DataTable team = GetTable(@"select e.EmployeeId Id, concat(e.EmployeeName,' (',e.EmpCode,')', IFNULL(concat(' · ',g.DesignationName),'')) Text
                                        from employeemaster e left join designationmaster g on g.DesignationId=e.DesignationId
                                        where e.CompanyId=@CID and e.IsActive=1 and e.ReportingTo=@Id order by e.EmployeeName", ("@Id", id), ("@CID", CID));
            for (int i = 0; i < team.Rows.Count; i++)
                m.Team.Add(new LookupItem { Id = team.Rows[i]["Id"].ToString()!, Text = team.Rows[i]["Text"].ToString()! });
            return m;
        }

        public IActionResult EmployeeGet(int id)
        {
            EmployeeModel? m = LoadEmployee(id);
            return m == null ? JsonFail("Employee not found.") : Json(new { success = true, data = m });
        }

        /// <summary>Profile photo of an employee of the logged-in company.</summary>
        public IActionResult Photo(int id)
        {
            Dictionary<string, object?>? d = GetRow("select PhotoPath from employeemaster where EmployeeId=@Id and CompanyId=@CID and IsActive=1", ("@Id", id), ("@CID", CID));
            return PhotoResult(d?["PhotoPath"]?.ToString());
        }

        #endregion

        #region Save / Delete

        [HttpPost]
        [RequestSizeLimit(MaxPhotoBytes + 1024 * 1024)]
        public IActionResult EmployeeSave(EmployeeModel m, IFormFile? photo, bool removePhoto = false)
        {
            // ---- validation ----
            if (string.IsNullOrWhiteSpace(m.EmployeeName)) return JsonFail("Enter employee name.");
            string photoError = CheckPhoto(photo, out string? photoExt);
            if (photoError != "") return JsonFail(photoError);
            string mobile = Regex.Replace(m.Mobile ?? "", @"\D", "");
            if (mobile.Length != 10) return JsonFail("Enter a 10-digit mobile number.");
            if (!HrLists.EmploymentTypes.Contains(m.EmploymentType)) return JsonFail("Select employment type.");
            if (!HrLists.Statuses.Contains(m.Status)) return JsonFail("Select status.");

            object dob = DbDate(m.DOB), doj = DbDate(m.DateOfJoining), dol = DbDate(m.DateOfLeaving);
            if (doj == DBNull.Value) return JsonFail("Enter date of joining.");
            if (dob is DateTime b && (b > DateTime.Today.AddYears(-14) || b < DateTime.Today.AddYears(-100))) return JsonFail("Date of birth looks wrong (employee must be 14–100 years old).");
            if (dol is DateTime l && l < (DateTime)doj) return JsonFail("Date of leaving cannot be before date of joining.");
            if ((m.Status == "Resigned" || m.Status == "Terminated") && dol == DBNull.Value) return JsonFail("Enter date of leaving for a " + m.Status.ToLower() + " employee.");

            string aadhaar = Regex.Replace(m.AadhaarNo ?? "", @"\s", "");
            if (aadhaar != "" && !Regex.IsMatch(aadhaar, @"^\d{12}$")) return JsonFail("Aadhaar number must be 12 digits.");
            string pan = (m.PanNo ?? "").Trim().ToUpperInvariant();
            if (pan != "" && !Regex.IsMatch(pan, @"^[A-Z]{5}\d{4}[A-Z]$")) return JsonFail("PAN must be like ABCDE1234F.");
            string ifsc = (m.IfscCode ?? "").Trim().ToUpperInvariant();
            if (ifsc != "" && !Regex.IsMatch(ifsc, @"^[A-Z]{4}0[A-Z0-9]{6}$")) return JsonFail("IFSC must be like HDFC0001234.");
            if (m.EmployeeId != 0 && m.ReportingTo == m.EmployeeId) return JsonFail("An employee cannot report to themself.");

            string code = (m.EmpCode ?? "").Trim().ToUpperInvariant();
            long id = m.EmployeeId;

            string username = (m.UserName ?? "").Trim();
            string password = m.Password ?? "";
            if (username != "" && !Regex.IsMatch(username, @"^[A-Za-z0-9._@-]{3,100}$")) return JsonFail("Username must be 3–100 characters (letters, digits, . _ @ -).");
            if (password != "" && password.Length < 6) return JsonFail("Password must be at least 6 characters.");
            if (password != "" && username == "") return JsonFail("Enter a username for this password.");

            using (MySqlConnection con = OpenCon())
            {
                // Every id from the form must belong to the logged-in company
                if (id > 0 && !Owns(con, "employeemaster", "EmployeeId", id)) return JsonFail("Employee not found.");
                if (m.DepartmentId > 0 && !Owns(con, "departmentmaster", "DepartmentId", m.DepartmentId)) return JsonFail("Select a valid department.");
                if (m.DesignationId > 0 && !Owns(con, "designationmaster", "DesignationId", m.DesignationId)) return JsonFail("Select a valid designation.");
                if (m.UnitId > 0 && !Owns(con, "unitmaster", "UnitId", m.UnitId)) return JsonFail("Select a valid unit.");
                if (m.ShiftId > 0 && !Owns(con, "shiftmaster", "ShiftId", m.ShiftId)) return JsonFail("Select a valid shift.");
                if (m.ReportingTo > 0 && !Owns(con, "employeemaster", "EmployeeId", m.ReportingTo)) return JsonFail("Select a valid reporting manager.");

                if (code != "")
                {
                    using (MySqlCommand cmd = new MySqlCommand("select count(*) from employeemaster where CompanyId=@CID and IsActive=1 and EmpCode=@Code and EmployeeId<>@Id", con))
                    {
                        cmd.Parameters.AddWithValue("@CID", CID);
                        cmd.Parameters.AddWithValue("@Code", code);
                        cmd.Parameters.AddWithValue("@Id", id);
                        if (ToInt(cmd.ExecuteScalar()) > 0) return JsonFail("Employee code " + code + " is already used.");
                    }
                }
                using (MySqlCommand cmd = new MySqlCommand("select count(*) from employeemaster where CompanyId=@CID and IsActive=1 and Mobile=@Mobile and EmployeeId<>@Id", con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@Mobile", mobile);
                    cmd.Parameters.AddWithValue("@Id", id);
                    if (ToInt(cmd.ExecuteScalar()) > 0) return JsonFail("Another employee already has mobile " + mobile + ".");
                }

                // Username is UNIQUE in the table (across all companies), so check before saving for a friendly message
                if (username != "")
                {
                    using (MySqlCommand cmd = new MySqlCommand("select count(*) from employeemaster where Username=@Username and EmployeeId<>@Id", con))
                    {
                        cmd.Parameters.AddWithValue("@Username", username);
                        cmd.Parameters.AddWithValue("@Id", id);
                        if (ToInt(cmd.ExecuteScalar()) > 0) return JsonFail("Username " + username + " is already taken.");
                    }
                }

                string cols = @"EmpCode=@Code, EmployeeName=@Name, FatherName=@Father, Gender=@Gender, DOB=@DOB, BloodGroup=@Blood, MaritalStatus=@Marital,
                                Mobile=@Mobile, AltMobile=@AltMobile, Email=@Email, DepartmentId=@Dept, DesignationId=@Desig, UnitId=@Unit, ShiftId=@Shift,
                                ReportingTo=@Reporting, EmploymentType=@EmpType, DateOfJoining=@DOJ, DateOfLeaving=@DOL, Status=@Status,
                                Address=@Address, City=@City, State=@State, Pincode=@Pincode, AadhaarNo=@Aadhaar, PanNo=@Pan, UanNo=@Uan, EsicNo=@Esic,
                                BankName=@BankName, BankAccountNo=@AccNo, IfscCode=@Ifsc, EmergencyName=@EmgName, EmergencyMobile=@EmgMobile, Remarks=@Remarks, Username=@Username";
                // Blank password on edit = keep the existing hash
                if (password != "") cols += ", PasswordHash=@PasswordHash";
                string sql = id == 0
                    ? "insert into employeemaster set CompanyId=@CID, CreatedBy=@UID, " + cols
                    : "update employeemaster set UpdatedOn=now(), " + cols + " where EmployeeId=@Id and CompanyId=@CID";
                using (MySqlCommand cmd = new MySqlCommand(sql, con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@UID", UID);
                    cmd.Parameters.AddWithValue("@Id", id);
                    cmd.Parameters.AddWithValue("@Code", code);
                    cmd.Parameters.AddWithValue("@Name", m.EmployeeName.Trim());
                    cmd.Parameters.AddWithValue("@Father", DbStr(m.FatherName));
                    cmd.Parameters.AddWithValue("@Gender", DbStr(m.Gender));
                    cmd.Parameters.AddWithValue("@DOB", dob);
                    cmd.Parameters.AddWithValue("@Blood", DbStr(m.BloodGroup));
                    cmd.Parameters.AddWithValue("@Marital", DbStr(m.MaritalStatus));
                    cmd.Parameters.AddWithValue("@Mobile", mobile);
                    cmd.Parameters.AddWithValue("@AltMobile", DbStr(m.AltMobile));
                    cmd.Parameters.AddWithValue("@Email", DbStr(m.Email));
                    cmd.Parameters.AddWithValue("@Dept", m.DepartmentId > 0 ? (object)m.DepartmentId : DBNull.Value);
                    cmd.Parameters.AddWithValue("@Desig", m.DesignationId > 0 ? (object)m.DesignationId : DBNull.Value);
                    cmd.Parameters.AddWithValue("@Unit", m.UnitId > 0 ? (object)m.UnitId : DBNull.Value);
                    cmd.Parameters.AddWithValue("@Shift", m.ShiftId > 0 ? (object)m.ShiftId : DBNull.Value);
                    cmd.Parameters.AddWithValue("@Reporting", m.ReportingTo > 0 ? (object)m.ReportingTo : DBNull.Value);
                    cmd.Parameters.AddWithValue("@EmpType", m.EmploymentType);
                    cmd.Parameters.AddWithValue("@DOJ", doj);
                    cmd.Parameters.AddWithValue("@DOL", dol);
                    cmd.Parameters.AddWithValue("@Status", m.Status);
                    cmd.Parameters.AddWithValue("@Address", DbStr(m.Address));
                    cmd.Parameters.AddWithValue("@City", DbStr(m.City));
                    cmd.Parameters.AddWithValue("@State", DbStr(m.State));
                    cmd.Parameters.AddWithValue("@Pincode", DbStr(m.Pincode));
                    cmd.Parameters.AddWithValue("@Aadhaar", DbStr(aadhaar));
                    cmd.Parameters.AddWithValue("@Pan", DbStr(pan));
                    cmd.Parameters.AddWithValue("@Uan", DbStr(m.UanNo));
                    cmd.Parameters.AddWithValue("@Esic", DbStr(m.EsicNo));
                    cmd.Parameters.AddWithValue("@BankName", DbStr(m.BankName));
                    cmd.Parameters.AddWithValue("@AccNo", DbStr(m.BankAccountNo));
                    cmd.Parameters.AddWithValue("@Ifsc", DbStr(ifsc));
                    cmd.Parameters.AddWithValue("@EmgName", DbStr(m.EmergencyName));
                    cmd.Parameters.AddWithValue("@EmgMobile", DbStr(m.EmergencyMobile));
                    cmd.Parameters.AddWithValue("@Remarks", DbStr(m.Remarks));
                    cmd.Parameters.AddWithValue("@Username", DbStr(username));   // NULL when blank, so the UNIQUE index allows many blanks
                    if (password != "")
                        cmd.Parameters.AddWithValue("@PasswordHash", new PasswordHasher<object>().HashPassword(null!, password));
                    cmd.ExecuteNonQuery();
                    if (id == 0) id = cmd.LastInsertedId;
                }

                // Blank code -> auto EMP0001 style code from the new id
                if (code == "")
                {
                    using (MySqlCommand cmd = new MySqlCommand("update employeemaster set EmpCode=concat('EMP',LPAD(EmployeeId,4,'0')) where EmployeeId=@Id", con))
                    {
                        cmd.Parameters.AddWithValue("@Id", id);
                        cmd.ExecuteNonQuery();
                    }
                }

                ApplyPhoto(con, "employeemaster", "EmployeeId", id, photo, photoExt, removePhoto, "employee");
            }
            return JsonOk("Employee saved.", id);
        }

        [HttpPost]
        public IActionResult EmployeeDelete(int id)
        {
            using (MySqlConnection con = OpenCon())
            {
                using (MySqlCommand cmd = new MySqlCommand("select count(*) from employeemaster where CompanyId=@CID and IsActive=1 and ReportingTo=@Id", con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@Id", id);
                    int team = ToInt(cmd.ExecuteScalar());
                    if (team > 0) return JsonFail($"Cannot delete: {team} employee(s) report to this person. Change their reporting manager first.");
                }
                using (MySqlCommand cmd = new MySqlCommand("update employeemaster set IsActive=0, UpdatedOn=now() where EmployeeId=@Id and CompanyId=@CID", con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@Id", id);
                    cmd.ExecuteNonQuery();
                }
            }
            return JsonOk("Employee deleted.");
        }

        #endregion
    }
}
