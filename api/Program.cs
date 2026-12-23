using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using OrderDesk.Api;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<OrderDeskDb>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("OrderDesk")));
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
// Development throws on unreadable input by default, which would turn a 400 into a 500.
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);
builder.Services.AddProblemDetails();

var app = builder.Build();

if (args is ["seed", ..])
{
    var orders = args.Length > 1 ? int.Parse(args[1]) : 250_000;
    await using var scope = app.Services.CreateAsyncScope();
    var created = await SampleData.CreateAsync(scope.ServiceProvider.GetRequiredService<OrderDeskDb>(), orders);
    Console.WriteLine(created ? $"Created {orders:N0} orders." : "The database already has orders. Nothing changed.");
    return;
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/orders", async (string? customer, OrderStatus? status, DateOnly? from, DateOnly? to, OrderDeskDb db, CancellationToken ct, int page = 1) =>
{
    if (page is < 1 or > 10_000) return Invalid("page", "Use a page from 1 to 10000.");
    if (customer?.Length > 100) return Invalid("customer", "Use at most 100 characters.");
    if (DateError(from, to) is { } error) return Invalid("from", error);
    return Results.Ok(await OrderQueries.ListAsync(db, new OrderFilter(customer, status, from, to), page, ct));
});

app.MapGet("/api/orders/{id:int}", async (int id, OrderDeskDb db, CancellationToken ct) =>
    await OrderQueries.DetailsAsync(db, id, ct) is { } order ? Results.Ok(order) : Results.NotFound());

app.MapGet("/api/reports/sales", async (DateOnly from, DateOnly to, OrderDeskDb db, CancellationToken ct) =>
    DateError(from, to) is { } error ? Invalid("from", error) : Results.Ok(await OrderQueries.SalesAsync(db, from, to, ct)));

app.Run();

static IResult Invalid(string field, string message) =>
    Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

static string? DateError(DateOnly? from, DateOnly? to) =>
    from?.Year is < 2000 or > 2100 || to?.Year is < 2000 or > 2100 ? "Use dates between 2000 and 2100."
    : from > to ? "The first date is after the last date."
    : null;

public partial class Program;
