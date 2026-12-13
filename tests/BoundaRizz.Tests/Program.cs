using BoundaRizz.Core;
using BoundaRizz.Core.Export;

// A dependency-free test runner:  dotnet run --project tests/BoundaRizz.Tests [outputFolderForSampleExports]
var failures = 0;
var passed = 0;
void Test(string name, Action body)
{
    try { body(); passed++; Console.WriteLine($"PASS  {name}"); }
    catch (Exception e) { failures++; Console.WriteLine($"FAIL  {name}: {e.Message}"); }
}
void Eq<T>(T expected, T actual)
{
    if (!Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}");
}

static DateOnly D(int day, int month = 11) => new(2026, month, day);
static BoundaryPayment Pay(int id, int driver, int date, decimal amount, int? forDay = null) => new()
{ Id = id, VehicleId = 1, DriverId = driver, PaymentDate = D(date), Amount = amount, ForDate = forDay is int f ? D(f) : null };
static VehicleBook Book(params BoundaryPayment[] payments) => new(
    new Vehicle { Id = 1, PlateNumber = "ABC 1234", BoundaryStartDate = D(1) },
    [new DriverAssignment { VehicleId = 1, DriverId = 10, StartDate = D(1) }],
    [new BoundarySchedule { VehicleId = 1, EffectiveFrom = D(1), Monday = 500, Tuesday = 500, Wednesday = 500, Thursday = 500, Friday = 500, Saturday = 500, Sunday = 500 }],
    [], [], payments);

Test("unpaid days accumulate", () => Eq(1500m, Ledger.Build(Book(), D(3)).Outstanding()));

Test("partial payment leaves a balance that carries forward", () =>
{
    var l = Ledger.Build(Book(Pay(1, 10, 1, 200)), D(2));
    Eq(DayState.Partial, l.On(D(1))!.State);
    Eq(800m, l.Outstanding());
});

Test("untargeted money settles the oldest day first", () =>
{
    var l = Ledger.Build(Book(Pay(1, 10, 3, 700)), D(3));
    Eq(DayState.Paid, l.On(D(1))!.State);
    Eq(200m, l.On(D(2))!.Paid);
    Eq(DayState.Unpaid, l.On(D(3))!.State);
});

Test("targeted day is settled first, rest goes to oldest", () =>
{
    var l = Ledger.Build(Book(Pay(1, 10, 3, 600, forDay: 3)), D(3));
    Eq(DayState.Paid, l.On(D(3))!.State);
    Eq(100m, l.On(D(1))!.Paid);
});

Test("overpayment becomes credit, then pays later days", () =>
{
    var book = Book(Pay(1, 10, 1, 1200));
    Eq(700m, Ledger.Build(book, D(1)).Credit());
    var l = Ledger.Build(book, D(3));
    Eq(0m, l.Credit());
    Eq(300m, l.Outstanding());
});

Test("advance payment for a future date is held for that date", () =>
{
    var l = Ledger.Build(Book(Pay(1, 10, 1, 500, forDay: 5)), D(1));
    Eq(DayState.Paid, l.On(D(5))!.State);
    Eq(500m, l.Outstanding());
});

Test("money is never counted twice", () =>
{
    var book = Book(Pay(1, 10, 1, 500, 1), Pay(2, 10, 1, 500, 1), Pay(3, 10, 2, 333.33m));
    var l = Ledger.Build(book, D(4));
    Eq(1333.33m, l.Allocations.Sum(a => a.Amount) + l.Credit());
    if (l.Days.Any(d => d.Paid > d.Expected)) throw new Exception("a day was overpaid");
    Eq(2000m - 1333.33m, l.Outstanding());
});

Test("rest, maintenance and inactive days are not charged", () =>
{
    var book = Book() with
    {
        Marks = [new() { Date = D(2), Mark = DayMark.RestDay }, new() { Date = D(3), Mark = DayMark.Maintenance }],
        Inactive = [new() { From = D(4), To = D(5) }]
    };
    var l = Ledger.Build(book, D(6));
    Eq(1000m, l.Outstanding());
    Eq(DayState.Rest, l.On(D(2))!.State);
    Eq(DayState.Maintenance, l.On(D(3))!.State);
    Eq(DayState.Inactive, l.On(D(4))!.State);
});

Test("weekly rates, zero-rate weekdays and rate changes by date", () =>
{
    var book = Book() with
    {
        Schedules = [
            new() { EffectiveFrom = D(1), Monday = 600, Tuesday = 500 },   // Nov 1 2026 is a Sunday
            new() { EffectiveFrom = D(9), Monday = 700 }]
    };
    var l = Ledger.Build(book, D(10));
    Eq(DayState.Rest, l.On(D(1))!.State);
    Eq(600m, l.On(D(2))!.Expected);
    Eq(700m, l.On(D(9))!.Expected);
    Eq(1800m, l.Outstanding());
});

var twoDrivers = Book(Pay(1, 20, 4, 1500)) with
{
    Assignments = [
        new() { VehicleId = 1, DriverId = 10, StartDate = D(1), EndDate = D(2) },
        new() { VehicleId = 1, DriverId = 20, StartDate = D(3) }]
};

Test("a new driver's money never pays the old driver's debt", () =>
{
    var l = Ledger.Build(twoDrivers, D(4));
    Eq(1000m, l.Outstanding(10));
    Eq(0m, l.Outstanding(20));
    Eq(500m, l.Credit(20));
});

Test("days without a driver are not charged", () =>
{
    var l = Ledger.Build(Book() with { Assignments = [] }, D(3));
    Eq(0m, l.Outstanding());
    Eq(DayState.NoDriver, l.On(D(1))!.State);
});

Test("overlapping assignments are rejected", () =>
{
    var error = AssignmentRules.Validate(Book(), [
        new() { DriverId = 10, StartDate = D(1) }, new() { DriverId = 20, StartDate = D(3) }], D(5));
    if (error is null) throw new Exception("accepted");
});

Test("history with applied payments cannot be moved to another driver", () =>
{
    var book = Book(Pay(1, 10, 2, 1000));
    var bad = AssignmentRules.Validate(book, [
        new() { DriverId = 10, StartDate = D(1), EndDate = D(1) }, new() { DriverId = 20, StartDate = D(2) }], D(5));
    var good = AssignmentRules.Validate(book, [
        new() { DriverId = 10, StartDate = D(1), EndDate = D(2) }, new() { DriverId = 20, StartDate = D(3) }], D(5));
    if (bad is null) throw new Exception("unsafe change accepted");
    Eq<string?>(null, good);
});

var names = new Dictionary<int, string> { [10] = "Juan", [20] = "Pedro" };
var repairs = new[] { new MaintenanceRecord { VehicleId = 1, Date = D(2), Cost = 250 } };

Test("monthly report totals and balance identity", () =>
{
    var book = Book(Pay(1, 10, 3, 700), Pay(2, 10, 5, 900)) with { };
    var r = Reporting.Build(new(2026, 11), D(10), [book], repairs, names).Total;
    Eq(5000m, r.Expected);
    Eq(1600m, r.Collected);
    Eq(1350m, r.NetIncome);
    Eq(r.BroughtForward + r.Expected - r.Collected + r.Credit, r.Outstanding);
});

Test("past month ignores later payments; next month brings the balance forward", () =>
{
    var book = Book(new BoundaryPayment { Id = 1, DriverId = 10, PaymentDate = D(2, 12), Amount = 1000 });
    Eq(15000m, Reporting.Build(new(2026, 11), D(13, 12), [book], [], names).Total.Outstanding);
    var dec = Reporting.Build(new(2026, 12), D(13, 12), [book], [], names).Total;
    Eq(15000m, dec.BroughtForward);
    Eq(15000m + 6500m - 1000m, dec.Outstanding);
});

Test("driver filter separates money and maintenance", () =>
{
    var r = Reporting.Build(new(2026, 11, DriverId: 20), D(4), [twoDrivers], repairs, names).Total;
    Eq(1000m, r.Expected);
    Eq(1500m, r.Collected);
    Eq(0m, r.Maintenance);   // the repair on Nov 2 happened while driver 10 held the unit
});

Test("future month has no expected income and only real arrears", () =>
{
    var r = Reporting.Build(new(2027, 1), D(10), [Book()], [], names).Total;
    Eq(0m, r.Expected);
    Eq(5000m, r.BroughtForward);
});

Test("reminder stages", () =>
{
    Eq<ReminderStage?>(null, ReminderRules.StageFor(D(1, 12), D(1, 10)));
    Eq<ReminderStage?>(ReminderStage.DueSoon, ReminderRules.StageFor(D(30), D(1)));
    Eq<ReminderStage?>(ReminderStage.DueThisWeek, ReminderRules.StageFor(D(1), D(1)));
    Eq<ReminderStage?>(ReminderStage.Overdue, ReminderRules.StageFor(D(1), D(2)));
});

Test("uploads are checked by signature, extension and size", () =>
{
    byte[] jpg = [0xFF, 0xD8, 0xFF, 0xE0];
    Eq<string?>(".jpg", ReceiptRules.Check("a.JPEG", 100, jpg).Extension);
    Eq<string?>(null, ReceiptRules.Check("a.png", 100, jpg).Extension);
    Eq<string?>(null, ReceiptRules.Check("a.exe", 100, jpg).Extension);
    Eq<string?>(null, ReceiptRules.Check("a.jpg", ReceiptRules.MaxBytes + 1, jpg).Extension);
});

Test("PDF and Excel files are produced", () =>
{
    var books = Enumerable.Range(1, 80).Select(i => Book() with
    { Vehicle = new Vehicle { Id = i, PlateNumber = $"=X ({i}) ñ", BoundaryStartDate = D(1) } });
    var report = Reporting.Build(new(2026, 11), D(10), books, [], names);
    var pdf = PdfWriter.Write(report);
    var xlsx = XlsxWriter.Write(report);
    Eq("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    Eq((byte)'P', xlsx[0]);
    if (args.Length > 0)
    {
        File.WriteAllBytes(Path.Combine(args[0], "sample.pdf"), pdf);
        File.WriteAllBytes(Path.Combine(args[0], "sample.xlsx"), xlsx);
    }
});

Console.WriteLine($"\n{passed} passed, {failures} failed");
return failures == 0 ? 0 : 1;
