# Testing

## Done during development
- `tests/BoundaRizz.Tests`: 20 calculation and rule tests, all passing.
- Browser run of register, login, CRUD, partial and repeated payments, carry-over, rest days, driver replacement, uploads, reminders, exports, phone layout and cross-account access. This ran against a **temporary in-memory substitute for Entity Framework**, because NuGet and SQL Server were unavailable.

## Not yet verified
Package restore, the real EF Core model, migrations, SQL Server queries and constraints, and Identity's EF store.

## Checklist for your machine
1. `setup.ps1` finishes without errors.
2. Register, log out, log in.
3. Add a driver and a vehicle with a past start date; check the outstanding total.
4. Record a partial payment, then an overpayment; check balance and credit.
5. Restart the app; data is still there.
6. Replace a driver; check the old driver's balance and history.
7. Add maintenance with a photo and a document that is already overdue.
8. Export PDF and Excel.
9. Register a second account; it must see none of the first account's records.
10. Delete a test vehicle that has payments, maintenance and documents.
