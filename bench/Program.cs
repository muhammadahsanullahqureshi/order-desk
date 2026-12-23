// Runs each slow query pattern next to its fix, on the same data, and writes results/results.md.
// Every pair must return the same answer, otherwise the run stops.
using System.Data.Common;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using OrderDesk.Api;

const string Default = @"Server=(localdb)\MSSQLLocalDB;Database=OrderDesk;Integrated Security=true";
var recorder = new CommandRecorder();
await using var connection = new SqlConnection(Environment.GetEnvironmentVariable("ORDERDESK_DB") ?? Default);
await connection.OpenAsync();
await using var db = new OrderDeskDb(new DbContextOptionsBuilder<OrderDeskDb>().UseSqlServer(connection).AddInterceptors(recorder).Options);
db.Database.SetCommandTimeout(300);

const string CustomerIndex = "IX_Orders_CustomerId_OrderDate";
var customer = new OrderFilter(Customer: "Maple Bakery 0040");
DateOnly monthStart = new(2025, 3, 1), monthEnd = new(2025, 3, 31);

Case[] cases =
[
    new("1. One customer's orders", "no index on customer and date", "index on (CustomerId, OrderDate)",
        async () => await OrderQueries.ListAsync(db, customer, 1),
        async () => await OrderQueries.ListAsync(db, customer, 1),
        BeforeSlow: $"ALTER INDEX {CustomerIndex} ON Orders DISABLE",
        AfterSlow: $"ALTER INDEX {CustomerIndex} ON Orders REBUILD"),

    new("2. First page of the order list", "one query per order for its customer and total", "one query for the whole page",
        async () =>
        {
            var orders = await db.Orders.AsNoTracking().OrderByDescending(o => o.OrderDate).ThenByDescending(o => o.Id)
                .Take(OrderQueries.PageSize + 1).ToListAsync();
            var rows = new List<OrderRow>();
            foreach (var o in orders)
            {
                var name = await db.Customers.Where(c => c.Id == o.CustomerId).Select(c => c.Name).SingleAsync();
                var total = await db.OrderLines.Where(l => l.OrderId == o.Id).SumAsync(l => l.Quantity * l.UnitPrice);
                rows.Add(new OrderRow(o.Id, name, o.OrderDate, o.Status, total));
            }
            return new OrderPage(rows.Take(OrderQueries.PageSize).ToList(), rows.Count > OrderQueries.PageSize);
        },
        async () => await OrderQueries.ListAsync(db, new OrderFilter(), 1)),

    new("3. Orders in one month", "YEAR() and MONTH() around the date column", "a plain date range",
        async () => await db.Orders.CountAsync(o => o.OrderDate.Year == 2025 && o.OrderDate.Month == 3),
        async () => await OrderQueries.InDates(db.Orders, monthStart, monthEnd).CountAsync()),

    new("4. Page 3 of the order list", "load every order, then page in memory", "page in SQL",
        async () =>
        {
            var all = await OrderQueries.Rows(db.Orders.AsNoTracking()).ToListAsync();
            var rows = all.Skip(2 * OrderQueries.PageSize).Take(OrderQueries.PageSize + 1).ToList();
            return new OrderPage(rows.Take(OrderQueries.PageSize).ToList(), rows.Count > OrderQueries.PageSize);
        },
        async () => await OrderQueries.ListAsync(db, new OrderFilter(), 3)),

    new("5. Sales report for one month", "a cursor adding up one order line at a time", "one grouped query",
        async () => await db.Database.SqlQueryRaw<CategorySales>(SlowReport.Sql).ToListAsync(),
        async () => await OrderQueries.SalesAsync(db, monthStart, monthEnd),
        SavePlanForSlow: false), // a cursor has one plan per fetched row
];

var folder = Path.Combine(args.FirstOrDefault() ?? "results");
Directory.CreateDirectory(Path.Combine(folder, "plans"));
var version = await Scalar<string>("SELECT CONCAT(CONVERT(varchar(100), SERVERPROPERTY('ProductVersion')), ', ', CONVERT(varchar(100), SERVERPROPERTY('Edition')))");
var report = new StringBuilder($"""
    # Results

    {DateTime.Now:yyyy-MM-dd}, SQL Server {version}, local machine, {await db.Orders.CountAsync():N0} orders, {await db.OrderLines.CountAsync():N0} order lines.
    Time is the median of the runs after one warm-up, measured in the application, with data already in memory.

    | Case | Version | Time | Logical reads | SQL queries | How SQL Server reads the tables |
    |---|---|---|---|---|---|

    """);

foreach (var c in cases)
{
    Result slow;
    try
    {
        if (c.BeforeSlow is not null) await db.Database.ExecuteSqlRawAsync(c.BeforeSlow);
        slow = await Measure(c.Slow, c.SavePlanForSlow ? $"{c.Title[0]}-slow" : null);
    }
    finally
    {
        if (c.AfterSlow is not null) await db.Database.ExecuteSqlRawAsync(c.AfterSlow);
    }
    var fast = await Measure(c.Fixed, $"{c.Title[0]}-fixed");
    if (slow.Answer != fast.Answer) throw new InvalidOperationException($"{c.Title}: the slow and fixed versions disagree.\n{slow.Answer}\n{fast.Answer}");

    report.AppendLine($"| {c.Title} | Slow: {c.SlowNote} | {Ms(slow.Ms)} | {slow.Reads:N0} | {slow.Queries:N0} | {slow.Access} |");
    report.AppendLine($"| | Fixed: {c.FixedNote} | {Ms(fast.Ms)} | {fast.Reads:N0} | {fast.Queries:N0} | {fast.Access} |");
    Console.WriteLine($"{c.Title}: {Ms(slow.Ms)} -> {Ms(fast.Ms)}, reads {slow.Reads:N0} -> {fast.Reads:N0}");
}
await File.WriteAllTextAsync(Path.Combine(folder, "results.md"), report.ToString().ReplaceLineEndings("\n"));

static string Ms(double ms) => ms < 10 ? $"{ms:0.0} ms" : $"{ms:N0} ms";

async Task<Result> Measure(Func<Task<object>> query, string? planName)
{
    var answer = JsonSerializer.Serialize(await query()); // warm-up
    recorder.Count = 0;
    var readsBefore = await Reads();
    var times = new List<double>();
    do
    {
        var watch = Stopwatch.StartNew();
        await query();
        times.Add(watch.Elapsed.TotalMilliseconds);
    } while (times.Count < 3 || (times.Count < 21 && times.Sum() < 2_000));
    var reads = (await Reads() - readsBefore) / times.Count;
    var queries = recorder.Count / times.Count;
    times.Sort();
    var access = planName is null ? "Cursor, row by row" : await SavePlan(planName);
    return new Result(times[times.Count / 2], reads, queries, answer, access);
}

Task<long> Reads() => Scalar<long>("SELECT logical_reads FROM sys.dm_exec_sessions WHERE session_id = @@SPID");

async Task<T> Scalar<T>(string sql)
{
    await using var command = new SqlCommand(sql, connection);
    return (T)(await command.ExecuteScalarAsync())!;
}

// Runs the last recorded command once more with the actual execution plan switched on.
async Task<string> SavePlan(string name)
{
    await using var command = recorder.Last!.Clone();
    await db.Database.ExecuteSqlRawAsync("SET STATISTICS XML ON");
    string? xml = null;
    await using (var reader = await command.ExecuteReaderAsync())
        do
            while (await reader.ReadAsync())
                if (reader.GetName(0).StartsWith("Microsoft SQL Server")) xml = reader.GetString(0);
        while (await reader.NextResultAsync());
    await db.Database.ExecuteSqlRawAsync("SET STATISTICS XML OFF");

    await File.WriteAllTextAsync(Path.Combine(folder, "plans", name + ".sqlplan"), xml);
    XNamespace ns = "http://schemas.microsoft.com/sqlserver/2004/07/showplan";
    return string.Join(", ", XDocument.Parse(xml!).Descendants(ns + "IndexScan")
        .Select(scan => $"{scan.Parent!.Attribute("PhysicalOp")!.Value} {scan.Element(ns + "Object")!.Attribute("Index")!.Value.Trim('[', ']')}")
        .Distinct());
}

record Case(string Title, string SlowNote, string FixedNote, Func<Task<object>> Slow, Func<Task<object>> Fixed,
    string? BeforeSlow = null, string? AfterSlow = null, bool SavePlanForSlow = true);
record Result(double Ms, long Reads, int Queries, string Answer, string Access);

class CommandRecorder : DbCommandInterceptor
{
    public int Count;
    public SqlCommand? Last;

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData data, InterceptionResult<DbDataReader> result, CancellationToken ct = default)
    {
        Count++;
        Last = ((SqlCommand)command).Clone();
        return ValueTask.FromResult(result);
    }
}

static class SlowReport
{
    public const string Sql = """
        SET NOCOUNT ON;
        DECLARE @sales TABLE (Category nvarchar(50) PRIMARY KEY, Units int, Revenue decimal(18, 4));
        INSERT @sales SELECT DISTINCT Category, 0, 0 FROM Products;

        DECLARE @category nvarchar(50), @quantity int, @price decimal(10, 2);
        DECLARE lines CURSOR LOCAL FAST_FORWARD FOR
            SELECT p.Category, l.Quantity, l.UnitPrice
            FROM Orders o
            JOIN OrderLines l ON l.OrderId = o.Id
            JOIN Products p ON p.Id = l.ProductId
            WHERE o.OrderDate >= '2025-03-01' AND o.OrderDate < '2025-04-01' AND o.Status <> 3;

        OPEN lines;
        FETCH NEXT FROM lines INTO @category, @quantity, @price;
        WHILE @@FETCH_STATUS = 0
        BEGIN
            UPDATE @sales SET Units += @quantity, Revenue += @quantity * @price WHERE Category = @category;
            FETCH NEXT FROM lines INTO @category, @quantity, @price;
        END
        CLOSE lines;
        DEALLOCATE lines;

        SELECT Category, Units, Revenue FROM @sales ORDER BY Revenue DESC;
        """;
}
