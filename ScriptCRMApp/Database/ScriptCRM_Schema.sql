-- =====================================================================
-- ScriptCRM - Loan CRM schema (MySQL 5.7+/8.x)
-- Pipeline: Lead -> Verification & Eligibility -> Document Collection
--           -> Bank/NBFC Application -> Approval/Rejection -> Disbursement
-- Script is re-runnable (CREATE TABLE IF NOT EXISTS + guarded seeds).
-- =====================================================================

CREATE TABLE IF NOT EXISTS companymaster (
    CompanyId      INT AUTO_INCREMENT PRIMARY KEY,
    CompanyName    VARCHAR(150) NOT NULL,
    Address        VARCHAR(300) NULL,
    Mobile         VARCHAR(20)  NULL,
    Email          VARCHAR(100) NULL,
    IsActive       TINYINT(1)   NOT NULL DEFAULT 1,
    CreatedOn      DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP
);

CREATE TABLE IF NOT EXISTS usermaster (
    UserId         INT AUTO_INCREMENT PRIMARY KEY,
    CompanyId      INT          NOT NULL,
    UserName       VARCHAR(100) NOT NULL,
    LoginId        VARCHAR(50)  NOT NULL,
    Password       VARCHAR(64)  NOT NULL,            -- plain text
    Role           VARCHAR(30)  NOT NULL DEFAULT 'Executive',   -- Admin / Manager / Executive
    Mobile         VARCHAR(20)  NULL,
    Email          VARCHAR(100) NULL,
    IsActive       TINYINT(1)   NOT NULL DEFAULT 1,
    CreatedOn      DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UNIQUE KEY UX_User_Login (LoginId)
);

CREATE TABLE IF NOT EXISTS bankmaster (
    BankId         INT AUTO_INCREMENT PRIMARY KEY,
    CompanyId      INT          NOT NULL,
    BankName       VARCHAR(150) NOT NULL,
    BankType       VARCHAR(20)  NOT NULL DEFAULT 'Bank',  -- Bank / NBFC
    ContactPerson  VARCHAR(100) NULL,
    ContactMobile  VARCHAR(20)  NULL,
    ContactEmail   VARCHAR(100) NULL,
    CommissionPct  DECIMAL(6,3) NOT NULL DEFAULT 0,
    IsActive       TINYINT(1)   NOT NULL DEFAULT 1,
    CreatedOn      DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    KEY IX_Bank_Company (CompanyId)
);

CREATE TABLE IF NOT EXISTS loantypemaster (
    LoanTypeId     INT AUTO_INCREMENT PRIMARY KEY,
    CompanyId      INT          NOT NULL,
    LoanTypeName   VARCHAR(100) NOT NULL,
    IsActive       TINYINT(1)   NOT NULL DEFAULT 1,
    KEY IX_LoanType_Company (CompanyId)
);

CREATE TABLE IF NOT EXISTS documenttypemaster (
    DocTypeId      INT AUTO_INCREMENT PRIMARY KEY,
    CompanyId      INT          NOT NULL,
    DocTypeName    VARCHAR(100) NOT NULL,
    IsMandatory    TINYINT(1)   NOT NULL DEFAULT 0,
    IsActive       TINYINT(1)   NOT NULL DEFAULT 1,
    KEY IX_DocType_Company (CompanyId)
);

-- 1. New Customer / Lead  (the "deal" record that moves through the pipeline)
CREATE TABLE IF NOT EXISTS leadmaster (
    LeadId          BIGINT AUTO_INCREMENT PRIMARY KEY,
    CompanyId       INT           NOT NULL,
    LeadNo          VARCHAR(30)   NULL,
    LeadDate        DATE          NOT NULL,
    CustomerName    VARCHAR(150)  NOT NULL,
    Mobile          VARCHAR(20)   NOT NULL,
    AltMobile       VARCHAR(20)   NULL,
    Email           VARCHAR(100)  NULL,
    DOB             DATE          NULL,
    Gender          VARCHAR(10)   NULL,
    Address         VARCHAR(300)  NULL,
    City            VARCHAR(80)   NULL,
    State           VARCHAR(80)   NULL,
    Pincode         VARCHAR(10)   NULL,
    LoanTypeId      INT           NULL,
    RequiredAmount  DECIMAL(15,2) NOT NULL DEFAULT 0,
    TenureMonths    INT           NULL,
    Purpose         VARCHAR(200)  NULL,
    EmploymentType  VARCHAR(30)   NULL,     -- Salaried / Self-Employed / Business / Professional
    EmployerName    VARCHAR(150)  NULL,
    MonthlyIncome   DECIMAL(15,2) NOT NULL DEFAULT 0,
    LeadSource      VARCHAR(50)   NULL,     -- Walk-in / Referral / Website / Social Media / Campaign / Connector
    Priority        VARCHAR(10)   NOT NULL DEFAULT 'Warm',  -- Hot / Warm / Cold
    AssignedTo      INT           NULL,
    Stage           VARCHAR(30)   NOT NULL DEFAULT 'New Lead',
    NextFollowUp    DATETIME      NULL,
    Remarks         VARCHAR(500)  NULL,
    PhotoPath       VARCHAR(500)  NULL,     -- optional profile photo: App_Data/uploads/{CompanyId}/photos/lead/...
    IsActive        TINYINT(1)    NOT NULL DEFAULT 1,
    CreatedBy       INT           NULL,
    CreatedOn       DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedOn       DATETIME      NULL,
    KEY IX_Lead_Company_Stage (CompanyId, Stage),
    KEY IX_Lead_Mobile (Mobile)
);

-- upgrade: profile photo column for databases created before it existed
SET @s = (SELECT IF(COUNT(*) = 0, 'ALTER TABLE leadmaster ADD COLUMN PhotoPath VARCHAR(500) NULL AFTER Remarks', 'SELECT 1')
          FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'leadmaster' AND column_name = 'PhotoPath');
PREPARE st FROM @s; EXECUTE st; DEALLOCATE PREPARE st;

-- Timeline (HubSpot style activity feed)
CREATE TABLE IF NOT EXISTS leadactivity (
    ActivityId      BIGINT AUTO_INCREMENT PRIMARY KEY,
    CompanyId       INT           NOT NULL,
    LeadId          BIGINT        NOT NULL,
    ActivityType    VARCHAR(20)   NOT NULL,  -- Note / Call / Email / Meeting / Task / Stage / System
    Subject         VARCHAR(200)  NULL,
    Description     VARCHAR(2000) NULL,
    ActivityDate    DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
    IsCompleted     TINYINT(1)    NOT NULL DEFAULT 0,
    CreatedBy       INT           NULL,
    CreatedOn       DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
    KEY IX_Activity_Lead (LeadId)
);

-- 2. Customer Verification & Eligibility  (one row per lead)
CREATE TABLE IF NOT EXISTS leadverification (
    VerificationId    BIGINT AUTO_INCREMENT PRIMARY KEY,
    CompanyId         INT           NOT NULL,
    LeadId            BIGINT        NOT NULL,
    PanNo             VARCHAR(15)   NULL,
    PanVerified       TINYINT(1)    NOT NULL DEFAULT 0,
    AadhaarLast4      VARCHAR(4)    NULL,
    AadhaarVerified   TINYINT(1)    NOT NULL DEFAULT 0,
    AddressVerified   TINYINT(1)    NOT NULL DEFAULT 0,
    EmploymentVerified TINYINT(1)   NOT NULL DEFAULT 0,
    CibilScore        INT           NULL,
    MonthlyIncome     DECIMAL(15,2) NOT NULL DEFAULT 0,
    ExistingEmi       DECIMAL(15,2) NOT NULL DEFAULT 0,
    FoirPct           DECIMAL(6,2)  NOT NULL DEFAULT 0,
    RoiAssumed        DECIMAL(6,2)  NOT NULL DEFAULT 0,
    TenureMonths      INT           NULL,
    EligibleAmount    DECIMAL(15,2) NOT NULL DEFAULT 0,
    EligibilityStatus VARCHAR(20)   NOT NULL DEFAULT 'Pending',  -- Pending / Eligible / Not Eligible
    Remarks           VARCHAR(500)  NULL,
    VerifiedBy        INT           NULL,
    VerifiedOn        DATETIME      NULL,
    UNIQUE KEY UX_Verification_Lead (LeadId)
);

-- 3. Document Collection
CREATE TABLE IF NOT EXISTS leaddocument (
    DocumentId      BIGINT AUTO_INCREMENT PRIMARY KEY,
    CompanyId       INT           NOT NULL,
    LeadId          BIGINT        NOT NULL,
    DocTypeId       INT           NOT NULL,
    FileName        VARCHAR(255)  NULL,
    FilePath        VARCHAR(400)  NULL,
    Status          VARCHAR(20)   NOT NULL DEFAULT 'Received', -- Pending / Received / Verified / Rejected
    Remarks         VARCHAR(500)  NULL,
    UploadedBy      INT           NULL,
    UploadedOn      DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
    IsActive        TINYINT(1)    NOT NULL DEFAULT 1,
    KEY IX_Document_Lead (LeadId)
);

-- 4 & 5. Bank / NBFC Application + Approval / Rejection
CREATE TABLE IF NOT EXISTS loanapplication (
    ApplicationId   BIGINT AUTO_INCREMENT PRIMARY KEY,
    CompanyId       INT           NOT NULL,
    LeadId          BIGINT        NOT NULL,
    BankId          INT           NOT NULL,
    ApplicationNo   VARCHAR(50)   NULL,      -- bank reference / login id
    LoginDate       DATE          NOT NULL,
    AppliedAmount   DECIMAL(15,2) NOT NULL DEFAULT 0,
    TenureMonths    INT           NULL,
    Status          VARCHAR(20)   NOT NULL DEFAULT 'Logged', -- Logged / Under Process / Approved / Rejected / Disbursed / Withdrawn
    SanctionAmount  DECIMAL(15,2) NULL,
    Roi             DECIMAL(6,2)  NULL,
    ProcessingFee   DECIMAL(15,2) NULL,
    SanctionDate    DATE          NULL,
    RejectionReason VARCHAR(500)  NULL,
    DecisionDate    DATE          NULL,
    Remarks         VARCHAR(500)  NULL,
    IsActive        TINYINT(1)    NOT NULL DEFAULT 1,
    CreatedBy       INT           NULL,
    CreatedOn       DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
    KEY IX_Application_Lead (LeadId),
    KEY IX_Application_Company_Status (CompanyId, Status)
);

-- 6. Loan Disbursement (+ DSA commission tracking)
CREATE TABLE IF NOT EXISTS loandisbursement (
    DisbursementId    BIGINT AUTO_INCREMENT PRIMARY KEY,
    CompanyId         INT           NOT NULL,
    ApplicationId     BIGINT        NOT NULL,
    LeadId            BIGINT        NOT NULL,
    DisbursementDate  DATE          NOT NULL,
    DisbursedAmount   DECIMAL(15,2) NOT NULL DEFAULT 0,
    DisbursementType  VARCHAR(10)   NOT NULL DEFAULT 'Full',  -- Full / Partial
    LoanAccountNo     VARCHAR(50)   NULL,
    UtrNo             VARCHAR(50)   NULL,
    EmiAmount         DECIMAL(15,2) NULL,
    EmiStartDate      DATE          NULL,
    CommissionPct     DECIMAL(6,3)  NOT NULL DEFAULT 0,
    CommissionAmount  DECIMAL(15,2) NOT NULL DEFAULT 0,
    CommissionStatus  VARCHAR(15)   NOT NULL DEFAULT 'Pending', -- Pending / Received
    Remarks           VARCHAR(500)  NULL,
    IsActive          TINYINT(1)    NOT NULL DEFAULT 1,
    CreatedBy         INT           NULL,
    CreatedOn         DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
    KEY IX_Disbursement_Application (ApplicationId)
);

-- ---------------------------------------------------------------------
-- Seed data (only inserted when missing)
-- Default login:  admin / admin123   (change after first login)
-- ---------------------------------------------------------------------
INSERT INTO companymaster (CompanyId, CompanyName)
SELECT 1, 'Script India' FROM DUAL
WHERE NOT EXISTS (SELECT 1 FROM companymaster WHERE CompanyId = 1);

INSERT INTO usermaster (CompanyId, UserName, LoginId, Password, Role)
SELECT 1, 'Administrator', 'admin', 'admin123', 'Admin' FROM DUAL
WHERE NOT EXISTS (SELECT 1 FROM usermaster WHERE LoginId = 'admin');

INSERT INTO loantypemaster (CompanyId, LoanTypeName)
SELECT 1, t.n FROM (SELECT 'Home Loan' n UNION ALL SELECT 'Personal Loan' UNION ALL SELECT 'Business Loan'
      UNION ALL SELECT 'Loan Against Property' UNION ALL SELECT 'Car Loan' UNION ALL SELECT 'Education Loan'
      UNION ALL SELECT 'Gold Loan') t
WHERE NOT EXISTS (SELECT 1 FROM loantypemaster WHERE CompanyId = 1);

INSERT INTO documenttypemaster (CompanyId, DocTypeName, IsMandatory)
SELECT 1, t.n, t.m FROM (SELECT 'PAN Card' n, 1 m UNION ALL SELECT 'Aadhaar Card', 1 UNION ALL SELECT 'Photograph', 1
      UNION ALL SELECT 'Bank Statement (6 Months)', 1 UNION ALL SELECT 'Salary Slips (3 Months)', 0
      UNION ALL SELECT 'ITR (2 Years)', 0 UNION ALL SELECT 'Address Proof', 0
      UNION ALL SELECT 'Property Documents', 0 UNION ALL SELECT 'Business Proof / GST', 0) t
WHERE NOT EXISTS (SELECT 1 FROM documenttypemaster WHERE CompanyId = 1);

INSERT INTO bankmaster (CompanyId, BankName, BankType, CommissionPct)
SELECT 1, t.n, t.b, t.c FROM (SELECT 'HDFC Bank' n, 'Bank' b, 0.75 c UNION ALL SELECT 'ICICI Bank', 'Bank', 0.70
      UNION ALL SELECT 'Axis Bank', 'Bank', 0.65 UNION ALL SELECT 'State Bank of India', 'Bank', 0.40
      UNION ALL SELECT 'Bajaj Finance', 'NBFC', 1.50 UNION ALL SELECT 'Tata Capital', 'NBFC', 1.25) t
WHERE NOT EXISTS (SELECT 1 FROM bankmaster WHERE CompanyId = 1);

-- =====================================================================
-- HR & ATTENDANCE
-- Stage 1: Department, Designation, Unit, Shift, Employee
-- =====================================================================

CREATE TABLE IF NOT EXISTS departmentmaster (
    DepartmentId   INT AUTO_INCREMENT PRIMARY KEY,
    CompanyId      INT          NOT NULL,
    DepartmentName VARCHAR(100) NOT NULL,
    Description    VARCHAR(250) NULL,
    IsActive       TINYINT(1)   NOT NULL DEFAULT 1,
    CreatedOn      DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    KEY IX_Department_Company (CompanyId)
);

CREATE TABLE IF NOT EXISTS designationmaster (
    DesignationId   INT AUTO_INCREMENT PRIMARY KEY,
    CompanyId       INT          NOT NULL,
    DesignationName VARCHAR(100) NOT NULL,
    Description     VARCHAR(250) NULL,
    IsActive        TINYINT(1)   NOT NULL DEFAULT 1,
    CreatedOn       DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    KEY IX_Designation_Company (CompanyId)
);

-- Unit = office / branch / site where employees work
CREATE TABLE IF NOT EXISTS unitmaster (
    UnitId         INT AUTO_INCREMENT PRIMARY KEY,
    CompanyId      INT          NOT NULL,
    UnitName       VARCHAR(100) NOT NULL,
    UnitCode       VARCHAR(20)  NULL,
    Address        VARCHAR(300) NULL,
    City           VARCHAR(60)  NULL,
    ContactNo      VARCHAR(20)  NULL,
    IsActive       TINYINT(1)   NOT NULL DEFAULT 1,
    CreatedOn      DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    KEY IX_Unit_Company (CompanyId)
);

CREATE TABLE IF NOT EXISTS shiftmaster (
    ShiftId        INT AUTO_INCREMENT PRIMARY KEY,
    CompanyId      INT          NOT NULL,
    ShiftName      VARCHAR(60)  NOT NULL,
    StartTime      TIME         NOT NULL,
    EndTime        TIME         NOT NULL,              -- EndTime < StartTime = overnight shift
    GraceMinutes   INT          NOT NULL DEFAULT 0,    -- late-in allowance
    HalfDayHours   DECIMAL(4,2) NOT NULL DEFAULT 4,    -- worked hours below this = absent
    FullDayHours   DECIMAL(4,2) NOT NULL DEFAULT 8,    -- worked hours below this = half day
    WeeklyOff      VARCHAR(70)  NULL,                  -- comma list e.g. 'Sunday' or 'Saturday,Sunday'
    IsActive       TINYINT(1)   NOT NULL DEFAULT 1,
    CreatedOn      DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    KEY IX_Shift_Company (CompanyId)
);

CREATE TABLE IF NOT EXISTS employeemaster (
    EmployeeId       INT AUTO_INCREMENT PRIMARY KEY,
    CompanyId        INT          NOT NULL,
    EmpCode          VARCHAR(20)  NOT NULL,
    EmployeeName     VARCHAR(100) NOT NULL,
    FatherName       VARCHAR(100) NULL,
    Gender           VARCHAR(10)  NULL,
    DOB              DATE         NULL,
    BloodGroup       VARCHAR(5)   NULL,
    MaritalStatus    VARCHAR(15)  NULL,
    Mobile           VARCHAR(20)  NOT NULL,
    AltMobile        VARCHAR(20)  NULL,
    Email            VARCHAR(100) NULL,
    DepartmentId     INT          NULL,
    DesignationId    INT          NULL,
    UnitId           INT          NULL,
    ShiftId          INT          NULL,
    ReportingTo      INT          NULL,                -- EmployeeId of manager
    EmploymentType   VARCHAR(20)  NOT NULL DEFAULT 'Permanent',  -- Permanent / Probation / Contract / Intern
    DateOfJoining    DATE         NULL,
    DateOfLeaving    DATE         NULL,
    Status           VARCHAR(15)  NOT NULL DEFAULT 'Active',     -- Active / Inactive / Resigned / Terminated
    Address          VARCHAR(300) NULL,
    City             VARCHAR(60)  NULL,
    State            VARCHAR(60)  NULL,
    Pincode          VARCHAR(10)  NULL,
    AadhaarNo        VARCHAR(14)  NULL,
    PanNo            VARCHAR(10)  NULL,
    UanNo            VARCHAR(20)  NULL,
    EsicNo           VARCHAR(20)  NULL,
    BankName         VARCHAR(100) NULL,
    BankAccountNo    VARCHAR(30)  NULL,
    IfscCode         VARCHAR(15)  NULL,
    EmergencyName    VARCHAR(100) NULL,
    EmergencyMobile  VARCHAR(20)  NULL,
    Remarks          VARCHAR(500) NULL,
    PhotoPath        VARCHAR(500) NULL,                -- optional profile photo: App_Data/uploads/{CompanyId}/photos/employee/...
    IsActive         TINYINT(1)   NOT NULL DEFAULT 1,  -- 0 = deleted
    CreatedBy        INT          NULL,
    CreatedOn        DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedOn        DATETIME     NULL,
    Username         VARCHAR(100) NULL,                -- employee API login (NULL = no login); unique across all companies
    PasswordHash     VARCHAR(255) NULL,                -- ASP.NET Identity PasswordHasher hash, never plain text
    UNIQUE KEY Username (Username),
    KEY IX_Employee_Company (CompanyId),
    KEY IX_Employee_Code (CompanyId, EmpCode),
    KEY IX_Employee_Department (DepartmentId),
    KEY IX_Employee_Unit (UnitId)
);

-- upgrade: profile photo column for databases created before it existed
SET @s = (SELECT IF(COUNT(*) = 0, 'ALTER TABLE employeemaster ADD COLUMN PhotoPath VARCHAR(500) NULL AFTER Remarks', 'SELECT 1')
          FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'employeemaster' AND column_name = 'PhotoPath');
PREPARE st FROM @s; EXECUTE st; DEALLOCATE PREPARE st;

-- =====================================================================
-- CLIENT VISIT (CRM): visits done by employees, optionally linked to a lead
-- =====================================================================
CREATE TABLE IF NOT EXISTS clientvisit (
    VisitId        BIGINT AUTO_INCREMENT PRIMARY KEY,
    CompanyId      INT           NOT NULL,
    EmployeeId     INT           NOT NULL,                -- visited by
    VisitDate      DATETIME      NOT NULL,
    LeadId         BIGINT        NULL,
    ClientName     VARCHAR(150)  NOT NULL,                -- client / company name
    Address        VARCHAR(300)  NULL,
    ContactPerson  VARCHAR(100)  NULL,
    ContactNo      VARCHAR(20)   NULL,
    Email          VARCHAR(100)  NULL,
    VisitStatus    VARCHAR(40)   NULL,                    -- Interested / Not Interested / Follow-up Required … (free text allowed)
    Remarks        VARCHAR(1000) NULL,                    -- discussion
    Latitude       DECIMAL(10,7) NULL,                    -- GPS captured by the mobile app
    Longitude      DECIMAL(10,7) NULL,
    PhotoPath      VARCHAR(500)  NULL,                    -- selfie / site photo: App_Data/uploads/... path or http(s) URL
    Source         VARCHAR(10)   NOT NULL DEFAULT 'Web',  -- Web / Mobile
    IsActive       TINYINT(1)    NOT NULL DEFAULT 1,
    CreatedBy      INT           NULL,
    CreatedOn      DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedOn      DATETIME      NULL,
    KEY IX_Visit_Company_Date (CompanyId, VisitDate),
    KEY IX_Visit_Employee (EmployeeId),
    KEY IX_Visit_Lead (LeadId)
);

-- upgrade: GPS / photo / source columns for databases created before they existed
SET @s = (SELECT IF(COUNT(*) = 0,
    'ALTER TABLE clientvisit ADD COLUMN Latitude DECIMAL(10,7) NULL AFTER Remarks, ADD COLUMN Longitude DECIMAL(10,7) NULL AFTER Latitude, ADD COLUMN PhotoPath VARCHAR(500) NULL AFTER Longitude, ADD COLUMN Source VARCHAR(10) NOT NULL DEFAULT ''Web'' AFTER PhotoPath',
    'SELECT 1') FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'clientvisit' AND column_name = 'Latitude');
PREPARE st FROM @s; EXECUTE st; DEALLOCATE PREPARE st;

-- =====================================================================
-- ATTENDANCE (Stage 2): punches + holidays. Daily status (P / AB / WO / WOP /
-- PH / HD / MP) is calculated from punches and the employee's shift.
-- =====================================================================
CREATE TABLE IF NOT EXISTS holidaymaster (
    HolidayId    INT AUTO_INCREMENT PRIMARY KEY,
    CompanyId    INT          NOT NULL,
    HolidayDate  DATE         NOT NULL,
    HolidayName  VARCHAR(100) NOT NULL,
    IsActive     TINYINT(1)   NOT NULL DEFAULT 1,
    CreatedOn    DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    KEY IX_Holiday_Company_Date (CompanyId, HolidayDate)
);

CREATE TABLE IF NOT EXISTS attendancelog (
    PunchId      BIGINT AUTO_INCREMENT PRIMARY KEY,
    CompanyId    INT          NOT NULL,
    EmployeeId   INT          NOT NULL,
    PunchTime    DATETIME     NOT NULL,
    PunchType    VARCHAR(5)   NULL,                       -- In / Out (manual punches); NULL = device decides by order
    Source       VARCHAR(10)  NOT NULL DEFAULT 'Device',  -- Device / Import / Manual / Mobile (employee app, server time)
    DeviceId     VARCHAR(30)  NULL,
    Reason       VARCHAR(300) NULL,                       -- required for manual punches
    IsActive     TINYINT(1)   NOT NULL DEFAULT 1,
    CreatedBy    INT          NULL,                       -- UserId (manual / import); NULL for device and mobile punches
    CreatedOn    DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    KEY IX_Punch_Company_Time (CompanyId, PunchTime),
    KEY IX_Punch_Employee_Time (EmployeeId, PunchTime)
);

-- =====================================================================
-- TASK MANAGEMENT (CRM): tasks / client visits assigned to employees,
-- optionally linked to a lead, with a status history for reporting
-- =====================================================================
CREATE TABLE IF NOT EXISTS taskmaster (
    TaskId            BIGINT AUTO_INCREMENT PRIMARY KEY,
    CompanyId         INT           NOT NULL,
    TaskNo            VARCHAR(20)   NULL,
    TaskType          VARCHAR(30)   NOT NULL,                  -- Client Visit / Lead Follow-up / Call / Meeting / Document Collection / Other
    Title             VARCHAR(200)  NOT NULL,
    Description       VARCHAR(2000) NULL,
    LeadId            BIGINT        NULL,
    AssignedTo        INT           NOT NULL,                  -- EmployeeId
    Priority          VARCHAR(10)   NOT NULL DEFAULT 'Medium', -- High / Medium / Low
    DueDate           DATETIME      NOT NULL,
    Status            VARCHAR(20)   NOT NULL DEFAULT 'Open',   -- Open / In Progress / Completed / Cancelled
    VisitAddress      VARCHAR(300)  NULL,                      -- client visit only
    VisitCity         VARCHAR(80)   NULL,
    ContactPerson     VARCHAR(100)  NULL,
    ContactMobile     VARCHAR(20)   NULL,
    CheckInTime       DATETIME      NULL,
    CheckOutTime      DATETIME      NULL,
    VisitOutcome      VARCHAR(40)   NULL,
    CompletionRemarks VARCHAR(1000) NULL,
    StartedOn         DATETIME      NULL,
    CompletedOn       DATETIME      NULL,
    IsActive          TINYINT(1)    NOT NULL DEFAULT 1,
    CreatedBy         INT           NULL,                      -- UserId who assigned
    CreatedOn         DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedOn         DATETIME      NULL,
    KEY IX_Task_Company_Status (CompanyId, Status),
    KEY IX_Task_AssignedTo (AssignedTo),
    KEY IX_Task_Lead (LeadId),
    KEY IX_Task_Due (DueDate)
);

CREATE TABLE IF NOT EXISTS taskupdate (
    TaskUpdateId   BIGINT AUTO_INCREMENT PRIMARY KEY,
    CompanyId      INT           NOT NULL,
    TaskId         BIGINT        NOT NULL,
    Status         VARCHAR(20)   NOT NULL,
    Remarks        VARCHAR(1000) NULL,
    UpdatedBy      INT           NULL,                         -- UserId
    UpdatedOn      DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
    KEY IX_TaskUpdate_Task (TaskId)
);

-- =====================================================================
-- FOLLOW-UPS (CRM): lead-wise follow-up schedule and results.
-- leadmaster.NextFollowUp is kept = earliest Pending follow-up of the lead.
-- =====================================================================
CREATE TABLE IF NOT EXISTS leadfollowup (
    FollowUpId      BIGINT AUTO_INCREMENT PRIMARY KEY,
    CompanyId       INT           NOT NULL,
    LeadId          BIGINT        NOT NULL,
    FollowUpType    VARCHAR(20)   NOT NULL,                    -- Call / WhatsApp / Meeting / Visit / Email / SMS
    FollowUpDate    DATETIME      NOT NULL,                    -- scheduled date & time
    AssignedTo      INT           NULL,                        -- EmployeeId (optional)
    Purpose         VARCHAR(300)  NULL,                        -- what to discuss
    Status          VARCHAR(20)   NOT NULL DEFAULT 'Pending',  -- Pending / Done / Cancelled
    Outcome         VARCHAR(40)   NULL,                        -- result when Done
    Remarks         VARCHAR(1000) NULL,                        -- discussion / cancel reason
    DoneOn          DATETIME      NULL,
    DoneBy          INT           NULL,                        -- UserId
    DoneByEmployeeId INT          NULL,                        -- EmployeeId when done / cancelled from the employee app
    NextFollowUpId  BIGINT        NULL,                        -- follow-up scheduled from this one
    IsActive        TINYINT(1)    NOT NULL DEFAULT 1,
    CreatedBy       INT           NULL,                        -- UserId
    CreatedByEmployeeId INT       NULL,                        -- EmployeeId when scheduled from the employee app
    CreatedOn       DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedOn       DATETIME      NULL,
    KEY IX_FollowUp_Company_Status (CompanyId, Status, FollowUpDate),
    KEY IX_FollowUp_Lead (LeadId),
    KEY IX_FollowUp_AssignedTo (AssignedTo)
);

-- One-time migration: an open lead that already has a NextFollowUp but no follow-up rows gets a pending follow-up
INSERT INTO leadfollowup (CompanyId, LeadId, FollowUpType, FollowUpDate, Purpose, Status, CreatedBy)
SELECT l.CompanyId, l.LeadId, 'Call', l.NextFollowUp, 'Follow-up (from lead record)', 'Pending', l.CreatedBy
FROM leadmaster l
WHERE l.IsActive = 1 AND l.NextFollowUp IS NOT NULL AND l.Stage NOT IN ('Rejected','Lost')
  AND NOT EXISTS (SELECT 1 FROM leadfollowup f WHERE f.LeadId = l.LeadId);

INSERT INTO departmentmaster (CompanyId, DepartmentName)
SELECT 1, t.n FROM (SELECT 'Administration' n UNION ALL SELECT 'Sales' UNION ALL SELECT 'Operations'
      UNION ALL SELECT 'Accounts' UNION ALL SELECT 'Human Resources' UNION ALL SELECT 'IT') t
WHERE NOT EXISTS (SELECT 1 FROM departmentmaster WHERE CompanyId = 1);

INSERT INTO designationmaster (CompanyId, DesignationName)
SELECT 1, t.n FROM (SELECT 'Director' n UNION ALL SELECT 'Manager' UNION ALL SELECT 'Team Leader'
      UNION ALL SELECT 'Executive' UNION ALL SELECT 'Sales Executive' UNION ALL SELECT 'Accountant' UNION ALL SELECT 'Office Assistant') t
WHERE NOT EXISTS (SELECT 1 FROM designationmaster WHERE CompanyId = 1);

INSERT INTO unitmaster (CompanyId, UnitName, UnitCode)
SELECT 1, 'Head Office', 'HO' FROM DUAL
WHERE NOT EXISTS (SELECT 1 FROM unitmaster WHERE CompanyId = 1);

INSERT INTO shiftmaster (CompanyId, ShiftName, StartTime, EndTime, GraceMinutes, HalfDayHours, FullDayHours, WeeklyOff)
SELECT 1, 'General', '09:30:00', '18:30:00', 15, 4, 8, 'Sunday' FROM DUAL
WHERE NOT EXISTS (SELECT 1 FROM shiftmaster WHERE CompanyId = 1);
