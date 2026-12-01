using System.Data;
using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using ScriptCRMApp.Models;

namespace ScriptCRMApp.Controllers
{
    /// <summary>
    /// Employee follow-ups (same Bearer token as the task API). HR schedules follow-ups on leads and assigns them to an
    /// employee (leadfollowup.AssignedTo = EmployeeId); the employee sees and works only on the ones assigned to them.
    ///
    ///   GET  /api/employee/followups                   my follow-ups (?view=today|overdue|upcoming|pending|done|cancelled|all &amp;type= &amp;q= &amp;leadId= &amp;fromDate= &amp;toDate= &amp;page= &amp;pageSize=)
    ///   GET  /api/employee/followups/counts            tab badges
    ///   GET  /api/employee/followups/{id}              details + customer contact + the lead's follow-up history + allowed actions
    ///   POST /api/employee/followups/{id}/complete     Done (with outcome) / Cancelled, optional next follow-up, optional close lead
    ///   POST /api/employee/followups/{id}/reschedule   move a pending follow-up to another date-time
    ///
    /// Same business rules as the HR screen (FollowupController.FollowupComplete / FollowupSave).
    /// Who did it is stored in leadfollowup.DoneByEmployeeId / CreatedByEmployeeId (see Database/2026-12-01_EmployeeFollowups.sql).
    /// </summary>
    public partial class EmployeeApiController
    {
        private static readonly string[] FollowupViews = { "today", "overdue", "upcoming", "pending", "done", "cancelled" };
        private static readonly string[] CloseLeadOutcomes = { "Not Interested", "Wrong Number" };
        private static readonly string[] MoveToVerificationOutcomes = { "Interested", "Documents Pending" };

        private static string FmtDate(DateTime d) => d.ToString("dd-MMM-yyyy hh:mm tt", Inv);

        #region List / counts / details

        [HttpGet("followups")]
        public IActionResult MyFollowups(string? view, string? type, string? q, long leadId = 0, string? fromDate = null, string? toDate = null,
                                         int page = 1, int pageSize = 20)
        {
            view = string.IsNullOrWhiteSpace(view) || view == "all" ? null : view.Trim().ToLowerInvariant();
            if (view != null && !FollowupViews.Contains(view)) return Fail(StatusCodes.Status400BadRequest, "view must be one of: all, " + string.Join(", ", FollowupViews) + ".");
            if (HasFilter(type) && !FollowupLists.Types.Contains(type)) return Fail(StatusCodes.Status400BadRequest, "type must be one of: " + string.Join(", ", FollowupLists.Types) + ".");
            page = Math.Max(page, 1);
            pageSize = Math.Clamp(pageSize, 1, 100);

            DataTable Dt = new DataTable();
            long total;
            using (MySqlConnection con = OpenCon())
            using (MySqlCommand cmd = new MySqlCommand("", con))
            {
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.Parameters.AddWithValue("@Emp", EID);
                string sql = FollowupController.RowCols + FollowupController.FromSql + " and f.AssignedTo=@Emp";
                sql += view switch
                {
                    "today" => " and f.Status='Pending' and date(f.FollowUpDate)=curdate()",
                    "overdue" => " and " + FollowupController.OverdueSql,
                    "upcoming" => " and f.Status='Pending' and f.FollowUpDate >= curdate() + interval 1 day",
                    "pending" => " and f.Status='Pending'",
                    "done" => " and f.Status='Done'",
                    "cancelled" => " and f.Status='Cancelled'",
                    _ => ""
                };
                if (HasFilter(type)) { sql += " and f.FollowUpType=@Type"; cmd.Parameters.AddWithValue("@Type", type); }
                if (leadId > 0) { sql += " and f.LeadId=@Lead"; cmd.Parameters.AddWithValue("@Lead", leadId); }
                if (DbDate(fromDate) is DateTime fd) { sql += " and f.FollowUpDate >= @From"; cmd.Parameters.AddWithValue("@From", fd.Date); }
                if (DbDate(toDate) is DateTime td) { sql += " and f.FollowUpDate < @To"; cmd.Parameters.AddWithValue("@To", td.Date.AddDays(1)); }
                if (!string.IsNullOrWhiteSpace(q))
                {
                    sql += " and (l.LeadNo like @Q or l.CustomerName like @Q or l.Mobile like @Q or f.Purpose like @Q)";
                    cmd.Parameters.AddWithValue("@Q", "%" + q.Trim() + "%");
                }

                cmd.CommandText = "select count(*) from (" + sql + ") x";
                total = ToLong(cmd.ExecuteScalar());

                // pending lists: earliest first (overdue naturally on top); history lists: latest first
                string order = view is null or "done" or "cancelled" ? "f.FollowUpDate desc, f.FollowUpId desc" : "f.FollowUpDate, f.FollowUpId";
                cmd.CommandText = sql + " order by " + order + " limit @Skip, @Take";
                cmd.Parameters.AddWithValue("@Skip", (page - 1) * pageSize);
                cmd.Parameters.AddWithValue("@Take", pageSize);
                using (MySqlDataAdapter da = new MySqlDataAdapter(cmd))
                {
                    da.Fill(Dt);
                }
            }
            List<FollowupRow> list = new List<FollowupRow>();
            for (int i = 0; i < Dt.Rows.Count; i++) list.Add(FollowupController.ToRow(Dt.Rows[i]));
            return Ok(new { success = true, total, page, pageSize, data = list });
        }

        [HttpGet("followups/counts")]
        public IActionResult MyFollowupCounts()
        {
            DataRow r = GetTable(@"select sum(f.Status='Pending' and date(f.FollowUpDate)=curdate()) Today, sum(" + FollowupController.OverdueSql + @") Overdue,
                                          sum(f.Status='Pending' and f.FollowUpDate >= curdate() + interval 1 day) Upcoming, sum(f.Status='Pending') Pending,
                                          sum(f.Status='Done') Done, sum(f.Status='Cancelled') Cancelled, count(*) AllRows,
                                          sum(f.Status='Done' and date(f.DoneOn)=curdate()) DoneToday
                                   from leadfollowup f join leadmaster l on l.LeadId=f.LeadId and l.CompanyId=f.CompanyId and l.IsActive=1
                                   where f.CompanyId=@CID and f.IsActive=1 and f.AssignedTo=@Emp", ("@CID", CID), ("@Emp", EID)).Rows[0];
            return Ok(new
            {
                success = true,
                data = new
                {
                    today = ToLong(r["Today"]), overdue = ToLong(r["Overdue"]), upcoming = ToLong(r["Upcoming"]), pending = ToLong(r["Pending"]),
                    done = ToLong(r["Done"]), cancelled = ToLong(r["Cancelled"]), all = ToLong(r["AllRows"]), doneToday = ToLong(r["DoneToday"])
                }
            });
        }

        [HttpGet("followups/{id:long}")]
        public IActionResult MyFollowup(long id)
        {
            DataTable Dt = GetTable(FollowupController.RowCols + @", DATE_FORMAT(f.FollowUpDate,'%Y-%m-%dT%H:%i') FollowUpDateIso" +
                                    FollowupController.FromSql + " and f.FollowUpId=@Id and f.AssignedTo=@Emp", ("@CID", CID), ("@Id", id), ("@Emp", EID));
            if (Dt.Rows.Count == 0) return Fail(StatusCodes.Status404NotFound, "Follow-up not found.");
            FollowupRow f = FollowupController.ToRow(Dt.Rows[0]);
            bool pending = f.Status == "Pending";

            Dictionary<string, object?>? lead = GetRow(@"select l.LeadId, IFNULL(l.LeadNo,'') LeadNo, l.CustomerName, l.Mobile, IFNULL(l.AltMobile,'') AltMobile,
                                                               IFNULL(l.Email,'') Email, IFNULL(l.Address,'') Address, IFNULL(l.City,'') City,
                                                               l.Stage, l.Priority, l.RequiredAmount, IFNULL(lt.LoanTypeName,'') LoanTypeName,
                                                               IFNULL(DATE_FORMAT(l.NextFollowUp,'%d-%b-%Y %h:%i %p'),'') NextFollowUp
                                                        from leadmaster l left join loantypemaster lt on lt.LoanTypeId=l.LoanTypeId
                                                        where l.LeadId=@Lead and l.CompanyId=@CID and l.IsActive=1", ("@Lead", f.LeadId), ("@CID", CID));

            // Earlier / other follow-ups of the same lead (context for the call), latest first
            DataTable H = GetTable(FollowupController.RowCols + FollowupController.FromSql + " and f.LeadId=@Lead and f.FollowUpId<>@Id order by f.FollowUpDate desc, f.FollowUpId desc limit 50",
                                   ("@CID", CID), ("@Lead", f.LeadId), ("@Id", id));
            List<FollowupRow> history = new List<FollowupRow>();
            for (int i = 0; i < H.Rows.Count; i++) history.Add(FollowupController.ToRow(H.Rows[i]));

            return Ok(new
            {
                success = true,
                data = f,
                followUpDateIso = Dt.Rows[0]["FollowUpDateIso"].ToString(),
                lead,
                history,
                actions = new
                {
                    canComplete = pending,
                    canCancel = pending,
                    canReschedule = pending,
                    types = FollowupLists.Types,
                    outcomes = FollowupLists.Outcomes,
                    closeLeadOutcomes = CloseLeadOutcomes
                }
            });
        }

        #endregion

        #region Complete / reschedule

        [HttpPost("followups/{id:long}/complete")]
        public IActionResult CompleteFollowup(long id, [FromBody] FollowupCompleteRequest req)
        {
            string action = (req.Action ?? "").Trim().ToLowerInvariant() switch
            {
                "done" or "complete" or "completed" => "Done",
                "cancelled" or "canceled" or "cancel" => "Cancelled",
                _ => ""
            };
            if (action == "") return Fail(StatusCodes.Status400BadRequest, "action must be Done or Cancelled.");
            bool done = action == "Done";
            string? outcome = FollowupLists.Outcomes.FirstOrDefault(o => string.Equals(o, req.Outcome?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (done && outcome == null) return Fail(StatusCodes.Status400BadRequest, "Select the outcome: " + string.Join(", ", FollowupLists.Outcomes) + ".");
            if (!done) outcome = null;
            string remarks = (req.Remarks ?? "").Trim();
            if (remarks == "") return Fail(StatusCodes.Status400BadRequest, done ? "Enter what was discussed." : "Enter the reason for cancelling.");
            if (remarks.Length > 1000) return Fail(StatusCodes.Status400BadRequest, "Remarks can be at most 1000 characters.");

            bool closeLead = req.CloseLead;
            if (closeLead && !(done && CloseLeadOutcomes.Contains(outcome)))
                return Fail(StatusCodes.Status400BadRequest, "Close lead is allowed only with action Done and outcome Not Interested or Wrong Number.");
            if (closeLead && req.Next != null) return Fail(StatusCodes.Status400BadRequest, "A closed lead cannot have a next follow-up.");

            using (MySqlConnection con = OpenCon())
            {
                Dictionary<string, object?>? cur = MyFollowupRow(con, id);
                if (cur == null) return Fail(StatusCodes.Status404NotFound, "Follow-up not found.");
                string status = cur["Status"]!.ToString()!, type = cur["FollowUpType"]!.ToString()!;
                long leadId = ToLong(cur["LeadId"]);
                if (status != "Pending") return Fail(StatusCodes.Status409Conflict, "This follow-up is already " + status.ToLower() + ".");

                // Next follow-up (always assigned to me)
                DateTime next = default;
                string? nextType = null, nextPurpose = null;
                if (req.Next != null)
                {
                    nextType = string.IsNullOrWhiteSpace(req.Next.Type) ? type : FollowupLists.Types.FirstOrDefault(t => string.Equals(t, req.Next.Type.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (nextType == null) return Fail(StatusCodes.Status400BadRequest, "next.type must be one of: " + string.Join(", ", FollowupLists.Types) + ".");
                    if (!DateTime.TryParse(req.Next.Date, Inv, System.Globalization.DateTimeStyles.None, out next)) return Fail(StatusCodes.Status400BadRequest, "Enter the next follow-up date and time (yyyy-MM-ddTHH:mm).");
                    if (next < DateTime.Now.AddMinutes(-5)) return Fail(StatusCodes.Status400BadRequest, "Next follow-up cannot be in the past.");
                    nextPurpose = (req.Next.Purpose ?? "").Trim();
                    if (nextPurpose.Length > 300) return Fail(StatusCodes.Status400BadRequest, "Purpose can be at most 300 characters.");
                }

                int n;
                using (MySqlCommand cmd = new MySqlCommand(@"update leadfollowup set Status=@Status, Outcome=@Outcome, Remarks=@Remarks, DoneOn=now(),
                                                                   DoneBy=NULL, DoneByEmployeeId=@Emp, UpdatedOn=now()
                                                            where FollowUpId=@Id and CompanyId=@CID and AssignedTo=@Emp and IsActive=1 and Status='Pending'", con))
                {
                    cmd.Parameters.AddWithValue("@Id", id);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@Emp", EID);
                    cmd.Parameters.AddWithValue("@Status", action);
                    cmd.Parameters.AddWithValue("@Outcome", (object?)outcome ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@Remarks", remarks);
                    n = cmd.ExecuteNonQuery();
                }
                if (n == 0) return Fail(StatusCodes.Status409Conflict, "This follow-up was changed just now. Refresh and try again.");

                long nextId = 0;
                if (req.Next != null)
                {
                    using (MySqlCommand cmd = new MySqlCommand(@"insert into leadfollowup (CompanyId, LeadId, FollowUpType, FollowUpDate, AssignedTo, Purpose, Status, CreatedBy, CreatedByEmployeeId)
                                                                values (@CID, @Lead, @Type, @Date, @Emp, @Purpose, 'Pending', NULL, @Emp)", con))
                    {
                        cmd.Parameters.AddWithValue("@CID", CID);
                        cmd.Parameters.AddWithValue("@Lead", leadId);
                        cmd.Parameters.AddWithValue("@Type", nextType);
                        cmd.Parameters.AddWithValue("@Date", next);
                        cmd.Parameters.AddWithValue("@Emp", EID);
                        cmd.Parameters.AddWithValue("@Purpose", DbStr(nextPurpose));
                        cmd.ExecuteNonQuery();
                        nextId = cmd.LastInsertedId;
                    }
                    using (MySqlCommand cmd = new MySqlCommand("update leadfollowup set NextFollowUpId=@Next where FollowUpId=@Id and CompanyId=@CID", con))
                    {
                        cmd.Parameters.AddWithValue("@Next", nextId);
                        cmd.Parameters.AddWithValue("@Id", id);
                        cmd.Parameters.AddWithValue("@CID", CID);
                        cmd.ExecuteNonQuery();
                    }
                }

                // Lead timeline (same texts as the HR screen + who did it)
                string desc = remarks + (req.Next != null ? "\nNext: " + nextType + " on " + FmtDate(next) + " · " + UserName : "");
                LogActivity(con, leadId, done ? "Follow-up" : "System",
                            (done ? type + " follow-up done · " + outcome : type + " follow-up cancelled") + " (by " + UserName + ")", desc);

                if (closeLead)
                {
                    SetStage(con, leadId, CrmStages.Lost, forwardOnly: false);   // also cancels the lead's other pending follow-ups
                    LogActivity(con, leadId, "Note", "Reason: " + CrmStages.Lost, "Follow-up outcome: " + outcome + " · " + remarks + " (by " + UserName + ")");
                }
                else if (done && MoveToVerificationOutcomes.Contains(outcome))
                {
                    SetStage(con, leadId, CrmStages.Verification);                // forward only: moves a New Lead on
                }
                SyncNextFollowUp(con, leadId);

                string msg = closeLead ? "Follow-up saved and lead closed as Lost."
                           : (done ? "Follow-up marked done." : "Follow-up cancelled.") + (req.Next != null ? " Next follow-up scheduled for " + FmtDate(next) + "." : "");
                return Ok(new { success = true, message = msg, id, status = action, nextFollowUpId = nextId > 0 ? nextId : (long?)null, leadClosed = closeLead });
            }
        }

        [HttpPost("followups/{id:long}/reschedule")]
        public IActionResult RescheduleFollowup(long id, [FromBody] FollowupRescheduleRequest req)
        {
            if (!DateTime.TryParse(req.Date, Inv, System.Globalization.DateTimeStyles.None, out DateTime date))
                return Fail(StatusCodes.Status400BadRequest, "Enter the new date and time (yyyy-MM-ddTHH:mm).");
            if (date < DateTime.Now.AddMinutes(-5)) return Fail(StatusCodes.Status400BadRequest, "Follow-up date and time cannot be in the past.");
            string? newType = null;
            if (!string.IsNullOrWhiteSpace(req.Type))
            {
                newType = FollowupLists.Types.FirstOrDefault(t => string.Equals(t, req.Type.Trim(), StringComparison.OrdinalIgnoreCase));
                if (newType == null) return Fail(StatusCodes.Status400BadRequest, "type must be one of: " + string.Join(", ", FollowupLists.Types) + ".");
            }
            if ((req.Purpose ?? "").Trim().Length > 300) return Fail(StatusCodes.Status400BadRequest, "Purpose can be at most 300 characters.");
            string reason = (req.Reason ?? "").Trim();
            if (reason.Length > 300) return Fail(StatusCodes.Status400BadRequest, "Reason can be at most 300 characters.");

            using (MySqlConnection con = OpenCon())
            {
                Dictionary<string, object?>? cur = MyFollowupRow(con, id);
                if (cur == null) return Fail(StatusCodes.Status404NotFound, "Follow-up not found.");
                string status = cur["Status"]!.ToString()!;
                if (status != "Pending") return Fail(StatusCodes.Status409Conflict, "Only a pending follow-up can be rescheduled. This one is " + status.ToLower() + ".");
                DateTime oldDate = (DateTime)cur["FollowUpDate"]!;
                long leadId = ToLong(cur["LeadId"]);

                int n;
                using (MySqlCommand cmd = new MySqlCommand(@"update leadfollowup set FollowUpDate=@Date, FollowUpType=IFNULL(@Type,FollowUpType),
                                                                   Purpose=IF(@SetPurpose=1, @Purpose, Purpose), UpdatedOn=now()
                                                            where FollowUpId=@Id and CompanyId=@CID and AssignedTo=@Emp and IsActive=1 and Status='Pending'", con))
                {
                    cmd.Parameters.AddWithValue("@Id", id);
                    cmd.Parameters.AddWithValue("@CID", CID);
                    cmd.Parameters.AddWithValue("@Emp", EID);
                    cmd.Parameters.AddWithValue("@Date", date);
                    cmd.Parameters.AddWithValue("@Type", (object?)newType ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@SetPurpose", req.Purpose != null ? 1 : 0);   // omitted = keep, "" = clear
                    cmd.Parameters.AddWithValue("@Purpose", DbStr(req.Purpose));
                    n = cmd.ExecuteNonQuery();
                }
                if (n == 0) return Fail(StatusCodes.Status409Conflict, "This follow-up was changed just now. Refresh and try again.");

                if (oldDate != date)
                    LogActivity(con, leadId, "Follow-up", "Follow-up rescheduled (by " + UserName + ")", FmtDate(oldDate) + " → " + FmtDate(date) + (reason == "" ? "" : " · " + reason));
                SyncNextFollowUp(con, leadId);
                return Ok(new { success = true, message = "Follow-up moved to " + FmtDate(date) + ".", id, followUpDate = date.ToString("yyyy-MM-ddTHH:mm") });
            }
        }

        /// <summary>The follow-up, only if it is assigned to the logged-in employee and its lead is active.</summary>
        private Dictionary<string, object?>? MyFollowupRow(MySqlConnection con, long id)
        {
            using (MySqlCommand cmd = new MySqlCommand(@"select f.Status, f.FollowUpType, f.LeadId, f.FollowUpDate
                                                        from leadfollowup f join leadmaster l on l.LeadId=f.LeadId and l.CompanyId=f.CompanyId and l.IsActive=1
                                                        where f.FollowUpId=@Id and f.CompanyId=@CID and f.AssignedTo=@Emp and f.IsActive=1", con))
            {
                cmd.Parameters.AddWithValue("@Id", id);
                cmd.Parameters.AddWithValue("@CID", CID);
                cmd.Parameters.AddWithValue("@Emp", EID);
                using (MySqlDataReader rd = cmd.ExecuteReader())
                {
                    if (!rd.Read()) return null;
                    Dictionary<string, object?> d = new Dictionary<string, object?>();
                    for (int i = 0; i < rd.FieldCount; i++) d[rd.GetName(i)] = rd.IsDBNull(i) ? null : rd.GetValue(i);
                    return d;
                }
            }
        }

        #endregion
    }
}
