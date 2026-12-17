// Day 10: EF Core change tracker + AsNoTracking, against dbo.Orders in
// Azure SQL [IndexPerformanceDb] (the Day 8 table). Auth: Microsoft Entra via
// the Azure CLI, so run `az login` first. Nothing is written to the database.
//
// Usage: dotnet run -c Release [-- <server>]

using System.Diagnostics;
using Microsoft.EntityFrameworkCore;

var server = args.FirstOrDefault() ?? "sql-quotes-dev-77042e.database.windows.net";
var connectionString =
    $"Server=tcp:{server},1433;Database=IndexPerformanceDb;Encrypt=True;" +
    "Authentication=Active Directory Default;Connect Timeout=120";

const int Rows = 10_000;
const int Iterations = 10;

// ---------------------------------------------------------------------------
// 1. Identity resolution: one context hands back ONE instance per key.
// ---------------------------------------------------------------------------
Console.WriteLine("== 1. Tracking query: identity resolution ==");
using (var db = new OrdersDb(connectionString))
{
    var a = db.Orders.Single(o => o.OrderId == 1);
    var b = db.Orders.Single(o => o.OrderId == 1);   // second round trip, same row
    var c = db.Orders.Find(1L);                       // no round trip: served from the tracker

    Console.WriteLine($"same instance (a, b): {ReferenceEquals(a, b)}");
    Console.WriteLine($"same instance (a, Find): {ReferenceEquals(a, c)}");
    Console.WriteLine($"tracked entries: {db.ChangeTracker.Entries().Count()}");

    a.Status = "Cancelled";                           // changed in memory only
    Console.WriteLine($"state after edit: {db.Entry(a).State}");   // Modified -> SaveChanges would UPDATE
}

// ---------------------------------------------------------------------------
// 2. When entities are NOT tracked.
// ---------------------------------------------------------------------------
Console.WriteLine();
Console.WriteLine("== 2. AsNoTracking / projections: not tracked ==");
using (var db = new OrdersDb(connectionString))
{
    var a = db.Orders.AsNoTracking().Single(o => o.OrderId == 1);
    var b = db.Orders.AsNoTracking().Single(o => o.OrderId == 1);
    Console.WriteLine($"same instance (a, b): {ReferenceEquals(a, b)}");   // false: a new object per row
    Console.WriteLine($"tracked entries: {db.ChangeTracker.Entries().Count()}");

    a.Status = "Cancelled";
    Console.WriteLine($"state after edit: {db.Entry(a).State}");   // Detached -> SaveChanges ignores it

    // Projecting to a non-entity type is never tracked, even without AsNoTracking.
    var dto = db.Orders.Where(o => o.OrderId == 1).Select(o => new { o.OrderId, o.Amount }).Single();
    Console.WriteLine($"tracked entries after projection: {db.ChangeTracker.Entries().Count()}");
}

// ---------------------------------------------------------------------------
// 3. 10k-row read: tracking vs AsNoTracking.
// ---------------------------------------------------------------------------
Console.WriteLine();
Console.WriteLine($"== 3. Read {Rows:N0} rows, {Iterations} runs each (after warm-up) ==");

static List<Order> Tracked(OrdersDb db) =>
    db.Orders.OrderBy(o => o.OrderId).Take(Rows).ToList();

static List<Order> NoTracking(OrdersDb db) =>
    db.Orders.AsNoTracking().OrderBy(o => o.OrderId).Take(Rows).ToList();

static (double Ms, long Bytes, int Tracked) Measure(string cs, Func<OrdersDb, List<Order>> query)
{
    using var db = new OrdersDb(cs);
    GC.Collect();
    GC.WaitForPendingFinalizers();
    GC.Collect();
    var before = GC.GetAllocatedBytesForCurrentThread();
    var sw = Stopwatch.StartNew();
    var rows = query(db);
    sw.Stop();
    var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
    if (rows.Count != Rows) throw new InvalidOperationException($"expected {Rows} rows, got {rows.Count}");
    return (sw.Elapsed.TotalMilliseconds, bytes, db.ChangeTracker.Entries().Count());
}

// Warm-up: connection pool, model build, query compilation.
Measure(connectionString, Tracked);
Measure(connectionString, NoTracking);

var tracked = new List<(double Ms, long Bytes, int Tracked)>();
var noTracking = new List<(double Ms, long Bytes, int Tracked)>();
for (var i = 0; i < Iterations; i++)   // alternate so network drift hits both equally
{
    tracked.Add(Measure(connectionString, Tracked));
    noTracking.Add(Measure(connectionString, NoTracking));
}

static double Median(IEnumerable<double> xs)
{
    var s = xs.OrderBy(x => x).ToArray();
    return s.Length % 2 == 1 ? s[s.Length / 2] : (s[s.Length / 2 - 1] + s[s.Length / 2]) / 2;
}

void Report(string name, List<(double Ms, long Bytes, int Tracked)> r) =>
    Console.WriteLine(
        $"{name,-14} median {Median(r.Select(x => x.Ms)),7:F1} ms   " +
        $"min {r.Min(x => x.Ms),7:F1} ms   " +
        $"allocated {Median(r.Select(x => (double)x.Bytes)) / 1024 / 1024,6:F2} MB   " +
        $"tracked entries {r[0].Tracked:N0}");

Report("Tracking", tracked);
Report("AsNoTracking", noTracking);

var tMs = Median(tracked.Select(x => x.Ms));
var nMs = Median(noTracking.Select(x => x.Ms));
var tMb = Median(tracked.Select(x => (double)x.Bytes));
var nMb = Median(noTracking.Select(x => (double)x.Bytes));
Console.WriteLine($"AsNoTracking: {(1 - nMs / tMs) * 100:F0}% less time, {(1 - nMb / tMb) * 100:F0}% less allocated");

// ---------------------------------------------------------------------------
// Model: maps the existing Day 8 table as is.
// ---------------------------------------------------------------------------
class Order
{
    public long OrderId { get; set; }
    public int CustomerId { get; set; }
    public DateOnly OrderDate { get; set; }
    public decimal Amount { get; set; }
    public string Status { get; set; } = "";
}

class OrdersDb(string connectionString) : DbContext
{
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnConfiguring(DbContextOptionsBuilder options) =>
        options.UseSqlServer(connectionString);

    protected override void OnModelCreating(ModelBuilder model) =>
        model.Entity<Order>(e =>
        {
            e.ToTable("Orders", "dbo");
            e.HasKey(o => o.OrderId);
            e.Property(o => o.Amount).HasPrecision(10, 2);
            e.Property(o => o.Status).HasMaxLength(20).IsUnicode(false);
        });
}
