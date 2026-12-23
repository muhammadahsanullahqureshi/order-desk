using Microsoft.EntityFrameworkCore;

namespace OrderDesk.Api;

public record OrderFilter(string? Customer = null, OrderStatus? Status = null, DateOnly? From = null, DateOnly? To = null);
public record OrderRow(int Id, string Customer, DateTime OrderDate, OrderStatus Status, decimal Total);
public record OrderPage(IReadOnlyList<OrderRow> Orders, bool HasNext);
public record OrderLineRow(short LineNo, string Product, int Quantity, decimal UnitPrice, decimal LineTotal);
public record OrderDetails(int Id, string Customer, DateTime OrderDate, OrderStatus Status, decimal Total, IReadOnlyList<OrderLineRow> Lines);
public record CategorySales(string Category, int Units, decimal Revenue);

/// <summary>The queries the API runs. The benchmark project measures these same methods.</summary>
public static class OrderQueries
{
    public const int PageSize = 50;

    public static async Task<OrderPage> ListAsync(OrderDeskDb db, OrderFilter filter, int page, CancellationToken ct = default)
    {
        // shortcut: OFFSET reads every skipped row, switch to keyset paging if users go hundreds of pages deep.
        // One extra row tells us whether there is a next page without a COUNT over the whole table.
        var rows = await Rows(Filtered(db, filter))
            .Skip((page - 1) * PageSize).Take(PageSize + 1)
            .ToListAsync(ct);
        return new OrderPage(rows.Take(PageSize).ToList(), rows.Count > PageSize);
    }

    public static IQueryable<Order> Filtered(OrderDeskDb db, OrderFilter filter)
    {
        var orders = db.Orders.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(filter.Customer))
            orders = orders.Where(o => o.Customer.Name.StartsWith(filter.Customer.Trim()));
        if (filter.Status is { } status)
            orders = orders.Where(o => o.Status == status);
        return InDates(orders, filter.From, filter.To);
    }

    /// <summary>Both dates are inclusive. The column is never wrapped in a function, so its index stays usable.</summary>
    public static IQueryable<Order> InDates(IQueryable<Order> orders, DateOnly? from, DateOnly? to)
    {
        if (from is { } first)
        {
            var start = first.ToDateTime(TimeOnly.MinValue);
            orders = orders.Where(o => o.OrderDate >= start);
        }
        if (to is { } last)
        {
            var end = last.AddDays(1).ToDateTime(TimeOnly.MinValue);
            orders = orders.Where(o => o.OrderDate < end);
        }
        return orders;
    }

    public static IQueryable<OrderRow> Rows(IQueryable<Order> orders) => orders
        .OrderByDescending(o => o.OrderDate).ThenByDescending(o => o.Id)
        .Select(o => new OrderRow(o.Id, o.Customer.Name, o.OrderDate, o.Status, o.Lines.Sum(l => l.Quantity * l.UnitPrice)));

    public static async Task<OrderDetails?> DetailsAsync(OrderDeskDb db, int id, CancellationToken ct = default)
    {
        var order = await db.Orders.AsNoTracking().Where(o => o.Id == id)
            .Select(o => new
            {
                o.Id,
                Customer = o.Customer.Name,
                o.OrderDate,
                o.Status,
                Lines = o.Lines.OrderBy(l => l.LineNo)
                    .Select(l => new OrderLineRow(l.LineNo, l.Product.Name, l.Quantity, l.UnitPrice, l.Quantity * l.UnitPrice))
                    .ToList()
            })
            .SingleOrDefaultAsync(ct);
        return order is null ? null
            : new OrderDetails(order.Id, order.Customer, order.OrderDate, order.Status, order.Lines.Sum(l => l.LineTotal), order.Lines);
    }

    /// <summary>Units and revenue per category. Cancelled orders do not count as sales.</summary>
    public static async Task<List<CategorySales>> SalesAsync(OrderDeskDb db, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var sold = InDates(db.Orders.AsNoTracking(), from, to).Where(o => o.Status != OrderStatus.Cancelled);
        return await sold.SelectMany(o => o.Lines)
            .GroupBy(l => l.Product.Category)
            .Select(g => new { Category = g.Key, Units = g.Sum(l => l.Quantity), Revenue = g.Sum(l => l.Quantity * l.UnitPrice) })
            .OrderByDescending(s => s.Revenue)
            .Select(s => new CategorySales(s.Category, s.Units, s.Revenue))
            .ToListAsync(ct);
    }
}
