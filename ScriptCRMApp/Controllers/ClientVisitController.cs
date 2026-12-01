using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using ScriptCRMApp.Models;

namespace ScriptCRMApp.Controllers
{
    /// <summary>Client Visit: log of visits done by employees (client, contact, status, discussion), optionally linked to a lead.</summary>
    public class ClientVisitController : BaseController
    {
        public IActionResult Index() => View();

        /// <summary>Entry page: log a new visit (optionally for a lead / employee) or edit one.</summary>
        public IActionResult Entry(long id = 0, long leadId = 0)
        {
            ViewBag.Id = id;
            ViewBag.Data = null;
            if (id > 0)
            {
                Dictionary<string, object?>? d = GetRow(@"select v.VisitId, v.EmployeeId, concat(e.EmployeeName,' (',e.EmpCode,')') EmployeeName,
                                                                DATE_FORMAT(v.VisitDate,'%Y-%m-%d') VisitDate, DATE_FORMAT(v.VisitDate,'%H:%i') VisitTime,
                                                                IFNULL(v.LeadId,0) LeadId, v.ClientName, v.Address, v.ContactPerson, v.ContactNo, v.Email, v.VisitStatus, v.Remarks,
                                                                IFNULL(CAST(v.Latitude AS CHAR),'') Latitude, IFNULL(CAST(v.Longitude AS CHAR),'') Longitude,
                                                                IFNULL(v.PhotoPath,'')<>'' HasPhoto, v.Source
                                                         from clientvisit v join employeemaster e on e.EmployeeId=v.EmployeeId
                                                         where v.VisitId=@Id and v.CompanyId=@CID and v.IsActive=1", ("@Id", id), ("@CID", CID));
                if (d == null) return RedirectToAction("Index");
                ViewBag.Data = d;
                leadId = ToLong(d["LeadId"]);
            }
            ViewBag.LeadId = leadId;
            ViewBag.LeadText = LeadText(leadId);
            return View();
        }

        public IActionResult VisitGetData(string? fromDate, string? toDate, int employeeId = 0, string? lead = null)
        {
            string sql = @"select v.VisitId, DATE_FORMAT(v.VisitDate,'%d-%b-%Y %H:%i') VisitDateText, v.EmployeeId, concat(e.EmpCode,' - ',e.EmployeeName) EmployeeName,
                                  IFNULL(v.LeadId,0) LeadId, IFNULL(concat(IFNULL(l.LeadNo,''),' - ',l.CustomerName),'') LeadText,
                                  v.ClientName, IFNULL(v.Address,'') Address, IFNULL(v.ContactPerson,'') ContactPerson, IFNULL(v.ContactNo,'') ContactNo,
                                  IFNULL(v.Email,'') Email, IFNULL(v.VisitStatus,'') VisitStatus, IFNULL(v.Remarks,'') Remarks, IFNULL(u.UserName,'') CreatedByName, v.VisitDate,
                                  IFNULL(l.LeadNo,'') LeadNo, IFNULL(CAST(v.Latitude AS CHAR),'') Latitude, IFNULL(CAST(v.Longitude AS CHAR),'') Longitude,
                                  IFNULL(v.PhotoPath,'')<>'' HasPhoto, v.Source
                           from clientvisit v
                           join employeemaster e on e.EmployeeId=v.EmployeeId
                           left join leadmaster l on l.LeadId=v.LeadId and l.CompanyId=v.CompanyId
                           left join usermaster u on u.UserId=v.CreatedBy
                           where v.CompanyId=@CID and v.IsActive=1";
            DataTable Dt = new DataTable();
            long total;
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                if (DbDate(fromDate) is DateTime f) { sql += " and v.VisitDate >= @From"; cmd.Parameters.AddWithValue("@From", f.Date); }
                if (DbDate(toDate) is DateTime t) { sql += " and v.VisitDate < @To"; cmd.Parameters.AddWithValue("@To", t.Date.AddDays(1)); }
                if (employeeId > 0) { sql += " and v.EmployeeId=@Emp"; cmd.Parameters.AddWithValue("@Emp", employeeId); }
                if (lead == "linked") sql += " and v.LeadId is not null";
                else if (lead == "notlinked") sql += " and v.LeadId is null";
                else if (long.TryParse(lead, out long lid) && lid > 0) { sql += " and v.LeadId=@Lead"; cmd.Parameters.AddWithValue("@Lead", lid); }
                total = PrepareGrid(cmd, sql, new[] { "v.ClientName", "v.ContactPerson", "v.ContactNo", "v.Email", "v.Address", "v.Remarks", "v.VisitStatus", "e.EmployeeName", "e.EmpCode" },
                                    "v.VisitDate desc", new Dictionary<string, string> { { "VisitDate", "v.VisitDate" }, { "EmployeeName", "e.EmployeeName" } });
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd)) da.Fill(Dt);
            }
            List<VisitRow> list = new List<VisitRow>();
            foreach (DataRow r in Dt.Rows)
                list.Add(new VisitRow
                {
                    VisitId = ToLong(r["VisitId"]), VisitDate = r["VisitDateText"].ToString()!, EmployeeId = ToInt(r["EmployeeId"]), EmployeeName = r["EmployeeName"].ToString()!,
                    LeadId = ToLong(r["LeadId"]), LeadText = r["LeadText"].ToString()!, ClientName = r["ClientName"].ToString()!, Address = r["Address"].ToString()!,
                    ContactPerson = r["ContactPerson"].ToString()!, ContactNo = r["ContactNo"].ToString()!, Email = r["Email"].ToString()!,
                    VisitStatus = r["VisitStatus"].ToString()!, Remarks = r["Remarks"].ToString()!, CreatedByName = r["CreatedByName"].ToString()!,
                    LeadNo = r["LeadNo"].ToString()!, Latitude = r["Latitude"].ToString()!, Longitude = r["Longitude"].ToString()!,
                    HasPhoto = ToBool(r["HasPhoto"]), Source = r["Source"].ToString()!
                });
            return GridJson(total, list);
        }

        /// <summary>Lead details used to pre-fill the visit form.</summary>
        public IActionResult LeadInfo(long leadId)
        {
            Dictionary<string, object?>? d = GetRow(@"select CustomerName, IFNULL(EmployerName,'') EmployerName, Mobile, IFNULL(Email,'') Email,
                                                            concat_ws(', ', nullif(Address,''), nullif(City,'')) Address
                                                     from leadmaster where LeadId=@Id and CompanyId=@CID and IsActive=1", ("@Id", leadId), ("@CID", CID));
            return d == null ? JsonFail("Lead not found.") : Json(new { success = true, data = d });
        }

        [HttpPost]
        public IActionResult VisitSave(VisitModel m)
        {
            if (m.EmployeeId <= 0) return JsonFail("Select the employee who visited.");
            if (DbDate(m.VisitDate) is not DateTime date) return JsonFail("Enter the visit date.");
            if (!TimeSpan.TryParseExact((m.VisitTime ?? "").Trim(), new[] { @"hh\:mm", @"h\:mm", @"hh\:mm\:ss" }, CultureInfo.InvariantCulture, out TimeSpan time))
                return JsonFail("Enter the visit time.");
            DateTime when = date.Date.Add(time);
            if (when > DateTime.Now.AddMinutes(10)) return JsonFail("Visit date and time cannot be in the future. Use Tasks to plan a visit.");
            if (string.IsNullOrWhiteSpace(m.ClientName)) return JsonFail("Enter the client / company name.");
            string phone = Regex.Replace(m.ContactNo ?? "", @"[^\d+]", "");
            if (phone != "" && phone.TrimStart('+').Length < 10) return JsonFail("Contact no looks too short.");
            if (!string.IsNullOrWhiteSpace(m.Email) && !Regex.IsMatch(m.Email.Trim(), @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) return JsonFail("Email is not valid.");
            if ((m.Remarks ?? "").Length > 1000) return JsonFail("Remarks can be at most 1000 characters.");

            long id = m.VisitId;
            using (MySqlConnection con = OpenCon())
            {
                if (id > 0 && !Owns(con, "clientvisit", "VisitId", id)) return JsonFail("Visit not found.");
                if (!Owns(con, "employeemaster", "EmployeeId", m.EmployeeId)) return JsonFail("Select a valid employee.");
                if (m.LeadId > 0 && !Owns(con, "leadmaster", "LeadId", m.LeadId)) return JsonFail("Selected lead was not found.");

                string cols = @"EmployeeId=@Emp, VisitDate=@When, LeadId=@Lead, ClientName=@Client, Address=@Addr, ContactPerson=@Person,
                                ContactNo=@Phone, Email=@Email, VisitStatus=@Status, Remarks=@Remarks";
                string sql = id == 0 ? "insert into clientvisit set CompanyId=@CID, CreatedBy=@UID, " + cols
                                     : "update clientvisit set UpdatedOn=now(), " + cols + " where VisitId=@Id and CompanyId=@CID";
                using (MySqlCommand cmd = new MySqlCommand(sql, con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@UID", UID);
                    cmd.Parameters.AddWithValue("@Id", id);
                    cmd.Parameters.AddWithValue("@Emp", m.EmployeeId);
                    cmd.Parameters.AddWithValue("@When", when);
                    cmd.Parameters.AddWithValue("@Lead", m.LeadId > 0 ? (object)m.LeadId : DBNull.Value);
                    cmd.Parameters.AddWithValue("@Client", m.ClientName.Trim());
                    cmd.Parameters.AddWithValue("@Addr", DbStr(m.Address));
                    cmd.Parameters.AddWithValue("@Person", DbStr(m.ContactPerson));
                    cmd.Parameters.AddWithValue("@Phone", DbStr(phone));
                    cmd.Parameters.AddWithValue("@Email", DbStr(m.Email));
                    cmd.Parameters.AddWithValue("@Status", DbStr(m.VisitStatus?.Length > 40 ? m.VisitStatus[..40] : m.VisitStatus));
                    cmd.Parameters.AddWithValue("@Remarks", DbStr(m.Remarks));
                    cmd.ExecuteNonQuery();
                    if (id == 0) id = cmd.LastInsertedId;
                }
                // a new visit linked to a lead goes on the lead's timeline
                if (m.VisitId == 0 && m.LeadId > 0)
                {
                    string emp = Convert.ToString(GetRow("select EmployeeName from employeemaster where EmployeeId=@E and CompanyId=@CID", ("@E", m.EmployeeId), ("@CID", CID))?["EmployeeName"]) ?? "";
                    LogActivity(con, m.LeadId, "Meeting", "Client visit by " + emp + (string.IsNullOrWhiteSpace(m.VisitStatus) ? "" : " · " + m.VisitStatus.Trim()),
                                (m.Remarks ?? "").Trim());
                }
            }
            return JsonOk(m.VisitId == 0 ? "Visit saved." : "Visit updated.", id);
        }

        /// <summary>
        /// Visit photo captured by the mobile app. PhotoPath is either an http(s) URL (redirect) or a file
        /// under App_Data/uploads (served only for the logged-in company).
        /// </summary>
        public IActionResult Photo(long id)
        {
            Dictionary<string, object?>? d = GetRow("select PhotoPath from clientvisit where VisitId=@Id and CompanyId=@CID and IsActive=1", ("@Id", id), ("@CID", CID));
            string path = d?["PhotoPath"]?.ToString()?.Trim() ?? "";
            if (path == "") return NotFound();
            if (Uri.TryCreate(path, UriKind.Absolute, out Uri? u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp)) return Redirect(u.ToString());

            string contentRoot = HttpContext.RequestServices.GetRequiredService<IWebHostEnvironment>().ContentRootPath;
            string root = Path.GetFullPath(Path.Combine(contentRoot, "App_Data", "uploads"));
            string full = Path.GetFullPath(Path.Combine(contentRoot, path.TrimStart('/', '\\')));
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(full)) return NotFound();
            string mime = Path.GetExtension(full).ToLowerInvariant() switch
            {
                ".jpg" or ".jpeg" => "image/jpeg", ".png" => "image/png", ".webp" => "image/webp", ".gif" => "image/gif", _ => ""
            };
            return mime == "" ? NotFound() : PhysicalFile(full, mime);
        }

        /// <summary>
        /// Creates a lead from a visit (contact person, mobile, email, address, remarks) and links the visit to it.
        /// When an open lead with the same mobile already exists, the visit is linked to that lead instead.
        /// </summary>
        [HttpPost]
        public IActionResult CreateLead(long id)
        {
            using (MySqlConnection con = OpenCon())
            {
                Dictionary<string, object?>? v = GetRow(@"select v.ClientName, v.Address, v.ContactPerson, v.ContactNo, v.Email, v.VisitStatus, v.Remarks, v.LeadId, e.EmployeeName
                                                          from clientvisit v join employeemaster e on e.EmployeeId=v.EmployeeId
                                                          where v.VisitId=@Id and v.CompanyId=@CID and v.IsActive=1", ("@Id", id), ("@CID", CID));
                if (v == null) return JsonFail("Visit not found.");
                if (v["LeadId"] != null) return JsonFail("This visit is already linked to a lead.");
                string mobile = Regex.Replace(v["ContactNo"]?.ToString() ?? "", @"[^\d]", "");
                if (mobile.Length > 10 && mobile.StartsWith("91")) mobile = mobile[^10..];
                if (mobile.Length < 10) return JsonFail("The visit has no valid contact no. Edit the visit and add the mobile number first.");
                string person = (v["ContactPerson"]?.ToString() ?? "").Trim();
                string client = (v["ClientName"]?.ToString() ?? "").Trim();

                long leadId = 0; string? existingNo = null;
                using (MySqlCommand cmd = new MySqlCommand(@"select LeadId, IFNULL(LeadNo,'') from leadmaster where CompanyId=@CID and IsActive=1 and Mobile=@M
                                                            and Stage not in ('Disbursed','Rejected','Lost') order by LeadId desc limit 1", con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@M", mobile);
                    using (MySqlDataReader rd = cmd.ExecuteReader())
                        if (rd.Read()) { leadId = rd.GetInt64(0); existingNo = rd.GetString(1); }
                }
                if (leadId == 0)
                {
                    using (MySqlCommand cmd = new MySqlCommand(@"insert into leadmaster (CompanyId, LeadDate, CustomerName, Mobile, Email, Address, EmployerName, LeadSource,
                                                                                    Priority, AssignedTo, Stage, Remarks, CreatedBy)
                                                                values (@CID, CURDATE(), @Name, @M, @Email, @Addr, @Employer, 'Client Visit', 'Warm', @UID, 'New Lead', @Remarks, @UID)", con))
                    {
                        cmd.Parameters.AddWithValue("@CID", CID);
                        cmd.Parameters.AddWithValue("@UID", UID);
                        cmd.Parameters.AddWithValue("@Name", person != "" ? person : client);
                        cmd.Parameters.AddWithValue("@M", mobile);
                        cmd.Parameters.AddWithValue("@Email", DbStr(v["Email"]?.ToString()));
                        cmd.Parameters.AddWithValue("@Addr", DbStr(v["Address"]?.ToString()));
                        cmd.Parameters.AddWithValue("@Employer", person != "" ? DbStr(client) : DBNull.Value);
                        string rem = (v["Remarks"]?.ToString() ?? "").Trim();
                        cmd.Parameters.AddWithValue("@Remarks", DbStr(rem.Length > 500 ? rem[..500] : rem));
                        cmd.ExecuteNonQuery();
                        leadId = cmd.LastInsertedId;
                    }
                    using (MySqlCommand cmd = new MySqlCommand("update leadmaster set LeadNo=concat('LD-',DATE_FORMAT(LeadDate,'%y%m'),'-',LPAD(LeadId,5,'0')) where LeadId=@Id", con))
                    {
                        cmd.Parameters.AddWithValue("@Id", leadId);
                        cmd.ExecuteNonQuery();
                    }
                    LogActivity(con, leadId, "System", "Lead created from client visit", "Visited by " + v["EmployeeName"] + (v["VisitStatus"] != null ? " · " + v["VisitStatus"] : ""));
                }
                using (MySqlCommand cmd = new MySqlCommand("update clientvisit set LeadId=@Lead, UpdatedOn=now() where VisitId=@Id and CompanyId=@CID", con))
                {
                    cmd.Parameters.AddWithValue("@Lead", leadId);
                    cmd.Parameters.AddWithValue("@Id", id);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.ExecuteNonQuery();
                }
                if (existingNo != null) LogActivity(con, leadId, "Meeting", "Client visit by " + v["EmployeeName"] + " linked", (v["Remarks"]?.ToString() ?? "").Trim());
                return JsonOk(existingNo != null ? "An open lead with this mobile already exists (" + existingNo + "). The visit is linked to it." : "Lead created from the visit.", leadId);
            }
        }

        [HttpPost]
        public IActionResult VisitDelete(long id)
        {
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("update clientvisit set IsActive=0, UpdatedOn=now() where VisitId=@Id and CompanyId=@CID", con))
            {
                cmd.Parameters.AddWithValue("@Id", id);
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.ExecuteNonQuery();
            }
            return JsonOk("Visit deleted.");
        }
    }
}
