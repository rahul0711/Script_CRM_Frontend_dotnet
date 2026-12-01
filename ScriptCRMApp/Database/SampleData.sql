-- =====================================================================
-- ScriptCRM - one linked sample record per table (demo / UI preview)
-- Run AFTER ScriptCRM_Schema.sql. Re-runnable: does nothing if the
-- sample lead (mobile 9800000001) / sample employee (EMP0001) exist.
--
-- Sample loan: Priya Mehta, Home Loan Rs 25 L, taken through every stage
--   Lead -> Verification (Eligible) -> PAN document (Verified)
--   -> HDFC application (Approved) -> Full disbursement
-- Sample employee: Amit Verma, Sales Executive, Head Office, General shift
-- To remove: see the DELETE block at the bottom.
-- =====================================================================

SET @CID  = 1;
SET @UID  = (SELECT UserId FROM usermaster WHERE CompanyId=@CID AND LoginId='admin' LIMIT 1);
SET @HAS_LEAD = (SELECT COUNT(*) FROM leadmaster WHERE CompanyId=@CID AND Mobile='9800000001');

-- ---------- HR: employee ----------
INSERT INTO employeemaster (CompanyId, EmpCode, EmployeeName, FatherName, Gender, DOB, BloodGroup, MaritalStatus, Mobile, Email,
                            DepartmentId, DesignationId, UnitId, ShiftId, EmploymentType, DateOfJoining, Status,
                            Address, City, State, Pincode, AadhaarNo, PanNo, UanNo, BankName, BankAccountNo, IfscCode,
                            EmergencyName, EmergencyMobile, Remarks, CreatedBy)
SELECT @CID, 'EMP0001', 'Amit Verma', 'Rakesh Verma', 'Male', '1994-08-12', 'B+', 'Married', '9800000101', 'amit.verma@example.com',
       (SELECT DepartmentId  FROM departmentmaster  WHERE CompanyId=@CID AND IsActive=1 AND DepartmentName='Sales' LIMIT 1),
       (SELECT DesignationId FROM designationmaster WHERE CompanyId=@CID AND IsActive=1 AND DesignationName='Sales Executive' LIMIT 1),
       (SELECT UnitId        FROM unitmaster        WHERE CompanyId=@CID AND IsActive=1 ORDER BY UnitId LIMIT 1),
       (SELECT ShiftId       FROM shiftmaster       WHERE CompanyId=@CID AND IsActive=1 ORDER BY ShiftId LIMIT 1),
       'Permanent', '2024-04-01', 'Active',
       '12, MG Road', 'Pune', 'Maharashtra', '411001', '234567890123', 'AMTPV1234K', '100200300400', 'HDFC Bank', '50100123456789', 'HDFC0001234',
       'Neha Verma', '9800000102', 'Sample record', @UID
FROM DUAL
WHERE NOT EXISTS (SELECT 1 FROM employeemaster WHERE CompanyId=@CID AND EmpCode='EMP0001' AND IsActive=1);

-- ---------- 1. Lead ----------
INSERT INTO leadmaster (CompanyId, LeadDate, CustomerName, Mobile, Email, DOB, Gender, Address, City, State, Pincode,
                        LoanTypeId, RequiredAmount, TenureMonths, Purpose, EmploymentType, EmployerName, MonthlyIncome,
                        LeadSource, Priority, AssignedTo, Stage, Remarks, CreatedBy, CreatedOn, UpdatedOn)
SELECT @CID, '2026-10-05', 'Priya Mehta', '9800000001', 'priya.mehta@example.com', '1990-03-21', 'Female',
       'Flat 402, Sunrise Towers, Baner Road', 'Pune', 'Maharashtra', '411045',
       (SELECT LoanTypeId FROM loantypemaster WHERE CompanyId=@CID AND IsActive=1 AND LoanTypeName='Home Loan' LIMIT 1),
       2500000, 240, 'Purchase of 2 BHK flat', 'Salaried', 'Infosys Ltd', 120000,
       'Referral', 'Hot', @UID, 'Disbursed', 'Sample record', @UID, '2026-10-05 11:00:00', '2026-11-10 16:00:00'
FROM DUAL
WHERE @HAS_LEAD = 0;

SET @LEAD = (SELECT LeadId FROM leadmaster WHERE CompanyId=@CID AND Mobile='9800000001' ORDER BY LeadId LIMIT 1);
UPDATE leadmaster SET LeadNo = CONCAT('LD-', DATE_FORMAT(LeadDate,'%y%m'), '-', LPAD(LeadId,5,'0')) WHERE LeadId=@LEAD AND LeadNo IS NULL;

-- Timeline
INSERT INTO leadactivity (CompanyId, LeadId, ActivityType, Subject, Description, ActivityDate, IsCompleted, CreatedBy)
SELECT @CID, @LEAD, 'Call', 'Discussed home loan requirement',
       'Customer wants Rs 25 L for 20 years. Salaried at Infosys, income Rs 1.2 L / month. Asked for PAN, Aadhaar and salary slips.',
       '2026-10-05 11:30:00', 1, @UID
FROM DUAL
WHERE @HAS_LEAD = 0;

-- ---------- 2. Verification & eligibility ----------
INSERT INTO leadverification (CompanyId, LeadId, PanNo, PanVerified, AadhaarLast4, AadhaarVerified, AddressVerified, EmploymentVerified,
                              CibilScore, MonthlyIncome, ExistingEmi, FoirPct, RoiAssumed, TenureMonths, EligibleAmount,
                              EligibilityStatus, Remarks, VerifiedBy, VerifiedOn)
SELECT @CID, @LEAD, 'BQZPM4521L', 1, '7788', 1, 1, 1,
       782, 120000, 8000, 50, 8.75, 240, 5884268,
       'Eligible', 'Good CIBIL, stable salaried profile', @UID, '2026-10-08 15:00:00'
FROM DUAL
WHERE @HAS_LEAD = 0;

-- ---------- 3. Document (file is created by the seeding step under App_Data/uploads) ----------
INSERT INTO leaddocument (CompanyId, LeadId, DocTypeId, FileName, FilePath, Status, Remarks, UploadedBy, UploadedOn)
SELECT @CID, @LEAD,
       (SELECT DocTypeId FROM documenttypemaster WHERE CompanyId=@CID AND IsActive=1 AND DocTypeName='PAN Card' LIMIT 1),
       'PAN_Priya_Mehta.png', CONCAT('App_Data/uploads/', @CID, '/', @LEAD, '/sample_pan.png'),
       'Verified', 'Sample document', @UID, '2026-10-10 12:00:00'
FROM DUAL
WHERE @HAS_LEAD = 0;

-- ---------- 4 & 5. Bank application + approval ----------
INSERT INTO loanapplication (CompanyId, LeadId, BankId, ApplicationNo, LoginDate, AppliedAmount, TenureMonths, Status,
                             SanctionAmount, Roi, ProcessingFee, SanctionDate, DecisionDate, Remarks, CreatedBy, CreatedOn)
SELECT @CID, @LEAD,
       (SELECT BankId FROM bankmaster WHERE CompanyId=@CID AND IsActive=1 AND BankName='HDFC Bank' LIMIT 1),
       'HDFC/HL/2026/104582', '2026-10-14', 2500000, 240, 'Disbursed',
       2500000, 8.60, 10000, '2026-11-03', '2026-11-03', 'Sanctioned at 8.60%', @UID, '2026-10-14 10:00:00'
FROM DUAL
WHERE @HAS_LEAD = 0;

SET @APP = (SELECT ApplicationId FROM loanapplication WHERE CompanyId=@CID AND LeadId=@LEAD ORDER BY ApplicationId LIMIT 1);

-- ---------- 6. Disbursement ----------
INSERT INTO loandisbursement (CompanyId, ApplicationId, LeadId, DisbursementDate, DisbursedAmount, DisbursementType, LoanAccountNo, UtrNo,
                              EmiAmount, EmiStartDate, CommissionPct, CommissionAmount, CommissionStatus, Remarks, CreatedBy)
SELECT @CID, @APP, @LEAD, '2026-11-10', 2500000, 'Full', 'HL0045821936', 'HDFCN26314578921',
       21854, '2026-12-05', 0.750, 18750, 'Pending', 'Sample record', @UID
FROM DUAL
WHERE @HAS_LEAD = 0;

-- ---------- Tasks: one completed client visit + one open follow-up for the sample employee ----------
SET @EMP = (SELECT EmployeeId FROM employeemaster WHERE CompanyId=@CID AND EmpCode='EMP0001' AND IsActive=1 LIMIT 1);
SET @HAS_TASK = (SELECT COUNT(*) FROM taskmaster WHERE CompanyId=@CID AND Title='Collect salary slips and bank statement from Priya Mehta');

INSERT INTO taskmaster (CompanyId, TaskType, Title, Description, LeadId, AssignedTo, Priority, DueDate, Status,
                        VisitAddress, VisitCity, ContactPerson, ContactMobile, CheckInTime, CheckOutTime, VisitOutcome,
                        CompletionRemarks, StartedOn, CompletedOn, CreatedBy, CreatedOn)
SELECT @CID, 'Client Visit', 'Collect salary slips and bank statement from Priya Mehta', 'Collect last 3 salary slips and 6 months bank statement.',
       @LEAD, @EMP, 'High', '2026-10-09 11:00:00', 'Completed',
       'Flat 402, Sunrise Towers, Baner Road', 'Pune', 'Priya Mehta', '9800000001', '2026-10-09 10:40:00', '2026-10-09 11:15:00', 'Documents Collected',
       'Collected all documents, customer keen to proceed with HDFC.', '2026-10-09 10:30:00', '2026-10-09 11:20:00', @UID, '2026-10-08 16:00:00'
FROM DUAL WHERE @HAS_TASK = 0 AND @EMP IS NOT NULL AND @LEAD IS NOT NULL;
SET @T1 = (SELECT TaskId FROM taskmaster WHERE CompanyId=@CID AND Title='Collect salary slips and bank statement from Priya Mehta' LIMIT 1);

INSERT INTO taskmaster (CompanyId, TaskType, Title, Description, LeadId, AssignedTo, Priority, DueDate, Status, ContactPerson, ContactMobile, CreatedBy)
SELECT @CID, 'Lead Follow-up', 'Collect EMI mandate (NACH) form from Priya Mehta', 'First EMI is due on 5 Dec – get the signed NACH form to HDFC.',
       @LEAD, @EMP, 'Medium', TIMESTAMP(DATE_ADD(CURDATE(), INTERVAL 2 DAY), '12:00:00'), 'Open', 'Priya Mehta', '9800000001', @UID
FROM DUAL WHERE @HAS_TASK = 0 AND @EMP IS NOT NULL AND @LEAD IS NOT NULL;
SET @T2 = (SELECT TaskId FROM taskmaster WHERE CompanyId=@CID AND Title='Collect EMI mandate (NACH) form from Priya Mehta' LIMIT 1);

UPDATE taskmaster SET TaskNo = CONCAT('TSK-', DATE_FORMAT(CreatedOn,'%y%m'), '-', LPAD(TaskId,5,'0')) WHERE TaskId IN (@T1, @T2) AND TaskNo IS NULL;

INSERT INTO taskupdate (CompanyId, TaskId, Status, Remarks, UpdatedBy, UpdatedOn)
SELECT @CID, @T1, x.s, x.r, @UID, x.d FROM (
    SELECT 'Open' s, 'Assigned to Amit Verma · due 09-Oct-2026 11:00 AM' r, '2026-10-08 16:00:00' d
    UNION ALL SELECT 'In Progress', NULL, '2026-10-09 10:30:00'
    UNION ALL SELECT 'Completed', 'Outcome: Documents Collected · Collected all documents, customer keen to proceed with HDFC.', '2026-10-09 11:20:00') x
WHERE @HAS_TASK = 0 AND @T1 IS NOT NULL;

INSERT INTO taskupdate (CompanyId, TaskId, Status, Remarks, UpdatedBy)
SELECT @CID, @T2, 'Open', 'Assigned to Amit Verma', @UID FROM DUAL WHERE @HAS_TASK = 0 AND @T2 IS NOT NULL;

-- ---------- Follow-ups: two done + one pending (the next follow-up) ----------
SET @HAS_FU = (SELECT COUNT(*) FROM leadfollowup WHERE CompanyId=@CID AND LeadId=@LEAD);

INSERT INTO leadfollowup (CompanyId, LeadId, FollowUpType, FollowUpDate, AssignedTo, Purpose, Status, Outcome, Remarks, DoneOn, DoneBy, CreatedBy, CreatedOn)
SELECT @CID, @LEAD, x.t, x.d, @EMP, x.p, 'Done', x.o, x.r, x.dn, @UID, @UID, x.c FROM (
    SELECT 'Call' t, '2026-10-06 11:00:00' d, 'Ask for KYC and salary documents' p, 'Documents Pending' o,
           'Customer will share PAN, Aadhaar and salary slips by Thursday.' r, '2026-10-06 11:20:00' dn, '2026-10-05 11:30:00' c
    UNION ALL
    SELECT 'WhatsApp', '2026-10-16 17:00:00', 'Update on HDFC login', 'Interested',
           'Shared HDFC login reference. Customer happy with 8.60% offer.', '2026-10-16 17:10:00', '2026-10-14 10:00:00') x
WHERE @HAS_FU = 0 AND @LEAD IS NOT NULL;

INSERT INTO leadfollowup (CompanyId, LeadId, FollowUpType, FollowUpDate, AssignedTo, Purpose, Status, CreatedBy)
SELECT @CID, @LEAD, 'Call', TIMESTAMP(DATE_ADD(CURDATE(), INTERVAL 1 DAY), '11:00:00'), @EMP,
       'Confirm NACH mandate before first EMI on 5 Dec', 'Pending', @UID
FROM DUAL WHERE @HAS_FU = 0 AND @LEAD IS NOT NULL;

UPDATE leadmaster SET NextFollowUp = (SELECT MIN(FollowUpDate) FROM leadfollowup WHERE LeadId=@LEAD AND CompanyId=@CID AND IsActive=1 AND Status='Pending')
WHERE LeadId=@LEAD AND CompanyId=@CID;

-- ---------- Client visit by the sample employee ----------
INSERT INTO clientvisit (CompanyId, EmployeeId, VisitDate, LeadId, ClientName, Address, ContactPerson, ContactNo, Email, VisitStatus, Remarks, CreatedBy)
SELECT @CID, @EMP, '2026-11-17 15:00:00', NULL, 'Shree Ganesh Industries', 'Plot 42, GIDC Phase 2, Vapi', 'Mahesh Shah', '9876543210', 'mahesh@example.com',
       'Interested', 'Met plant head; wants working capital loan of Rs 50 L. Demo of process next week (sample)', @UID
FROM DUAL WHERE @EMP IS NOT NULL AND NOT EXISTS (SELECT 1 FROM clientvisit WHERE CompanyId=@CID AND ClientName='Shree Ganesh Industries');
UPDATE clientvisit SET Latitude=20.3730, Longitude=72.9325 WHERE CompanyId=@CID AND ClientName='Shree Ganesh Industries' AND Latitude IS NULL;

-- visit captured by the mobile app: GPS + site photo (file: App_Data/uploads/1/visits/sample_visit.png), not linked to a lead yet
INSERT INTO clientvisit (CompanyId, EmployeeId, VisitDate, ClientName, Address, ContactPerson, ContactNo, Email, VisitStatus, Remarks,
                         Latitude, Longitude, PhotoPath, Source, CreatedBy)
SELECT @CID, @EMP, '2026-11-24 12:41:00', 'Patel Textiles', 'Plot 12, GIDC Char Rasta, Vapi', 'Rakesh Patel', '9825012345', 'rakesh@example.com',
       'Follow-up Required', 'Needs business loan of Rs 30 L for new looms; asked for GST returns (sample)',
       20.4144245, 72.8647254, CONCAT('App_Data/uploads/', @CID, '/visits/sample_visit.png'), 'Mobile', @UID
FROM DUAL WHERE @EMP IS NOT NULL AND NOT EXISTS (SELECT 1 FROM clientvisit WHERE CompanyId=@CID AND ClientName='Patel Textiles');

-- ---------- Attendance: holidays 2026 + November punches of the sample employee ----------
INSERT INTO holidaymaster (CompanyId, HolidayDate, HolidayName)
SELECT @CID, x.d, x.n FROM (
    SELECT '2026-01-26' d, 'Republic Day' n UNION ALL SELECT '2026-03-04', 'Holi' UNION ALL SELECT '2026-08-15', 'Independence Day'
    UNION ALL SELECT '2026-10-02', 'Gandhi Jayanti' UNION ALL SELECT '2026-11-08', 'Diwali' UNION ALL SELECT '2026-11-24', 'Guru Nanak Jayanti'
    UNION ALL SELECT '2026-12-25', 'Christmas') x
WHERE NOT EXISTS (SELECT 1 FROM holidaymaster WHERE CompanyId=@CID AND YEAR(HolidayDate)=2026);

-- Nov 2026: normal days, late (3rd), absent (5th), miss punch (10th), half day (12th), overtime (18th),
-- worked Sunday (22nd = WOP), holiday (24th = PH), manual Out punch (26th)
SET @HAS_PUNCH = (SELECT COUNT(*) FROM attendancelog WHERE CompanyId=@CID AND EmployeeId=@EMP AND PunchTime >= '2026-11-01' AND PunchTime < '2026-12-01');
INSERT INTO attendancelog (CompanyId, EmployeeId, PunchTime, PunchType, Source, DeviceId, Reason, CreatedBy)
SELECT @CID, @EMP, x.t, x.ty, x.s, IF(x.s='Device','GATE-1',NULL), x.r, IF(x.s='Manual',@UID,NULL) FROM (
    SELECT '2026-11-02 09:20' t, 'Device' s, NULL ty, NULL r
    UNION ALL SELECT '2026-11-02 18:33', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-03 10:05', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-03 18:40', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-04 09:22', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-04 18:35', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-06 09:24', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-06 18:37', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-07 09:25', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-07 18:38', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-09 09:27', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-09 18:31', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-10 09:28', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-11 09:18', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-11 18:33', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-12 09:30', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-12 14:00', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-13 09:20', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-13 18:35', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-14 09:21', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-14 18:36', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-16 09:23', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-16 18:38', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-17 09:24', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-17 18:39', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-18 09:25', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-18 20:45', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-19 09:26', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-19 18:32', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-20 09:27', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-20 18:33', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-21 09:28', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-21 18:34', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-22 10:00', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-22 14:30', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-23 09:19', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-23 18:36', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-25 09:21', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-25 18:38', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-26 09:24', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-26 18:33', 'Manual', 'Out', 'Forgot to punch'
    UNION ALL SELECT '2026-11-27 09:23', 'Device', NULL, NULL
    UNION ALL SELECT '2026-11-27 18:31', 'Device', NULL, NULL) x
WHERE @HAS_PUNCH = 0 AND @EMP IS NOT NULL;

SELECT @LEAD AS SampleLeadId, @APP AS SampleApplicationId,
       (SELECT EmployeeId FROM employeemaster WHERE CompanyId=@CID AND EmpCode='EMP0001' AND IsActive=1 LIMIT 1) AS SampleEmployeeId;

-- ---------------------------------------------------------------------
-- To REMOVE the sample data, run:
--   SET @LEAD = (SELECT LeadId FROM leadmaster WHERE Mobile='9800000001' LIMIT 1);
--   DELETE FROM taskupdate WHERE TaskId IN (SELECT TaskId FROM taskmaster WHERE LeadId=@LEAD);
--   DELETE FROM taskmaster       WHERE LeadId=@LEAD;
--   DELETE FROM leadfollowup     WHERE LeadId=@LEAD;
--   DELETE FROM loandisbursement WHERE LeadId=@LEAD;
--   DELETE FROM loanapplication  WHERE LeadId=@LEAD;
--   DELETE FROM leaddocument     WHERE LeadId=@LEAD;
--   DELETE FROM leadverification WHERE LeadId=@LEAD;
--   DELETE FROM leadactivity     WHERE LeadId=@LEAD;
--   DELETE FROM leadmaster       WHERE LeadId=@LEAD;
--   DELETE FROM attendancelog    WHERE EmployeeId=(SELECT EmployeeId FROM employeemaster WHERE EmpCode='EMP0001' LIMIT 1);
--   DELETE FROM employeemaster   WHERE EmpCode='EMP0001' AND Remarks='Sample record';
-- ---------------------------------------------------------------------
