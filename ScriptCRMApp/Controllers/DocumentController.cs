using System.Data;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using ScriptCRMApp.Models;

namespace ScriptCRMApp.Controllers
{
    /// <summary>Module 3: Document Collection</summary>
    public class DocumentController : BaseController
    {
        private static readonly string[] AllowedExt = { ".pdf", ".jpg", ".jpeg", ".png", ".doc", ".docx", ".xls", ".xlsx" };
        private const long MaxBytes = 10 * 1024 * 1024;

        private readonly IWebHostEnvironment _env;

        public DocumentController(IWebHostEnvironment env)
        {
            _env = env;
        }

        public IActionResult Index() => View();

        /// <summary>Entry page: upload a document (picker when leadId=0).</summary>
        public IActionResult Upload(long leadId = 0, int docTypeId = 0)
        {
            ViewBag.LeadId = leadId;
            ViewBag.LeadText = LeadText(leadId);
            ViewBag.DocTypeId = docTypeId;
            return View();
        }

        /// <summary>Entry page: reject a document with a reason.</summary>
        public IActionResult Reject(long id)
        {
            Dictionary<string, object?>? d = GetRow(@"select d.DocumentId, IFNULL(d.FileName,'') FileName, t.DocTypeName, d.Status,
                                                             concat(IFNULL(l.LeadNo,''),' - ',l.CustomerName) LeadText, d.LeadId
                                                      from leaddocument d join documenttypemaster t on t.DocTypeId=d.DocTypeId
                                                      join leadmaster l on l.LeadId=d.LeadId
                                                      where d.DocumentId=@Id and d.CompanyId=@CID and d.IsActive=1", ("@Id", id), ("@CID", CID));
            if (d == null) return RedirectToAction("Index");
            return View(d);
        }

        public IActionResult DocumentGetData(long? leadId, string? status, string? docTypeId)
        {
            string sql = @"select d.DocumentId, d.LeadId, IFNULL(l.LeadNo,'') LeadNo, l.CustomerName, IFNULL(t.DocTypeName,'') DocTypeName,
                                  IFNULL(t.IsMandatory,0) IsMandatory, IFNULL(d.FileName,'') FileName, d.Status, IFNULL(d.Remarks,'') Remarks,
                                  IFNULL(u.UserName,'') UploadedByName, DATE_FORMAT(d.UploadedOn,'%d-%b-%Y %h:%i %p') UploadedOn
                           from leaddocument d
                           join leadmaster l on l.LeadId=d.LeadId
                           left join documenttypemaster t on t.DocTypeId=d.DocTypeId
                           left join usermaster u on u.UserId=d.UploadedBy
                           where d.CompanyId=@CID and d.IsActive=1 and l.IsActive=1";
            if (leadId.HasValue && leadId > 0) sql += " and d.LeadId=@LeadId";
            if (HasFilter(status)) sql += " and d.Status=@Status";
            if (HasFilter(docTypeId)) sql += " and d.DocTypeId=@DocTypeId";

            DataTable Dt = new DataTable();
            long total;
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.Parameters.AddWithValue("@LeadId", leadId ?? 0);
                cmd.Parameters.AddWithValue("@Status", status ?? "");
                cmd.Parameters.AddWithValue("@DocTypeId", ToInt(docTypeId));
                total = PrepareGrid(cmd, sql, new[] { "l.LeadNo", "l.CustomerName", "t.DocTypeName", "d.FileName" }, "d.DocumentId desc",
                                    new Dictionary<string, string> { { "UploadedOn", "d.UploadedOn" } });
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd))
                {
                    da.Fill(Dt);
                }
            }

            List<DocumentRow> list = new List<DocumentRow>();
            for (int i = 0; i < Dt.Rows.Count; i++)
            {
                DocumentRow r = new DocumentRow();
                r.DocumentId = Convert.ToInt64(Dt.Rows[i]["DocumentId"]);
                r.LeadId = Convert.ToInt64(Dt.Rows[i]["LeadId"]);
                r.LeadNo = Dt.Rows[i]["LeadNo"].ToString()!;
                r.CustomerName = Dt.Rows[i]["CustomerName"].ToString()!;
                r.DocTypeName = Dt.Rows[i]["DocTypeName"].ToString()!;
                r.IsMandatory = ToBool(Dt.Rows[i]["IsMandatory"]);
                r.FileName = Dt.Rows[i]["FileName"].ToString()!;
                r.Status = Dt.Rows[i]["Status"].ToString()!;
                r.Remarks = Dt.Rows[i]["Remarks"].ToString()!;
                r.UploadedByName = Dt.Rows[i]["UploadedByName"].ToString()!;
                r.UploadedOn = Dt.Rows[i]["UploadedOn"].ToString()!;
                list.Add(r);
            }
            return GridJson(total, list);
        }

        /// <summary>Checklist of all document types for a lead with received / verified counts.</summary>
        public IActionResult Checklist(long leadId)
        {
            DataTable Dt = GetTable(@"select t.DocTypeId, t.DocTypeName, t.IsMandatory,
                                             (select count(*) from leaddocument d where d.CompanyId=@CID and d.LeadId=@LeadId and d.DocTypeId=t.DocTypeId and d.IsActive=1 and d.Status<>'Rejected') Received,
                                             (select count(*) from leaddocument d where d.CompanyId=@CID and d.LeadId=@LeadId and d.DocTypeId=t.DocTypeId and d.IsActive=1 and d.Status='Verified') Verified
                                      from documenttypemaster t
                                      where t.CompanyId=@CID and t.IsActive=1
                                      order by t.IsMandatory desc, t.DocTypeName", ("@LeadId", leadId), ("@CID", CID));
            List<DocChecklistRow> list = new List<DocChecklistRow>();
            for (int i = 0; i < Dt.Rows.Count; i++)
            {
                DocChecklistRow r = new DocChecklistRow();
                r.DocTypeId = ToInt(Dt.Rows[i]["DocTypeId"]);
                r.DocTypeName = Dt.Rows[i]["DocTypeName"].ToString()!;
                r.IsMandatory = ToBool(Dt.Rows[i]["IsMandatory"]);
                r.Received = ToInt(Dt.Rows[i]["Received"]);
                r.Verified = ToInt(Dt.Rows[i]["Verified"]);
                list.Add(r);
            }
            return Json(list);
        }

        [HttpPost]
        [RequestSizeLimit(MaxBytes + 1024 * 1024)]
        public IActionResult DocumentUpload(long leadId, int docTypeId, string? status, string? remarks, IFormFile? file)
        {
            if (leadId == 0) return JsonFail("Select a lead.");
            if (docTypeId == 0) return JsonFail("Select document type.");
            if (file == null || file.Length == 0) return JsonFail("Choose a file to upload.");
            if (file.Length > MaxBytes) return JsonFail("File must be 10 MB or smaller.");
            string ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!AllowedExt.Contains(ext)) return JsonFail("Allowed file types: " + string.Join(", ", AllowedExt));
            string st = status == "Verified" || status == "Pending" ? status : "Received";

            // Check lead + document type belong to this company before anything is written to disk
            using (MySqlConnection chk = OpenCon())
            {
                if (!Owns(chk, "leadmaster", "LeadId", leadId)) return JsonFail("Lead not found.");
                if (!Owns(chk, "documenttypemaster", "DocTypeId", docTypeId)) return JsonFail("Select a valid document type.");
            }

            // Stored outside wwwroot so files are only reachable through the authenticated Download action
            string relDir = Path.Combine("App_Data", "uploads", CID, leadId.ToString());
            string absDir = Path.Combine(_env.ContentRootPath, relDir);
            Directory.CreateDirectory(absDir);
            string storedName = Guid.NewGuid().ToString("N") + ext;
            using (FileStream fs = new FileStream(Path.Combine(absDir, storedName), FileMode.Create))
            {
                file.CopyTo(fs);
            }

            using (MySqlConnection con = OpenCon())
            {
                using (MySqlCommand cmd = new MySqlCommand(@"insert into leaddocument (CompanyId, LeadId, DocTypeId, FileName, FilePath, Status, Remarks, UploadedBy)
                                                            select @CID, LeadId, @DocTypeId, @FileName, @FilePath, @Status, @Remarks, @UID
                                                            from leadmaster where LeadId=@LeadId and CompanyId=@CID", con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@LeadId", leadId);
                    cmd.Parameters.AddWithValue("@DocTypeId", docTypeId);
                    cmd.Parameters.AddWithValue("@FileName", Path.GetFileName(file.FileName));
                    cmd.Parameters.AddWithValue("@FilePath", Path.Combine(relDir, storedName));
                    cmd.Parameters.AddWithValue("@Status", st);
                    cmd.Parameters.AddWithValue("@Remarks", DbStr(remarks));
                    cmd.Parameters.AddWithValue("@UID", UID);
                    if (cmd.ExecuteNonQuery() == 0) return JsonFail("Lead not found.");
                }
                LogActivity(con, leadId, "System", "Document uploaded", Path.GetFileName(file.FileName));
                SetStage(con, leadId, CrmStages.Documents);
            }
            return JsonOk("Document uploaded.");
        }

        [HttpPost]
        public IActionResult DocumentStatus(long id, string status, string? remarks)
        {
            string[] allowed = { "Pending", "Received", "Verified", "Rejected" };
            if (!allowed.Contains(status)) return JsonFail("Invalid status.");
            if (status == "Rejected" && string.IsNullOrWhiteSpace(remarks)) return JsonFail("Enter rejection remarks.");

            using (MySqlConnection con = OpenCon())
            {
                long leadId;
                using (MySqlCommand cmd = new MySqlCommand("select LeadId from leaddocument where DocumentId=@Id and CompanyId=@CID", con))
                {
                    cmd.Parameters.AddWithValue("@Id", id);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    leadId = ToLong(cmd.ExecuteScalar());
                }
                if (leadId == 0) return JsonFail("Document not found.");

                using (MySqlCommand cmd = new MySqlCommand("update leaddocument set Status=@Status, Remarks=IFNULL(@Remarks,Remarks) where DocumentId=@Id and CompanyId=@CID", con))
                {
                    cmd.Parameters.AddWithValue("@Status", status);
                    cmd.Parameters.AddWithValue("@Remarks", DbStr(remarks));
                    cmd.Parameters.AddWithValue("@Id", id);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.ExecuteNonQuery();
                }
                LogActivity(con, leadId, "System", "Document " + status.ToLower(), remarks);

                // Notify on timeline once every mandatory document is verified
                using (MySqlCommand cmd = new MySqlCommand(@"select count(*) from documenttypemaster t where t.CompanyId=@CID and t.IsActive=1 and t.IsMandatory=1
                                                            and not exists (select 1 from leaddocument d where d.LeadId=@LeadId and d.DocTypeId=t.DocTypeId and d.IsActive=1 and d.Status='Verified')", con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@LeadId", leadId);
                    if (status == "Verified" && ToInt(cmd.ExecuteScalar()) == 0)
                        LogActivity(con, leadId, "System", "All mandatory documents verified — ready for bank login");
                }
            }
            return JsonOk("Document marked " + status + ".");
        }

        [HttpPost]
        public IActionResult DocumentDelete(long id)
        {
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("update leaddocument set IsActive=0 where DocumentId=@Id and CompanyId=@CID", con))
            {
                cmd.Parameters.AddWithValue("@Id", id);
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.ExecuteNonQuery();
            }
            return JsonOk("Document removed.");
        }

        public IActionResult Download(long id)
        {
            DataTable Dt = GetTable("select FileName, FilePath from leaddocument where DocumentId=@Id and CompanyId=@CID and IsActive=1", ("@Id", id), ("@CID", CID));
            if (Dt.Rows.Count == 0) return NotFound();

            string root = Path.GetFullPath(Path.Combine(_env.ContentRootPath, "App_Data", "uploads"));
            string full = Path.GetFullPath(Path.Combine(_env.ContentRootPath, Dt.Rows[0]["FilePath"].ToString()!));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(full)) return NotFound();

            string name = Dt.Rows[0]["FileName"].ToString()!;
            string ext = Path.GetExtension(full).ToLowerInvariant();
            string mime = ext switch
            {
                ".pdf" => "application/pdf",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                _ => "application/octet-stream"
            };
            // PDFs / images open inline in a new tab, office files download
            if (mime == "application/octet-stream") return PhysicalFile(full, mime, name);
            var cd = new Microsoft.Net.Http.Headers.ContentDispositionHeaderValue("inline");
            cd.SetHttpFileName(name);
            Response.Headers["Content-Disposition"] = cd.ToString();
            return PhysicalFile(full, mime);
        }
    }
}
