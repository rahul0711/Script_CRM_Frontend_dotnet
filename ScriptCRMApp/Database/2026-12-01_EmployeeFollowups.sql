-- =====================================================================
-- 2026-12-01  Employee follow-up API (/api/employee/followups)
--
-- leadfollowup.DoneBy / CreatedBy hold usermaster ids (HR / admin web login).
-- Employees act through the employee API and have no usermaster id, so who
-- completed / scheduled a follow-up from the app is stored in these new columns.
-- Exactly one of (DoneBy, DoneByEmployeeId) is set for a done / cancelled follow-up;
-- the same for (CreatedBy, CreatedByEmployeeId).
--
-- Run ONCE, BEFORE deploying the new build (the HR follow-up pages read these columns).
-- Safe to run on live data: only adds nullable columns, existing rows are unchanged.
-- =====================================================================

ALTER TABLE scriptcrm.leadfollowup
    ADD COLUMN DoneByEmployeeId    INT NULL AFTER DoneBy,      -- employeemaster.EmployeeId when done / cancelled from the employee app
    ADD COLUMN CreatedByEmployeeId INT NULL AFTER CreatedBy;   -- employeemaster.EmployeeId when scheduled from the employee app

-- Rollback (only if you remove the feature again):
-- ALTER TABLE scriptcrm.leadfollowup DROP COLUMN DoneByEmployeeId, DROP COLUMN CreatedByEmployeeId;
