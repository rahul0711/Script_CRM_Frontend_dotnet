# ScriptCRM – Employee API (v1)

JSON REST API used by the **employee mobile app**: an employee logs in, sees the tasks HR assigned to them,
accepts / completes / cancels them, works on the lead follow-ups assigned to them (call / WhatsApp the customer,
record the outcome, book the next follow-up, reschedule), and marks their own attendance (Punch In / Punch Out).

HR / admin work (creating employees, leads, assigning tasks and follow-ups, reports) happens in the ScriptCRM **web portal**, not in this API.

---

## 1. Basics

| Item | Value |
|---|---|
| Base URL (local) | `http://localhost:5140` |
| Base URL (live) | `https://<your-domain>` |
| Format | JSON in, JSON out. Send header `Content-Type: application/json` on POST |
| Auth | `Authorization: Bearer <accessToken>` on every call except `/login` |
| Token lifetime | 7 days (`expiresIn` = 604800 seconds). There is no refresh token → log in again when you get **401** |
| Time zone | All times are **server local time** (India, IST). Formats: `yyyy-MM-ddTHH:mm[:ss]`, `yyyy-MM-dd`, display text like `08-Dec-2026 11:00 AM` |
| JSON property names | As shown in the examples (task / employee data is PascalCase, e.g. `TaskId`; envelope and attendance fields are camelCase, e.g. `success`, `nextPunch`). Request bodies are **case-insensitive** |

### Response envelope

Every response has `success` (true / false). Errors always look like:

```json
{ "success": false, "message": "Human readable reason – show this to the user." }
```

### HTTP status codes

| Code | Meaning | What the app should do |
|---|---|---|
| 200 | OK | Use `data` |
| 400 | Invalid input (missing remarks, bad value…) | Show `message` |
| 401 | Not logged in / token expired / password changed / employee deactivated | Clear token, go to Login screen |
| 403 | Logged in but not allowed (account inactive, not on attendance rolls) | Show `message` |
| 404 | Task / follow-up not found **or not assigned to you** | Show `message`, go back to list |
| 409 | Action not possible in the current state (already accepted, already punched in, task / follow-up already completed…) | Show `message`, then reload the screen data |
| 429 | Too many login attempts (more than 10 per minute from one IP) | Ask the user to wait a minute |
| 500 | Server error | "Something went wrong, try again" |

> 401 responses from an expired/invalid token may have an **empty body** – handle 401 by status code, not by body.

---

## 2. Authentication

### 2.1 Login — `POST /api/employee/login`

No token needed. Username and password are set by HR on the employee's record in the web portal
(Employee → Edit → *Employee Login Details*). Usernames are not case-sensitive.

**Body**
```json
{ "username": "rahul", "password": "Secret@123" }
```

**200 OK**
```json
{
  "success": true,
  "message": "Login successful.",
  "tokenType": "Bearer",
  "accessToken": "CfDJ8N...very-long-string...",
  "expiresIn": 604800,
  "expiresOn": "2026-12-07T09:53:47.1289537Z",
  "employee": {
    "EmployeeId": 5,
    "EmpCode": "EMP0005",
    "EmployeeName": "Rahul Sharma",
    "Username": "rahul",
    "Mobile": "9876543210",
    "Email": "rahul@example.com",
    "DepartmentName": "Sales",
    "DesignationName": "Field Executive",
    "CompanyId": 1,
    "CompanyName": "Script India"
  }
}
```

**Errors**
| Code | message |
|---|---|
| 400 | `Enter username and password.` |
| 401 | `Invalid username or password.` |
| 403 | `Your employee account is not active. Contact HR.` |
| 429 | (empty body) too many attempts |

**App:** store `accessToken` securely (Keychain / Keystore / secure storage) and send it as
`Authorization: Bearer <accessToken>` on every other call. Save `expiresOn`; when it has passed or any call returns 401, go to Login.
There is no logout endpoint – logging out = delete the stored token.

### 2.2 My profile — `GET /api/employee/me`

**200 OK**
```json
{ "success": true, "data": { "EmployeeId": 5, "EmpCode": "EMP0005", "EmployeeName": "Rahul Sharma", "Username": "rahul",
  "Mobile": "9876543210", "Email": "rahul@example.com", "DepartmentName": "Sales", "DesignationName": "Field Executive",
  "CompanyId": 1, "CompanyName": "Script India" } }
```
Use on app start to check the saved token is still valid (401 → Login).

---

## 3. Tasks

HR assigns tasks in the web portal. The employee only ever sees **their own** tasks – the employee is taken from the token.

### Task values

| Field | Values |
|---|---|
| `TaskType` | `Client Visit`, `Lead Follow-up`, `Call`, `Meeting`, `Document Collection`, `Other` |
| `Priority` | `High`, `Medium`, `Low` |
| `Status` | `Open` (new, not accepted) → `In Progress` (accepted) → `Completed` or `Cancelled` |
| `VisitOutcome` (Client Visit only) | `Interested`, `Documents Collected`, `Follow-up Required`, `Not Interested`, `Customer Not Available`, `Converted` |

### Task lifecycle

```
           accept                   status=Completed
  Open ───────────────► In Progress ─────────────────► Completed
    │                        │
    │  status=Completed      │ status=Cancelled
    ├────────────────────────┼─────────────────────────► Cancelled
    └─ status=Cancelled ─────┘
```
* An employee can complete or cancel straight from `Open` (accepting first is optional but recommended).
* `Completed` / `Cancelled` are final for the employee – only HR can reopen a task.
* A task is **overdue** when it is Open / In Progress and its due date-time has passed (`IsOverdue: true`).

### 3.1 My tasks list — `GET /api/employee/tasks`

**Query parameters (all optional)**

| Param | Description |
|---|---|
| `view` | `all` (default), `pending` (Open + In Progress), `open`, `progress`, `overdue`, `today` (pending and due today), `completed`, `cancelled` |
| `type` | One TaskType, e.g. `Client Visit` |
| `q` | Search in task no, title, customer name, lead no |
| `fromDate`, `toDate` | Due date range, `yyyy-MM-dd` |
| `page` | Page number, default 1 |
| `pageSize` | 1–100, default 20 |

Sort: overdue first, then nearest due date. For `completed` / `cancelled`: latest closed first.

Example: `GET /api/employee/tasks?view=pending&page=1&pageSize=20`

**200 OK**
```json
{
  "success": true,
  "total": 1,
  "page": 1,
  "pageSize": 20,
  "data": [
    {
      "TaskId": 6,
      "TaskNo": "TSK-2611-00006",
      "TaskType": "Lead Follow-up",
      "Title": "Meeting with customer",
      "LeadId": 7,
      "LeadText": "LD-2611-00007 - Nisha Nayak",
      "AssignedTo": 5,
      "EmployeeName": "Rahul Sharma (EMP0005)",
      "Priority": "Medium",
      "DueDate": "08-Dec-2026 11:00 AM",
      "Status": "Open",
      "IsOverdue": false,
      "CompletedOn": "",
      "VisitOutcome": "",
      "AssignedByName": "Administrator",
      "CreatedOn": "30-Nov-2026",
      "ContactPerson": "Nisha Nayak",
      "ContactMobile": "8155061311",
      "VisitCity": ""
    }
  ]
}
```
Errors: 400 `view must be one of: …`, 400 `type must be one of: …`.
Load more: keep increasing `page` while `page * pageSize < total`.

### 3.2 Tab counts — `GET /api/employee/tasks/counts`

For badges on the tabs / home screen.
```json
{ "success": true, "data": { "pending": 3, "open": 2, "progress": 1, "overdue": 1, "today": 1, "completed": 10, "cancelled": 0, "all": 13 } }
```

### 3.3 Task details — `GET /api/employee/tasks/{id}`

**200 OK**
```json
{
  "success": true,
  "data": {
    "TaskId": 6,
    "TaskNo": "TSK-2611-00006",
    "TaskType": "Client Visit",
    "Title": "Collect salary slips",
    "Description": "Collect last 3 months salary slips and bank statement",
    "LeadId": 7,
    "AssignedTo": 5,
    "Priority": "High",
    "DueDate": "2026-12-08T11:00",
    "Status": "Open",
    "VisitAddress": "12, MG Road",
    "VisitCity": "Ahmedabad",
    "ContactPerson": "Nisha Nayak",
    "ContactMobile": "8155061311",
    "LeadText": "LD-2611-00007 - Nisha Nayak (8155061311)",
    "EmployeeName": "Rahul Sharma (EMP0005)",
    "EmployeeMobile": "9876543210",
    "CheckInTime": "",
    "CheckOutTime": "",
    "VisitOutcome": "",
    "CompletionRemarks": "",
    "StartedOn": "",
    "CompletedOn": "",
    "AssignedByName": "Administrator",
    "CreatedOn": "30-Nov-2026 11:05 AM",
    "IsOverdue": false
  },
  "history": [
    { "Status": "Open", "Remarks": "Assigned to Rahul Sharma · due 08-Dec-2026 11:00 AM", "UpdatedByName": "Administrator", "UpdatedOn": "30-Nov-2026 11:05 AM" }
  ],
  "actions": {
    "canAccept": true,
    "canComplete": true,
    "canCancel": true,
    "needsVisitDetails": true,
    "visitOutcomes": ["Interested", "Documents Collected", "Follow-up Required", "Not Interested", "Customer Not Available", "Converted"]
  }
}
```
* `DueDate`, `CheckInTime`, `CheckOutTime` here are ISO (`yyyy-MM-ddTHH:mm`); in the list they are display text.
* `history` is newest first. Statuses in history: `Open`, `Accepted`, `In Progress`, `Note`, `Reassigned`, `Completed`, `Cancelled`, `Reopened`.
* **Use `actions` to decide which buttons to show.** `needsVisitDetails: true` → the Complete form must ask for visit outcome + check-in (+ optional check-out).
* `ContactMobile` → "Call" button; `VisitAddress` + `VisitCity` → "Open in Maps".

Errors: 404 `Task not found.` (also when the task belongs to someone else).

### 3.4 Accept a task — `POST /api/employee/tasks/{id}/accept`

Moves `Open` → `In Progress` and records the start time. Body is optional.
```json
{ "remarks": "On my way" }
```
**200 OK**
```json
{ "success": true, "message": "Task accepted.", "id": 6, "status": "In Progress" }
```
| Code | message |
|---|---|
| 404 | `Task not found.` |
| 409 | `You have already accepted this task.` / `This task is completed.` / `This task was changed just now. Refresh and try again.` |
| 400 | `Remarks can be at most 1000 characters.` |

### 3.5 Complete / cancel a task — `POST /api/employee/tasks/{id}/status`

| Field | Required | Notes |
|---|---|---|
| `status` | yes | `Completed` or `Cancelled` (also accepted: `complete`, `done`, `cancel`, `canceled`) |
| `remarks` | yes | What was done / reason for cancelling. Max 1000 chars |
| `outcome` | Client Visit + Completed | One of the VisitOutcome values |
| `checkIn` | Client Visit + Completed | `yyyy-MM-ddTHH:mm`, not in the future. Can be skipped only if already recorded |
| `checkOut` | optional | `yyyy-MM-ddTHH:mm`, not before check-in, not in the future |

**Complete (normal task)**
```json
{ "status": "Completed", "remarks": "Called the customer, documents will be sent tomorrow." }
```
**Complete (Client Visit)**
```json
{ "status": "Completed", "remarks": "Met customer, collected documents.", "outcome": "Documents Collected",
  "checkIn": "2026-12-08T10:45", "checkOut": "2026-12-08T11:30" }
```
**Cancel**
```json
{ "status": "Cancelled", "remarks": "Customer not reachable, number switched off." }
```
**200 OK**
```json
{ "success": true, "message": "Task completed.", "id": 6, "status": "Completed" }
```
| Code | message (examples) |
|---|---|
| 400 | `status must be Completed or Cancelled. Use /accept to start a task.` |
| 400 | `Enter remarks: what was done.` / `Enter the reason for cancelling.` |
| 400 | `Select the visit outcome: Interested, …` / `Enter check-in time (yyyy-MM-ddTHH:mm).` / `Check-in cannot be in the future.` / `Check-out cannot be before check-in.` |
| 404 | `Task not found.` |
| 409 | `This task is already completed. Ask HR to reopen it.` |

Completing / cancelling a task linked to a lead also writes an entry in the lead's activity timeline (visible to HR).

---

## 4. Follow-ups

A **follow-up** is a scheduled contact with a lead (customer): a call, WhatsApp, meeting… HR schedules it in the web portal and
assigns it to an employee. The employee sees **only the follow-ups assigned to them**, contacts the customer, and records the result.

### Follow-up values

| Field | Values |
|---|---|
| `FollowUpType` | `Call`, `WhatsApp`, `Meeting`, `Visit`, `Email`, `SMS` |
| `Status` | `Pending` → `Done` or `Cancelled` (final; only HR can change it afterwards) |
| `Outcome` (when Done) | `Interested`, `Call Back Later`, `Documents Pending`, `Not Reachable`, `Busy / No Answer`, `Not Interested`, `Converted`, `Wrong Number` |
| Lead `Stage` | `New Lead`, `Verification`, `Documents`, `Bank Application`, `Approved`, `Disbursed`, `Rejected`, `Lost` |
| Lead `Priority` | `Hot`, `Warm`, `Cold` |

A follow-up is **overdue** when it is Pending and its date-time has passed (`IsOverdue: true`).

What happens automatically when the employee records a result (same rules as HR's screen):
* outcome `Interested` or `Documents Pending` → a `New Lead` moves to stage `Verification`;
* `closeLead: true` (only with outcome `Not Interested` or `Wrong Number`) → the lead is closed as `Lost` and all its other pending follow-ups are cancelled;
* everything is written to the lead's activity timeline with the employee's name, and the lead's "next follow-up" date is updated.

### 4.1 My follow-ups — `GET /api/employee/followups`

| Param | Description |
|---|---|
| `view` | `all` (default), `today` (pending, due today), `overdue`, `upcoming` (pending, from tomorrow), `pending`, `done`, `cancelled` |
| `type` | One FollowUpType |
| `q` | Search lead no, customer name, mobile, purpose |
| `leadId` | Only this lead |
| `fromDate`, `toDate` | Follow-up date range, `yyyy-MM-dd` |
| `page`, `pageSize` | Default 1 / 20, pageSize max 100 |

Sort: `today` / `overdue` / `upcoming` / `pending` → earliest first; `all` / `done` / `cancelled` → latest first.

Example: `GET /api/employee/followups?view=today`

**200 OK**
```json
{
  "success": true,
  "total": 1,
  "page": 1,
  "pageSize": 20,
  "data": [
    {
      "FollowUpId": 15,
      "LeadId": 4,
      "LeadNo": "LD-2611-00004",
      "CustomerName": "Shree Traders",
      "Mobile": "9898012345",
      "Stage": "New Lead",
      "LeadPriority": "Warm",
      "FollowUpType": "Call",
      "FollowUpDate": "02-Dec-2026 10:30 AM",
      "AssignedTo": 5,
      "EmployeeName": "Rahul Sharma (EMP0005)",
      "Purpose": "First follow-up",
      "Status": "Pending",
      "IsOverdue": false,
      "Outcome": "",
      "Remarks": "",
      "DoneOn": "",
      "DoneByName": "",
      "CreatedByName": "Administrator"
    }
  ]
}
```
Errors: 400 `view must be one of: …`, 400 `type must be one of: …`.

### 4.2 Tab counts — `GET /api/employee/followups/counts`
```json
{ "success": true, "data": { "today": 1, "overdue": 0, "upcoming": 1, "pending": 2, "done": 7, "cancelled": 1, "all": 10, "doneToday": 0 } }
```

### 4.3 Follow-up details — `GET /api/employee/followups/{id}`

**200 OK**
```json
{
  "success": true,
  "data": { "FollowUpId": 15, "LeadId": 4, "LeadNo": "LD-2611-00004", "CustomerName": "Shree Traders", "Mobile": "9898012345",
            "Stage": "New Lead", "LeadPriority": "Warm", "FollowUpType": "Call", "FollowUpDate": "02-Dec-2026 10:30 AM",
            "AssignedTo": 5, "EmployeeName": "Rahul Sharma (EMP0005)", "Purpose": "First follow-up", "Status": "Pending",
            "IsOverdue": false, "Outcome": "", "Remarks": "", "DoneOn": "", "DoneByName": "", "CreatedByName": "Administrator" },
  "followUpDateIso": "2026-12-02T10:30",
  "lead": {
    "LeadId": 4, "LeadNo": "LD-2611-00004", "CustomerName": "Shree Traders", "Mobile": "9898012345", "AltMobile": "9898012346",
    "Email": "info@example.com", "Address": "Plot 12, GIDC", "City": "Vapi", "Stage": "New Lead", "Priority": "Warm",
    "RequiredAmount": 200000.00, "LoanTypeName": "Business Loan", "NextFollowUp": "02-Dec-2026 10:30 AM"
  },
  "history": [
    { "FollowUpId": 9, "FollowUpType": "Call", "FollowUpDate": "25-Nov-2026 11:00 AM", "Status": "Done", "Outcome": "Call Back Later",
      "Remarks": "Asked to call next week", "DoneOn": "25-Nov-2026 11:12 AM", "DoneByName": "Rahul Sharma", "...": "same fields as the list" }
  ],
  "actions": {
    "canComplete": true,
    "canCancel": true,
    "canReschedule": true,
    "types": ["Call", "WhatsApp", "Meeting", "Visit", "Email", "SMS"],
    "outcomes": ["Interested", "Call Back Later", "Documents Pending", "Not Reachable", "Busy / No Answer", "Not Interested", "Converted", "Wrong Number"],
    "closeLeadOutcomes": ["Not Interested", "Wrong Number"]
  }
}
```
* `history` = the lead's **other** follow-ups (any employee), latest first – show it as "previous conversations".
* Buttons: **Call** → `tel:<Mobile>`; **WhatsApp** → `https://wa.me/91<Mobile>` (10-digit Indian number; add the country code); **Map** → `Address, City`.
* Use `actions` to show / hide *Mark done*, *Cancel*, *Reschedule*; fill pickers from `types`, `outcomes`; show the "Close lead as Lost" switch only when the chosen outcome is in `closeLeadOutcomes`.
* `followUpDateIso` pre-fills the reschedule date picker.

Errors: 404 `Follow-up not found.` (also when it is assigned to someone else).

### 4.4 Record the result — `POST /api/employee/followups/{id}/complete`

| Field | Required | Notes |
|---|---|---|
| `action` | yes | `Done` or `Cancelled` (also: `done`, `complete`, `completed`, `cancel`, `canceled`) |
| `outcome` | when Done | One of the Outcome values |
| `remarks` | yes | What was discussed / why cancelled. Max 1000 |
| `next` | optional | Book the next follow-up of this lead, assigned to **me**: `{ "date": "yyyy-MM-ddTHH:mm", "type": "Call", "purpose": "..." }`. `type` optional (default = same type), `purpose` optional (max 300), date not in the past |
| `closeLead` | optional | `true` closes the lead as **Lost** – only with `action: Done` and outcome `Not Interested` / `Wrong Number`; cannot be combined with `next` |

**Done + next follow-up (most common)**
```json
{
  "action": "Done",
  "outcome": "Call Back Later",
  "remarks": "Customer busy in a meeting, asked to call tomorrow afternoon.",
  "next": { "date": "2026-12-03T15:00", "type": "Call", "purpose": "Discuss loan amount" }
}
```
**Done, customer interested (lead moves to Verification)**
```json
{ "action": "Done", "outcome": "Interested", "remarks": "Wants 2 lakh business loan, will share documents." }
```
**Done, not interested → close lead**
```json
{ "action": "Done", "outcome": "Not Interested", "remarks": "Already took a loan from another bank.", "closeLead": true }
```
**Cancel**
```json
{ "action": "Cancelled", "remarks": "Duplicate follow-up, already spoke yesterday." }
```

**200 OK**
```json
{ "success": true, "message": "Follow-up marked done. Next follow-up scheduled for 03-Dec-2026 03:00 PM.",
  "id": 15, "status": "Done", "nextFollowUpId": 17, "leadClosed": false }
```
`nextFollowUpId` is `null` when no next follow-up was booked. Messages: `Follow-up marked done.`, `Follow-up cancelled.`, `Follow-up saved and lead closed as Lost.`

| Code | message (examples) |
|---|---|
| 400 | `action must be Done or Cancelled.` |
| 400 | `Select the outcome: Interested, …` / `Enter what was discussed.` / `Enter the reason for cancelling.` |
| 400 | `Close lead is allowed only with action Done and outcome Not Interested or Wrong Number.` / `A closed lead cannot have a next follow-up.` |
| 400 | `Enter the next follow-up date and time (yyyy-MM-ddTHH:mm).` / `Next follow-up cannot be in the past.` / `next.type must be one of: …` |
| 404 | `Follow-up not found.` |
| 409 | `This follow-up is already done.` / `This follow-up was changed just now. Refresh and try again.` |

**App tip:** for outcomes `Call Back Later`, `Not Reachable`, `Busy / No Answer` pre-open the "next follow-up" section (the customer must be contacted again).

### 4.5 Reschedule — `POST /api/employee/followups/{id}/reschedule`

Move my **pending** follow-up to another date-time (optionally change type / purpose).

| Field | Required | Notes |
|---|---|---|
| `date` | yes | `yyyy-MM-ddTHH:mm`, not in the past |
| `type` | no | New FollowUpType (omit = keep) |
| `purpose` | no | New purpose, max 300 (omit = keep, `""` = clear) |
| `reason` | no | Why it is moved, max 300 – shown in the lead's timeline |

```json
{ "date": "2026-12-04T11:00", "reason": "Customer travelling till Thursday" }
```
**200 OK**
```json
{ "success": true, "message": "Follow-up moved to 04-Dec-2026 11:00 AM.", "id": 15, "followUpDate": "2026-12-04T11:00" }
```
| Code | message |
|---|---|
| 400 | `Enter the new date and time (yyyy-MM-ddTHH:mm).` / `Follow-up date and time cannot be in the past.` / `type must be one of: …` |
| 404 | `Follow-up not found.` |
| 409 | `Only a pending follow-up can be rescheduled. This one is done.` |

---

## 5. Attendance

The employee punches from the app. **The punch time is always the server's current time** – the app never sends a time.
Punches are stored with source `Mobile` and are counted exactly like biometric-device punches.

### Rules
* Punches alternate **In → Out → In → Out**. First punch of the day = In, last = Out.
* The "attendance day" starts 4 hours before the shift start (so a night-shift Out at 02:00 counts for the previous day).
* At least 1 minute between punches; max 10 punches per day.
* Punching on a weekly off / holiday is allowed – that day counts as `WOP` (worked on off-day).
* Status is calculated from first In / last Out and the shift: worked ≥ full-day hours → `P`; ≥ half-day hours → `HD`; less → `AB`;
  only one punch after the day is over → `MP` (miss punch – HR can fix it). Late = In after shift start + grace minutes.

### Attendance status codes

| `status` | `statusText` | Meaning |
|---|---|---|
| `P` | Present | Full day worked |
| `HD` | Half Day | Between half-day and full-day hours |
| `AB` | Absent | No punch (or too few hours) on a working day |
| `WO` | Weekly Off | Shift's weekly off day (also shown for future dates) |
| `WOP` | Worked on Off-day | Punched In and Out on a weekly off / holiday |
| `PH` | Holiday | Company holiday (also shown for future dates) |
| `MP` | Miss Punch | Only one punch, day is over |
| `IN` | Punched In (on duty) | Today: punched in, not yet out |
| `-` | Not on rolls | Before joining date / after leaving date |
| `""` (empty) | Upcoming | Today before shift end with no punch, or a future working day |

### 5.1 Today — `GET /api/employee/attendance/today`

Use for the home / attendance screen: show the big **Punch In** or **Punch Out** button from `nextPunch`.

**200 OK**
```json
{
  "success": true,
  "data": {
    "date": "2026-12-01",
    "dateText": "01-Dec-2026 (Tue)",
    "isWeeklyOff": false,
    "holiday": "",
    "status": "IN",
    "statusText": "Punched In (on duty)",
    "inTime": "09:52 AM",
    "outTime": "",
    "workMinutes": 0,
    "lateMinutes": 22,
    "punches": [
      { "time": "09:52 AM", "at": "2026-12-01T09:52:07", "type": "In", "source": "Mobile" }
    ],
    "nextPunch": "Out",
    "canPunch": true,
    "shift": {
      "name": "General",
      "start": "09:30 AM",
      "end": "06:30 PM",
      "graceMinutes": 15,
      "fullDayHours": 8.00,
      "halfDayHours": 4.00,
      "weeklyOff": ["Sunday"]
    }
  }
}
```
* `lateMinutes` is counted from shift start, but only when In is after start + grace (09:52 > 09:30 + 15 min → 22 minutes late). With In at 09:40 it would be 0.
* `canPunch: false` → hide/disable the button.
* `isWeeklyOff` / `holiday` → show a banner ("Today is your weekly off").

Errors: 403 `You are not on the attendance rolls today.`

### 5.2 Punch — `POST /api/employee/attendance/punch`

Body is optional. Sending `type` is recommended: the server rejects it if it does not match the expected next punch,
which protects against double taps and stale screens.
```json
{ "type": "In", "remarks": "Reached office" }
```
or an empty body `{}` → server decides In / Out.

**200 OK**
```json
{
  "success": true,
  "message": "Punched In at 09:52 AM.",
  "type": "In",
  "time": "2026-12-01T09:52:07",
  "data": { "...same object as /attendance/today...": "" }
}
```
On a weekly off the message adds: `Today is your weekly off – it will count as Worked on Off-day (WOP).`
Use the returned `data` to refresh the screen (no need to call /today again).

| Code | message (examples) |
|---|---|
| 400 | `type must be In or Out (or leave it empty).` / `Remarks can be at most 300 characters.` |
| 403 | `You are not on the attendance rolls today.` |
| 409 | `You have not punched in today. Next punch is In.` |
| 409 | `You are already punched in (09:52 AM). Next punch is Out.` |
| 409 | `You are already punched out (06:35 PM). Next punch is In.` |
| 409 | `You punched just now (09:52 AM). Wait a minute.` / `Too many punches today. Contact HR.` |

On 409 → show the message and reload `/attendance/today`.

### 5.3 Month register — `GET /api/employee/attendance/month?month=yyyy-MM`

`month` optional (default: current month). Example: `/api/employee/attendance/month?month=2026-11`

**200 OK**
```json
{
  "success": true,
  "month": "2026-11",
  "monthText": "November 2026",
  "shift": { "name": "General", "start": "09:30 AM", "end": "06:30 PM", "graceMinutes": 15, "fullDayHours": 8.00, "halfDayHours": 4.00, "weeklyOff": ["Sunday"] },
  "totals": { "P": 19, "AB": 2, "WO": 3, "WOP": 1, "PH": 2, "HD": 1, "MP": 1, "OT": 2, "Late": 1, "PresentDays": 20.5 },
  "days": [
    { "date": "2026-11-01", "dateText": "01-Nov-2026 (Sun)", "day": "Sun", "isWeeklyOff": true, "holiday": "",
      "status": "WO", "statusText": "Weekly Off", "inTime": "", "outTime": "", "workMinutes": 0,
      "lateMinutes": 0, "earlyMinutes": 0, "otMinutes": 0, "punches": "" },
    { "date": "2026-11-02", "dateText": "02-Nov-2026 (Mon)", "day": "Mon", "isWeeklyOff": false, "holiday": "",
      "status": "P", "statusText": "Present", "inTime": "09:28 AM", "outTime": "06:41 PM", "workMinutes": 553,
      "lateMinutes": 0, "earlyMinutes": 0, "otMinutes": 0, "punches": "09:28 AM, 06:41 PM (App)" }
  ]
}
```
* `days` has one entry per calendar day of the month.
* `totals`: P / AB / WO / WOP / PH / HD / MP = number of days; `OT` = days with overtime (≥ 30 min); `Late` = late days; `PresentDays` = P + WOP + HD/2.
* `punches` text: `(App)` = mobile punch, `(M)` = manual punch added by HR, nothing = device.
* If the employee was not on the rolls that month: `{ "success": true, "month": "...", "message": "You were not on the rolls in this month.", "days": [], "totals": null }`.

Errors: 400 `month must be like 2026-12.`

---

## 6. Suggested app screens

1. **Login** – username, password → `POST /login`. Save token + employee.
2. **Home** – greeting (`employee.EmployeeName`), today's attendance card (`GET /attendance/today`) with a Punch In / Punch Out button, task counts (`GET /tasks/counts`) and follow-up counts (`GET /followups/counts`: today / overdue).
3. **Tasks** – tabs Pending / Today / Overdue / Completed (`GET /tasks?view=…`), pull-to-refresh, infinite scroll; badge numbers from `/tasks/counts`; overdue rows in red; priority chip.
4. **Task detail** – all fields, call / map buttons, history timeline; buttons from `actions`:
   *Accept* → `POST /accept`; *Complete* → form (remarks; for Client Visit: outcome picker from `actions.visitOutcomes`, check-in/out time pickers defaulting to now) → `POST /status`; *Cancel* → reason dialog → `POST /status`.
5. **Follow-ups** – tabs Today / Overdue / Upcoming / Done (`GET /followups?view=…`, badges from `/followups/counts`); detail screen
   (`GET /followups/{id}`) with customer card, Call / WhatsApp / Map buttons, previous conversations (`history`); actions:
   *Mark done* → form (outcome picker, remarks, optional "next follow-up" date-time + type, "close lead" switch for Not Interested / Wrong Number) → `POST /complete`;
   *Cancel* → reason → `POST /complete` with `action: Cancelled`; *Reschedule* → date-time picker + reason → `POST /reschedule`.
6. **Attendance** – month calendar (`GET /attendance/month`), colour per status code, totals row, tap a day for in/out/work hours.
7. **Profile** – `GET /me`, Logout (delete token).

Global: attach the Bearer token to every request; on **401** clear the token and open Login; show `message` from error responses; reload data after any 409.

---

## 7. Postman

Import `ScriptCRM_Employee_API.postman_collection.json` (in the same `Docs` folder as this file) (Postman → Import). Set the collection variable `baseUrl`
(default `http://localhost:5140`). Run **Login** first – its script saves the token into `{{token}}` and every other request uses it automatically
(collection Authorization = Bearer `{{token}}`).

Manual way: in each request → **Authorization** tab → Type **Bearer Token** → paste `accessToken`; Body → **raw** → **JSON**.

---

## 8. Server-side notes (for reference)

* Employee login uses `employeemaster.Username` / `PasswordHash` (ASP.NET Identity hash). HR sets them on the employee form; leaving the password blank on edit keeps the current one.
* Changing the password or deactivating the employee makes existing tokens invalid immediately (401).
* Employee tokens cannot open HR web pages, and the HR web login cannot call this API.
* Follow-ups done / scheduled from the app are stored with `leadfollowup.DoneByEmployeeId` / `CreatedByEmployeeId`
  (SQL: `Database/2026-12-01_EmployeeFollowups.sql`, must be run once before deploying).
* Source code (project `ScriptCRMApp`): `Controllers/EmployeeApiController.cs` (login, profile, tasks),
  `Controllers/EmployeeApiController.Followups.cs` (follow-ups) and `Controllers/EmployeeApiController.Attendance.cs` (attendance).
