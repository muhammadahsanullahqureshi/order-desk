using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrderDesk.Api;

namespace OrderDesk.Tests;

/// <summary>Runs the real API against its own small LocalDB database, dropped afterwards.</summary>
public class ApiFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const int Orders = 2_000;

    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseSetting(
        "ConnectionStrings:OrderDesk", @"Server=(localdb)\MSSQLLocalDB;Database=OrderDeskTests;Integrated Security=true");

    public async Task InitializeAsync() => await WithDb(async db =>
    {
        await db.Database.EnsureDeletedAsync();
        Assert.True(await SampleData.CreateAsync(db, Orders));
        return 0;
    });

    async Task IAsyncLifetime.DisposeAsync() => await WithDb(db => db.Database.EnsureDeletedAsync());

    public async Task<T> WithDb<T>(Func<OrderDeskDb, Task<T>> work)
    {
        await using var scope = Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<OrderDeskDb>());
    }
}

public class OrderApiTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    readonly HttpClient _http = api.CreateClient();

    async Task<T> Get<T>(string url) => (await _http.GetFromJsonAsync<T>(url, Json))!;

    [Fact]
    public async Task Pages_are_newest_first_and_never_overlap()
    {
        var first = await Get<OrderPage>("/api/orders");
        var second = await Get<OrderPage>("/api/orders?page=2");
        var ids = first.Orders.Concat(second.Orders).Select(o => o.Id).ToList();

        // Sample orders get later dates as the id grows.
        Assert.Equal(Enumerable.Range(0, 100).Select(i => ApiFixture.Orders - i), ids);
        Assert.True(first.HasNext);
    }

    [Fact]
    public async Task Last_full_page_has_no_next_page()
    {
        var last = await Get<OrderPage>($"/api/orders?page={ApiFixture.Orders / OrderQueries.PageSize}");
        Assert.Equal(OrderQueries.PageSize, last.Orders.Count);
        Assert.False(last.HasNext);
    }

    [Fact]
    public async Task Filters_combine()
    {
        var page = await Get<OrderPage>("/api/orders?customer=Maple&status=Cancelled&from=2024-03-01&to=2024-12-31");
        var expected = await api.WithDb(db => db.Orders.CountAsync(o => o.Customer.Name.StartsWith("Maple")
            && o.Status == OrderStatus.Cancelled && o.OrderDate >= new DateTime(2024, 3, 1) && o.OrderDate < new DateTime(2025, 1, 1)));

        Assert.InRange(expected, 1, OrderQueries.PageSize);
        Assert.Equal(expected, page.Orders.Count);
        Assert.All(page.Orders, o =>
        {
            Assert.StartsWith("Maple", o.Customer);
            Assert.Equal(OrderStatus.Cancelled, o.Status);
        });
    }

    [Fact]
    public async Task Last_day_of_a_date_filter_is_included()
    {
        var page = await Get<OrderPage>("/api/orders?from=2024-05-10&to=2024-05-10");
        Assert.NotEmpty(page.Orders);
        Assert.All(page.Orders, o => Assert.Equal(new DateTime(2024, 5, 10), o.OrderDate.Date));
    }

    [Fact]
    public async Task Customer_search_treats_wildcards_as_text() =>
        Assert.Empty((await Get<OrderPage>("/api/orders?customer=%25")).Orders);

    [Fact]
    public async Task Details_total_matches_the_lines_and_the_list()
    {
        var row = (await Get<OrderPage>("/api/orders")).Orders[0];
        var order = await Get<OrderDetails>($"/api/orders/{row.Id}");
        Assert.NotEmpty(order.Lines);
        Assert.Equal(order.Lines.Sum(l => l.Quantity * l.UnitPrice), order.Total);
        Assert.Equal(row.Total, order.Total);
    }

    [Fact]
    public async Task Sales_report_matches_the_lines_without_cancelled_orders()
    {
        var report = await Get<List<CategorySales>>("/api/reports/sales?from=2024-01-01&to=2024-06-30");
        var lines = await api.WithDb(db => db.Orders
            .Where(o => o.Status != OrderStatus.Cancelled && o.OrderDate < new DateTime(2024, 7, 1))
            .SelectMany(o => o.Lines).Select(l => new { l.Product.Category, l.Quantity, l.UnitPrice }).ToListAsync());
        var expected = lines.GroupBy(l => l.Category)
            .Select(g => new CategorySales(g.Key, g.Sum(l => l.Quantity), g.Sum(l => l.Quantity * l.UnitPrice)))
            .OrderByDescending(s => s.Revenue);
        Assert.Equal(expected, report);
    }

    [Theory]
    [InlineData("/api/orders?page=0")]
    [InlineData("/api/orders?page=999999999")]
    [InlineData("/api/orders?status=Lost")]
    [InlineData("/api/orders?from=2024-02-01&to=2024-01-01")]
    [InlineData("/api/orders?to=9999-12-31")]
    [InlineData("/api/reports/sales?from=2024-01-01")]
    public async Task Bad_input_is_a_400(string url) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await _http.GetAsync(url)).StatusCode);

    [Fact]
    public async Task Unknown_order_is_a_404() =>
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync("/api/orders/999999")).StatusCode);

    [Fact]
    public async Task Creating_sample_data_twice_changes_nothing()
    {
        Assert.False(await api.WithDb(db => SampleData.CreateAsync(db, 10)));
        Assert.Equal(ApiFixture.Orders, await api.WithDb(db => db.Orders.CountAsync()));
    }
}
