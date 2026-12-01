using System.Data;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using ScriptCRMApp.Models;

namespace ScriptCRMApp.Controllers
{
    /// <summary>Module 1: New Customer / Lead  (+ pipeline board and lead record page)</summary>
    public class LeadController : BaseController
    {
        public IActionResult Index() => View();

        public IActionResult Board() => View();

        /// <summary>Entry page: create (id=0) or edit a lead.</summary>
        public IActionResult Entry(long id = 0)
        {
            if (id > 0 && LeadText(id) == "") return RedirectToAction("Index");   // not in this company
            ViewBag.Id = id;
            return View();
        }

        /// <summary>Entry page: close a lead as Lost / Rejected with a reason.</summary>
        public IActionResult Close(long id, string? stage)
        {
            string text = LeadText(id);
            if (text == "") return RedirectToAction("Index");
            ViewBag.Id = id;
            ViewBag.LeadText = text;
            ViewBag.Stage = stage == CrmStages.Rejected ? CrmStages.Rejected : CrmStages.Lost;
            return View();
        }

        public IActionResult Detail(long id)
        {
            LeadModel? m = LoadLead(id);
            if (m == null) return RedirectToAction("Index");
            return View(m);
        }

        #region Grid

        public IActionResult LeadGetData(string? stage, string? priority, string? assignedTo, string? fromDate, string? toDate)
        {
            string sql = @"select l.LeadId, IFNULL(l.LeadNo,'') LeadNo, DATE_FORMAT(l.LeadDate,'%d-%b-%Y') LeadDate,
                                  l.CustomerName, l.Mobile, IFNULL(l.City,'') City, IFNULL(lt.LoanTypeName,'') LoanTypeName,
                                  l.RequiredAmount, IFNULL(l.LeadSource,'') LeadSource, l.Priority, l.Stage,
                                  IFNULL(u.UserName,'') AssignedToName, IFNULL(DATE_FORMAT(l.NextFollowUp,'%d-%b-%Y %h:%i %p'),'') NextFollowUp,
                                  IFNULL(l.NextFollowUp < now(),0) FollowUpOverdue
                           from leadmaster l
                           left join loantypemaster lt on lt.LoanTypeId=l.LoanTypeId
                           left join usermaster u on u.UserId=l.AssignedTo
                           where l.CompanyId=@CID and l.IsActive=1";
            if (HasFilter(stage)) sql += " and l.Stage=@Stage";
            if (HasFilter(priority)) sql += " and l.Priority=@Priority";
            if (HasFilter(assignedTo)) sql += " and l.AssignedTo=@AssignedTo";
            if (DbDate(fromDate) != DBNull.Value) sql += " and l.LeadDate>=@FromDate";
            if (DbDate(toDate) != DBNull.Value) sql += " and l.LeadDate<=@ToDate";

            DataTable Dt = new DataTable();
            long total;
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.Parameters.AddWithValue("@Stage", stage ?? "");
                cmd.Parameters.AddWithValue("@Priority", priority ?? "");
                cmd.Parameters.AddWithValue("@AssignedTo", ToInt(assignedTo));
                cmd.Parameters.AddWithValue("@FromDate", DbDate(fromDate));
                cmd.Parameters.AddWithValue("@ToDate", DbDate(toDate));
                total = PrepareGrid(cmd, sql, new[] { "l.LeadNo", "l.CustomerName", "l.Mobile", "l.City", "lt.LoanTypeName", "l.LeadSource" },
                                    "l.LeadId desc",
                                    new Dictionary<string, string> { { "LeadDate", "l.LeadDate" }, { "NextFollowUp", "l.NextFollowUp" } });
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd))
                {
                    da.Fill(Dt);
                }
            }

            List<LeadRow> list = new List<LeadRow>();
            for (int i = 0; i < Dt.Rows.Count; i++)
            {
                LeadRow r = new LeadRow();
                r.LeadId = Convert.ToInt64(Dt.Rows[i]["LeadId"]);
                r.LeadNo = Dt.Rows[i]["LeadNo"].ToString()!;
                r.LeadDate = Dt.Rows[i]["LeadDate"].ToString()!;
                r.CustomerName = Dt.Rows[i]["CustomerName"].ToString()!;
                r.Mobile = Dt.Rows[i]["Mobile"].ToString()!;
                r.City = Dt.Rows[i]["City"].ToString()!;
                r.LoanTypeName = Dt.Rows[i]["LoanTypeName"].ToString()!;
                r.RequiredAmount = ToDec(Dt.Rows[i]["RequiredAmount"]);
                r.LeadSource = Dt.Rows[i]["LeadSource"].ToString()!;
                r.Priority = Dt.Rows[i]["Priority"].ToString()!;
                r.Stage = Dt.Rows[i]["Stage"].ToString()!;
                r.AssignedToName = Dt.Rows[i]["AssignedToName"].ToString()!;
                r.NextFollowUp = Dt.Rows[i]["NextFollowUp"].ToString()!;
                r.FollowUpOverdue = ToBool(Dt.Rows[i]["FollowUpOverdue"]);
                list.Add(r);
            }
            return GridJson(total, list);
        }

        /// <summary>Lead counts per stage for the filter tabs.</summary>
        public IActionResult StageCounts()
        {
            DataTable Dt = GetTable("select Stage, count(*) Cnt, IFNULL(sum(RequiredAmount),0) Amt from leadmaster where CompanyId=@CID and IsActive=1 group by Stage", ("@CID", CID));
            Dictionary<string, object> res = new Dictionary<string, object>();
            for (int i = 0; i < Dt.Rows.Count; i++)
                res[Dt.Rows[i]["Stage"].ToString()!] = new { Count = ToLong(Dt.Rows[i]["Cnt"]), Amount = ToDec(Dt.Rows[i]["Amt"]) };
            return Json(res);
        }

        #endregion

        #region Board (Kanban)

        public IActionResult BoardData(string? assignedTo, string? loanTypeId)
        {
            string sql = @"select l.LeadId, IFNULL(l.LeadNo,'') LeadNo, l.CustomerName, IFNULL(lt.LoanTypeName,'') LoanTypeName,
                                  l.RequiredAmount, l.Priority, l.Stage, IFNULL(u.UserName,'') AssignedToName,
                                  DATEDIFF(CURDATE(), l.LeadDate) DaysInPipeline
                           from leadmaster l
                           left join loantypemaster lt on lt.LoanTypeId=l.LoanTypeId
                           left join usermaster u on u.UserId=l.AssignedTo
                           where l.CompanyId=@CID and l.IsActive=1
                             and (l.Stage not in ('Disbursed','Rejected','Lost') or IFNULL(l.UpdatedOn,l.CreatedOn) >= DATE_SUB(NOW(), INTERVAL 30 DAY))";
            if (HasFilter(assignedTo)) sql += " and l.AssignedTo=@AssignedTo";
            if (HasFilter(loanTypeId)) sql += " and l.LoanTypeId=@LoanTypeId";
            sql += " order by field(l.Priority,'Hot','Warm','Cold'), l.LeadId desc limit 1000";

            DataTable Dt = GetTable(sql, ("@CID", CID), ("@AssignedTo", ToInt(assignedTo)), ("@LoanTypeId", ToInt(loanTypeId)));
            List<BoardCard> list = new List<BoardCard>();
            for (int i = 0; i < Dt.Rows.Count; i++)
            {
                BoardCard r = new BoardCard();
                r.LeadId = Convert.ToInt64(Dt.Rows[i]["LeadId"]);
                r.LeadNo = Dt.Rows[i]["LeadNo"].ToString()!;
                r.CustomerName = Dt.Rows[i]["CustomerName"].ToString()!;
                r.LoanTypeName = Dt.Rows[i]["LoanTypeName"].ToString()!;
                r.RequiredAmount = ToDec(Dt.Rows[i]["RequiredAmount"]);
                r.Priority = Dt.Rows[i]["Priority"].ToString()!;
                r.Stage = Dt.Rows[i]["Stage"].ToString()!;
                r.AssignedToName = Dt.Rows[i]["AssignedToName"].ToString()!;
                r.DaysInPipeline = ToInt(Dt.Rows[i]["DaysInPipeline"]);
                list.Add(r);
            }
            return Json(new { stages = CrmStages.All, cards = list });
        }

        [HttpPost]
        public IActionResult ChangeStage(long leadId, string stage, string? reason)
        {
            if (!CrmStages.All.Contains(stage)) return JsonFail("Invalid stage.");
            if ((stage == CrmStages.Lost || stage == CrmStages.Rejected) && string.IsNullOrWhiteSpace(reason))
                return JsonFail("Please enter a reason for closing this lead.");

            using (MySqlConnection con = OpenCon())
            {
                if (!Owns(con, "leadmaster", "LeadId", leadId)) return JsonFail("Lead not found.");
                SetStage(con, leadId, stage, forwardOnly: false);
                if (!string.IsNullOrWhiteSpace(reason)) LogActivity(con, leadId, "Note", "Reason: " + stage, reason);
            }
            return JsonOk("Stage updated to " + stage + ".");
        }

        #endregion

        #region Create / Edit / Delete

        private LeadModel? LoadLead(long id)
        {
            DataTable Dt = GetTable(@"select l.*, IFNULL(lt.LoanTypeName,'') LoanTypeName, IFNULL(u.UserName,'') AssignedToName
                                      from leadmaster l
                                      left join loantypemaster lt on lt.LoanTypeId=l.LoanTypeId
                                      left join usermaster u on u.UserId=l.AssignedTo
                                      where l.LeadId=@Id and l.CompanyId=@CID and l.IsActive=1", ("@Id", id), ("@CID", CID));
            if (Dt.Rows.Count == 0) return null;
            DataRow d = Dt.Rows[0];
            LeadModel m = new LeadModel();
            m.LeadId = Convert.ToInt64(d["LeadId"]);
            m.LeadNo = d["LeadNo"].ToString();
            m.LeadDate = d["LeadDate"] == DBNull.Value ? "" : Convert.ToDateTime(d["LeadDate"]).ToString("yyyy-MM-dd");
            m.CustomerName = d["CustomerName"].ToString();
            m.Mobile = d["Mobile"].ToString();
            m.AltMobile = d["AltMobile"].ToString();
            m.Email = d["Email"].ToString();
            m.DOB = d["DOB"] == DBNull.Value ? "" : Convert.ToDateTime(d["DOB"]).ToString("yyyy-MM-dd");
            m.Gender = d["Gender"].ToString();
            m.Address = d["Address"].ToString();
            m.City = d["City"].ToString();
            m.State = d["State"].ToString();
            m.Pincode = d["Pincode"].ToString();
            m.LoanTypeId = ToInt(d["LoanTypeId"]);
            m.LoanTypeName = d["LoanTypeName"].ToString();
            m.RequiredAmount = ToDec(d["RequiredAmount"]);
            m.TenureMonths = ToInt(d["TenureMonths"]);
            m.Purpose = d["Purpose"].ToString();
            m.EmploymentType = d["EmploymentType"].ToString();
            m.EmployerName = d["EmployerName"].ToString();
            m.MonthlyIncome = ToDec(d["MonthlyIncome"]);
            m.LeadSource = d["LeadSource"].ToString();
            m.Priority = d["Priority"].ToString();
            m.AssignedTo = ToInt(d["AssignedTo"]);
            m.AssignedToName = d["AssignedToName"].ToString();
            m.Stage = d["Stage"].ToString();
            m.NextFollowUp = d["NextFollowUp"] == DBNull.Value ? "" : Convert.ToDateTime(d["NextFollowUp"]).ToString("yyyy-MM-ddTHH:mm");
            m.Remarks = d["Remarks"].ToString();
            m.CreatedOn = Convert.ToDateTime(d["CreatedOn"]).ToString("dd-MMM-yyyy hh:mm tt");
            m.PhotoUrl = PhotoUrl("Lead", m.LeadId, d["PhotoPath"]);
            return m;
        }

        public IActionResult LeadGet(long id)
        {
            LeadModel? m = LoadLead(id);
            return m == null ? JsonFail("Lead not found.") : Json(new { success = true, data = m });
        }

        /// <summary>Customer profile photo of a lead of the logged-in company.</summary>
        public IActionResult Photo(long id)
        {
            Dictionary<string, object?>? d = GetRow("select PhotoPath from leadmaster where LeadId=@Id and CompanyId=@CID and IsActive=1", ("@Id", id), ("@CID", CID));
            return PhotoResult(d?["PhotoPath"]?.ToString());
        }

        [HttpPost]
        [RequestSizeLimit(MaxPhotoBytes + 1024 * 1024)]
        public IActionResult LeadSave(LeadModel m, IFormFile? photo, bool removePhoto = false)
        {
            if (string.IsNullOrWhiteSpace(m.CustomerName)) return JsonFail("Customer name is required.");
            string photoError = CheckPhoto(photo, out string? photoExt);
            if (photoError != "") return JsonFail(photoError);
            if (string.IsNullOrWhiteSpace(m.Mobile) || m.Mobile.Trim().Length < 10) return JsonFail("Enter a valid 10 digit mobile number.");
            if (string.IsNullOrWhiteSpace(m.Address)) return JsonFail("Address is required.");
            if (m.RequiredAmount < 0) return JsonFail("Required amount cannot be negative.");

            using (MySqlConnection con = OpenCon())
            {
                // Every id from the form must belong to the logged-in company
                if (m.LeadId > 0 && !Owns(con, "leadmaster", "LeadId", m.LeadId)) return JsonFail("Lead not found.");
                if (m.LoanTypeId > 0 && !Owns(con, "loantypemaster", "LoanTypeId", m.LoanTypeId)) return JsonFail("Select a valid loan type.");
                if (m.AssignedTo > 0 && !Owns(con, "usermaster", "UserId", m.AssignedTo)) return JsonFail("Select a valid lead owner.");

                // Duplicate check on mobile among open leads (HubSpot-style dedupe)
                using (MySqlCommand cmd = new MySqlCommand(@"select IFNULL(LeadNo,'') from leadmaster where CompanyId=@CID and IsActive=1 and Mobile=@Mobile
                                                            and LeadId<>@LeadId and Stage not in ('Disbursed','Rejected','Lost') limit 1", con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@Mobile", m.Mobile.Trim());
                    cmd.Parameters.AddWithValue("@LeadId", m.LeadId);
                    object? dup = cmd.ExecuteScalar();
                    if (dup != null) return JsonFail("An open lead already exists with this mobile number (" + dup + ").");
                }

                string sql = m.LeadId == 0
                    ? @"insert into leadmaster (CompanyId, LeadDate, CustomerName, Mobile, AltMobile, Email, DOB, Gender, Address, City, State, Pincode,
                                          LoanTypeId, RequiredAmount, TenureMonths, Purpose, EmploymentType, EmployerName, MonthlyIncome,
                                          LeadSource, Priority, AssignedTo, Stage, NextFollowUp, Remarks, CreatedBy)
                        values (@CID, IFNULL(@LeadDate,CURDATE()), @CustomerName, @Mobile, @AltMobile, @Email, @DOB, @Gender, @Address, @City, @State, @Pincode,
                                @LoanTypeId, @RequiredAmount, @TenureMonths, @Purpose, @EmploymentType, @EmployerName, @MonthlyIncome,
                                @LeadSource, @Priority, @AssignedTo, 'New Lead', @NextFollowUp, @Remarks, @UID)"
                    : @"update leadmaster set LeadDate=IFNULL(@LeadDate,LeadDate), CustomerName=@CustomerName, Mobile=@Mobile, AltMobile=@AltMobile, Email=@Email,
                                        DOB=@DOB, Gender=@Gender, Address=@Address, City=@City, State=@State, Pincode=@Pincode,
                                        LoanTypeId=@LoanTypeId, RequiredAmount=@RequiredAmount, TenureMonths=@TenureMonths, Purpose=@Purpose,
                                        EmploymentType=@EmploymentType, EmployerName=@EmployerName, MonthlyIncome=@MonthlyIncome,
                                        LeadSource=@LeadSource, Priority=@Priority, AssignedTo=@AssignedTo,
                                        Remarks=@Remarks, UpdatedOn=now()
                        where LeadId=@LeadId and CompanyId=@CID";

                long leadId = m.LeadId;
                using (MySqlCommand cmd = new MySqlCommand(sql, con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@UID", UID);
                    cmd.Parameters.AddWithValue("@LeadId", m.LeadId);
                    cmd.Parameters.AddWithValue("@LeadDate", DbDate(m.LeadDate));
                    cmd.Parameters.AddWithValue("@CustomerName", m.CustomerName.Trim());
                    cmd.Parameters.AddWithValue("@Mobile", m.Mobile.Trim());
                    cmd.Parameters.AddWithValue("@AltMobile", DbStr(m.AltMobile));
                    cmd.Parameters.AddWithValue("@Email", DbStr(m.Email));
                    cmd.Parameters.AddWithValue("@DOB", DbDate(m.DOB));
                    cmd.Parameters.AddWithValue("@Gender", DbStr(m.Gender));
                    cmd.Parameters.AddWithValue("@Address", DbStr(m.Address));
                    cmd.Parameters.AddWithValue("@City", DbStr(m.City));
                    cmd.Parameters.AddWithValue("@State", DbStr(m.State));
                    cmd.Parameters.AddWithValue("@Pincode", DbStr(m.Pincode));
                    cmd.Parameters.AddWithValue("@LoanTypeId", m.LoanTypeId == 0 ? DBNull.Value : m.LoanTypeId);
                    cmd.Parameters.AddWithValue("@RequiredAmount", m.RequiredAmount);
                    cmd.Parameters.AddWithValue("@TenureMonths", m.TenureMonths == 0 ? DBNull.Value : m.TenureMonths);
                    cmd.Parameters.AddWithValue("@Purpose", DbStr(m.Purpose));
                    cmd.Parameters.AddWithValue("@EmploymentType", DbStr(m.EmploymentType));
                    cmd.Parameters.AddWithValue("@EmployerName", DbStr(m.EmployerName));
                    cmd.Parameters.AddWithValue("@MonthlyIncome", m.MonthlyIncome);
                    cmd.Parameters.AddWithValue("@LeadSource", DbStr(m.LeadSource));
                    cmd.Parameters.AddWithValue("@Priority", string.IsNullOrWhiteSpace(m.Priority) ? "Warm" : m.Priority);
                    cmd.Parameters.AddWithValue("@AssignedTo", m.AssignedTo == 0 ? ToInt(UID) : m.AssignedTo);
                    cmd.Parameters.AddWithValue("@NextFollowUp", DbDate(m.NextFollowUp));
                    cmd.Parameters.AddWithValue("@Remarks", DbStr(m.Remarks));
                    cmd.ExecuteNonQuery();
                    if (m.LeadId == 0) leadId = cmd.LastInsertedId;
                }

                ApplyPhoto(con, "leadmaster", "LeadId", leadId, photo, photoExt, removePhoto, "lead");

                if (m.LeadId == 0)
                {
                    using (MySqlCommand cmd = new MySqlCommand("update leadmaster set LeadNo=concat('LD-',DATE_FORMAT(LeadDate,'%y%m'),'-',LPAD(LeadId,5,'0')) where LeadId=@LeadId", con))
                    {
                        cmd.Parameters.AddWithValue("@LeadId", leadId);
                        cmd.ExecuteNonQuery();
                    }
                    LogActivity(con, leadId, "System", "Lead created", "Source: " + (m.LeadSource ?? "-"));

                    // The "Next follow-up" entered on a new lead becomes its first follow-up
                    if (DbDate(m.NextFollowUp) is DateTime fu)
                    {
                        using (MySqlCommand cmd = new MySqlCommand(@"insert into leadfollowup (CompanyId, LeadId, FollowUpType, FollowUpDate, Purpose, Status, CreatedBy)
                                                                    values (@CID, @LeadId, 'Call', @Date, 'First follow-up', 'Pending', @UID)", con))
                        {
                            cmd.Parameters.AddWithValue("@CID", CID);
                            cmd.Parameters.AddWithValue("@LeadId", leadId);
                            cmd.Parameters.AddWithValue("@Date", fu);
                            cmd.Parameters.AddWithValue("@UID", UID);
                            cmd.ExecuteNonQuery();
                        }
                        LogActivity(con, leadId, "Follow-up", "Call follow-up scheduled for " + fu.ToString("dd-MMM-yyyy hh:mm tt", System.Globalization.CultureInfo.InvariantCulture), "First follow-up");
                        SyncNextFollowUp(con, leadId);
                    }
                }
                else
                {
                    LogActivity(con, leadId, "System", "Lead details updated");
                }
                return JsonOk(m.LeadId == 0 ? "Lead created successfully." : "Lead updated successfully.", leadId);
            }
        }

        [HttpPost]
        public IActionResult LeadDelete(long id)
        {
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("update leadmaster set IsActive=0, UpdatedOn=now() where LeadId=@Id and CompanyId=@CID", con))
            {
                cmd.Parameters.AddWithValue("@Id", id);
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.ExecuteNonQuery();
            }
            return JsonOk("Lead deleted.");
        }

        #endregion

        #region Activities (timeline)

        public IActionResult ActivityGetData(long leadId)
        {
            DataTable Dt = GetTable(@"select a.ActivityId, a.ActivityType, IFNULL(a.Subject,'') Subject, IFNULL(a.Description,'') Description,
                                             DATE_FORMAT(a.ActivityDate,'%d-%b-%Y %h:%i %p') ActivityDate, a.IsCompleted, IFNULL(u.UserName,'') CreatedByName
                                      from leadactivity a
                                      left join usermaster u on u.UserId=a.CreatedBy
                                      where a.LeadId=@LeadId and a.CompanyId=@CID
                                      order by a.ActivityDate desc, a.ActivityId desc", ("@LeadId", leadId), ("@CID", CID));
            List<ActivityRow> list = new List<ActivityRow>();
            for (int i = 0; i < Dt.Rows.Count; i++)
            {
                ActivityRow r = new ActivityRow();
                r.ActivityId = Convert.ToInt64(Dt.Rows[i]["ActivityId"]);
                r.ActivityType = Dt.Rows[i]["ActivityType"].ToString()!;
                r.Subject = Dt.Rows[i]["Subject"].ToString()!;
                r.Description = Dt.Rows[i]["Description"].ToString()!;
                r.ActivityDate = Dt.Rows[i]["ActivityDate"].ToString()!;
                r.IsCompleted = ToBool(Dt.Rows[i]["IsCompleted"]);
                r.CreatedByName = Dt.Rows[i]["CreatedByName"].ToString()!;
                list.Add(r);
            }
            return Json(list);
        }

        [HttpPost]
        public IActionResult ActivitySave(ActivityModel m)
        {
            string[] types = { "Note", "Call", "Email", "Meeting", "Task" };
            if (!types.Contains(m.ActivityType)) return JsonFail("Invalid activity type.");
            if (string.IsNullOrWhiteSpace(m.Subject) && string.IsNullOrWhiteSpace(m.Description)) return JsonFail("Enter subject or description.");

            using (MySqlConnection con = OpenCon())
            {
                if (!Owns(con, "leadmaster", "LeadId", m.LeadId)) return JsonFail("Lead not found.");
                using (MySqlCommand cmd = new MySqlCommand(@"insert into leadactivity (CompanyId, LeadId, ActivityType, Subject, Description, ActivityDate, IsCompleted, CreatedBy)
                                                            values (@CID, @LeadId, @Type, @Subject, @Desc, IFNULL(@Date, now()), @Done, @UID)", con))
                {
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@LeadId", m.LeadId);
                    cmd.Parameters.AddWithValue("@Type", m.ActivityType);
                    cmd.Parameters.AddWithValue("@Subject", DbStr(m.Subject));
                    cmd.Parameters.AddWithValue("@Desc", DbStr(m.Description));
                    cmd.Parameters.AddWithValue("@Date", DbDate(m.ActivityDate));
                    cmd.Parameters.AddWithValue("@Done", m.ActivityType == "Task" ? 0 : 1);
                    cmd.Parameters.AddWithValue("@UID", UID);
                    cmd.ExecuteNonQuery();
                }
                // (The next follow-up is managed from the Follow-ups module – see FollowupController.)
                // Logging the first call/meeting moves a new lead forward to Verification
                if (m.ActivityType == "Call" || m.ActivityType == "Meeting") SetStage(con, m.LeadId, CrmStages.Verification);
            }
            return JsonOk(m.ActivityType + " saved.");
        }

        [HttpPost]
        public IActionResult ActivityComplete(long id)
        {
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("update leadactivity set IsCompleted=1 where ActivityId=@Id and CompanyId=@CID", con))
            {
                cmd.Parameters.AddWithValue("@Id", id);
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.ExecuteNonQuery();
            }
            return JsonOk("Task completed.");
        }

        #endregion
    }
}
