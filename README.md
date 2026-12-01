# Script_CRM_Frontend_dotnet

ScriptCRM – loan / lead CRM built with **ASP.NET Core 9 MVC + MySQL**.

* **Web portal** (HR / admin): leads, follow-ups, verification, documents, bank applications, approvals, disbursements,
  employees, HR masters, attendance, tasks and reports.
* **Employee API** (`/api/employee/...`, Bearer token) for the employee mobile app: login, my tasks, my follow-ups,
  attendance punch in / out. Full reference: [`Docs/Employee_API.md`](Docs/Employee_API.md),
  Postman collection: [`Docs/ScriptCRM_Employee_API.postman_collection.json`](Docs/ScriptCRM_Employee_API.postman_collection.json).

## Project layout

```
ScriptCRMApp.sln
ScriptCRMApp/            ASP.NET Core project
  Controllers/           MVC controllers + EmployeeApiController*.cs (employee API)
  Models/  Views/  wwwroot/
  Database/              ScriptCRM_Schema.sql (full schema), SampleData.sql, dated migration scripts
Docs/                    API documentation + Postman collection
```

## Setup

1. Install the **.NET 9 SDK**.
2. Create the database: run `ScriptCRMApp/Database/ScriptCRM_Schema.sql` on MySQL 8
   (then any dated scripts in `Database/`, e.g. `2026-12-01_EmployeeFollowups.sql`, if the DB already existed).
   Default login: `admin` / `admin123` – change it.
3. Connection string (kept out of git):
   ```bash
   cd ScriptCRMApp
   cp appsettings.Secrets.example.json appsettings.Secrets.json   # then edit host / user / password
   ```
   Alternatively set the environment variable `ConnectionStrings__WebPortalMYSQLConnection`.
4. Run:
   ```bash
   cd ScriptCRMApp
   dotnet run --launch-profile http        # http://localhost:5140
   ```

## Publish (for IIS / FileZilla upload)

```bash
cd ScriptCRMApp
dotnet publish -c Release -o ../publish/ScriptCRMApp
rm -f ../publish/ScriptCRMApp/appsettings.Development.json
```
Upload the contents of `publish/ScriptCRMApp/` (it includes `appsettings.Secrets.json` from your machine).
On the server: ASP.NET Core 9 Hosting Bundle, app pool "No Managed Code", write permission on `App_Data`.
When updating, put an `app_offline.htm` in the site folder first and never delete the server's `App_Data`
(uploads + login keys).
