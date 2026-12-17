// Day 10: query translation + projections, against dbo.Orders in Azure SQL
// [IndexPerformanceDb] (the Day 8 table). Every SQL command EF sends is logged
// to the console. Auth: Microsoft Entra via the Azure CLI, so run `az login`
// first. Nothing is written to the database.
//
// Usage: dotnet run [-- <server>]

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using static OrderRules;

var server = args.FirstOrDefault() ?? "sql-quotes-dev-77042e.database.windows.net";
var connectionString =
    $"Server=tcp:{server},1433;Database=IndexPerformanceDb;Encrypt=True;" +
    "Authentication=Active Directory Default;Connect Timeout=120";

var day = new DateOnly(2026, 6, 1);   // ~550 orders on this date

using var db = new OrdersDb(connectionString);

// ---------------------------------------------------------------------------
// 1. Before: load whole entities, then keep three fields in memory.
// ---------------------------------------------------------------------------
Section("1. Whole entities");
var entities = db.Orders
    .Where(o => o.OrderDate == day)
    .ToList();
var before = entities.Select(o => new OrderSummary(o.OrderId, o.Amount, o.Status)).ToList();
Console.WriteLine($"-> {before.Count} rows, all 5 columns read, {db.ChangeTracker.Entries().Count()} entities tracked");
db.ChangeTracker.Clear();

// ---------------------------------------------------------------------------
// 2. After: project in the query, so SQL fetches only those three columns.
// ---------------------------------------------------------------------------
Section("2. Projection with Select");
var after = db.Orders
    .Where(o => o.OrderDate == day)
    .Select(o => new OrderSummary(o.OrderId, o.Amount, o.Status))
    .ToList();
Console.WriteLine($"-> {after.Count} rows, 3 columns read, {db.ChangeTracker.Entries().Count()} entities tracked");

// ---------------------------------------------------------------------------
// 3. Client-side evaluation: a C# method EF cannot turn into SQL.
// ---------------------------------------------------------------------------
Section("3a. C# method in Where: EF refuses to translate it");
try
{
    db.Orders
        .Where(o => o.OrderDate == day && IsLargeOrder(o.Amount))
        .Select(o => new OrderSummary(o.OrderId, o.Amount, o.Status))
        .ToList();
}
catch (InvalidOperationException ex)
{
    Console.WriteLine(ex.Message);
}

Section("3b. The accidental \"fix\": AsEnumerable() moves the filter to C#");
var clientSide = db.Orders
    .Where(o => o.OrderDate == day)
    .AsEnumerable()                        // everything after this runs in .NET
    .Where(o => IsLargeOrder(o.Amount))
    .Select(o => new OrderSummary(o.OrderId, o.Amount, o.Status))
    .ToList();
Console.WriteLine($"-> SQL returned all {db.ChangeTracker.Entries().Count()} orders of the day as full entities; C# kept {clientSide.Count}");
db.ChangeTracker.Clear();

Section("3c. Fixed: write the filter so EF translates it to SQL");
var serverSide = db.Orders
    .Where(o => o.OrderDate == day && o.Amount >= LargeOrderAmount)
    .Select(o => new OrderSummary(o.OrderId, o.Amount, o.Status))
    .ToList();
Console.WriteLine($"-> SQL returned only the {serverSide.Count} matching rows, 3 columns each");

static void Section(string title)
{
    Console.WriteLine();
    Console.WriteLine($"== {title} ==");
}

// ---------------------------------------------------------------------------
// Model: maps the existing Day 8 table as is.
// ---------------------------------------------------------------------------
static class OrderRules
{
    public const decimal LargeOrderAmount = 900m;

    // Plain C#: EF sees only a method call it knows nothing about.
    public static bool IsLargeOrder(decimal amount) => amount >= LargeOrderAmount;
}

record OrderSummary(long OrderId, decimal Amount, string Status);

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
        options
            .UseSqlServer(connectionString)
            // Log only the SQL commands, one per query (dev only).
            .LogTo(Console.WriteLine, [DbLoggerCategory.Database.Command.Name], LogLevel.Information)
            // Show parameter values in the log. Dev only: they can hold user data.
            .EnableSensitiveDataLogging();

    protected override void OnModelCreating(ModelBuilder model) =>
        model.Entity<Order>(e =>
        {
            e.ToTable("Orders", "dbo");
            e.HasKey(o => o.OrderId);
            e.Property(o => o.Amount).HasPrecision(10, 2);
            e.Property(o => o.Status).HasMaxLength(20).IsUnicode(false);
        });
}
