# BoundaRizz

Boundary management for Jeepney, Tricycle and UV Express operators. ASP.NET Core MVC (.NET 10), EF Core + SQL Server, ASP.NET Core Identity, Bootstrap 5.

## Requirements
- Visual Studio 2026 (ASP.NET and web development workload), or the .NET 10 SDK
- SQL Server: LocalDB (installed with Visual Studio), Express or Developer

## First run
In PowerShell, from this folder:

```powershell
powershell -ExecutionPolicy Bypass -File .\setup.ps1
dotnet run --project src/BoundaRizz.Web --launch-profile BoundaRizz
```

Open https://localhost:7180 and register an account. The repository ships **without** a generated migration; `setup.ps1` creates `Data/Migrations` on its first run. **Commit that folder** afterwards.

Manual equivalent (Visual Studio Package Manager Console, with BoundaRizz.Web as the default and startup project; first add the `Microsoft.EntityFrameworkCore.Tools` package):

```powershell
Add-Migration InitialCreate -OutputDir Data/Migrations
Update-Database
```

After changing an entity: `dotnet ef migrations add <Name> --project src/BoundaRizz.Web --output-dir Data/Migrations`.

## Database configuration
The default in `appsettings.json` uses LocalDB with Windows authentication (no password). For another server, keep the string out of Git:

```powershell
dotnet user-secrets set "ConnectionStrings:Default" "Server=.\SQLEXPRESS;Database=BoundaRizz;Trusted_Connection=True;TrustServerCertificate=True" --project src/BoundaRizz.Web
```

## How the money is calculated
- A day is charged when the vehicle has an assigned driver, is active, is not marked rest or maintenance, and that weekday's rate is above 0.
- Today counts as due. Rates, assignments and inactive periods are dated, so later changes do not alter earlier days unless you back-date them.
- A payment with a *boundary date* settles that day first. The rest pays that driver's oldest unpaid days on that vehicle; anything left is credit for later days.
- One driver's money never pays another driver's days.
- Balances are calculated, not stored, so editing or deleting a payment corrects them automatically.
- A day with money applied to it cannot be marked rest or maintenance.
- **Monthly report:** Expected = charges dated in the month up to today. Collected = cash received in the month. Outstanding = all unpaid days as of month end (or today). Net income = Collected − Maintenance.
- With a driver filter, maintenance counts for the dates that driver held the vehicle.

## Reminders
A background service checks every hour while the site is running, and also when you open the dashboard or Reminders page. It raises in-app notifications at 30 days, 7 days and overdue. It does not send email or SMS. On IIS, enable *Always Running* if checks should continue while nobody is browsing.

## Tests
```powershell
dotnet run --project tests/BoundaRizz.Tests
```
Covers the ledger, carry-over, driver history rules, reports, reminders, upload checks and exporters. It does not cover SQL Server or EF Core; see `docs/TESTING.md`.
powershell -ExecutionPolicy Bypass -File .\setup.ps1
## Deployment
1. `dotnet publish src/BoundaRizz.Web -c Release -o publish`
2. Set the environment variable `ConnectionStrings__Default` on the server.
3. Host behind IIS (with the .NET 10 Hosting Bundle) over HTTPS.
4. Give the app pool write access to `App_Data` (receipts) and back it up with the database.
5. Apply schema changes with a reviewed script: `dotnet ef migrations script --idempotent --project src/BoundaRizz.Web -o schema.sql`

The app has no password reset or email confirmation; add an email sender before opening it to the public.

## Git and GitHub
Branches: `main` (stable), `develop` (integration), `feature/<module>`.

```bash
git switch develop
git switch -c feature/sms-reminders
git commit -m "Add SMS reminder sender"
git switch develop && git merge --no-ff feature/sms-reminders
git switch main && git merge --no-ff develop && git tag v1.1.0
```

Publish to a new, empty public repository:

```bash
git remote add origin https://github.com/<your-username>/BoundaRizz.git
git push -u origin --all
git push origin --tags
```

Before pushing, set your own name on the commits:
```bash
git config user.name "Your Name"
git config user.email "you@example.com"
git rebase -r --root --exec "git commit --amend --no-edit --reset-author"
git tag -f v1.0.0 main
```

Never commit passwords, connection strings with credentials, or `App_Data`.

## More
- [Architecture, ERD and folders](docs/ARCHITECTURE.md)
- [What has been tested, and a checklist for your machine](docs/TESTING.md)
