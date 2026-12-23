using Microsoft.EntityFrameworkCore;

namespace OrderDesk.Api;

/// <summary>Invented data, built by formula and hash: the same size always gives the same rows.</summary>
public static class SampleData
{
    /// <returns>False when the database already has orders. Existing data is never touched.</returns>
    public static async Task<bool> CreateAsync(OrderDeskDb db, int orders)
    {
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(5));
        await db.Database.MigrateAsync();
        if (await db.Orders.AnyAsync()) return false;

        await using var transaction = await db.Database.BeginTransactionAsync();
        // Orders are spread evenly over 2024 and 2025. Each has 1 to 7 lines, 4 on average.
        await db.Database.ExecuteSqlAsync($"""
            DECLARE @orders int = {orders};

            INSERT Customers (Name)
            SELECT CONCAT(CHOOSE(1 + n % 8, 'Maple', 'Harbor', 'Cedar', 'Summit', 'River', 'Meadow', 'Granite', 'Willow'), ' ',
                          CHOOSE(1 + n / 8 % 5, 'Bakery', 'Hardware', 'Cafe', 'Books', 'Garden'), ' ', FORMAT(n, '0000'))
            FROM (SELECT value AS n FROM GENERATE_SERIES(1, 5000)) numbers;

            INSERT Products (Name, Category)
            SELECT CONCAT(CHOOSE(1 + n % 8, 'Kitchen', 'Office', 'Outdoor', 'Lighting', 'Storage', 'Cleaning', 'Tools', 'Packaging'), ' item ', FORMAT(n, '0000')),
                   CHOOSE(1 + n % 8, 'Kitchen', 'Office', 'Outdoor', 'Lighting', 'Storage', 'Cleaning', 'Tools', 'Packaging')
            FROM (SELECT value AS n FROM GENERATE_SERIES(1, 1000)) numbers;

            INSERT Orders (CustomerId, OrderDate, Status)
            SELECT 1 + CAST(SUBSTRING(HASHBYTES('SHA2_256', CONCAT('customer', n)), 1, 4) AS bigint) % 5000,
                   DATEADD(second, CAST(n - 1 AS bigint) * 63158400 / @orders, CAST('2024-01-01' AS datetime2(0))),
                   CASE WHEN CAST(SUBSTRING(HASHBYTES('SHA2_256', CONCAT('status', n)), 1, 4) AS bigint) % 20 = 0 THEN 3 WHEN n > @orders * 0.99 THEN 0 WHEN n > @orders * 0.97 THEN 1 ELSE 2 END
            FROM (SELECT value AS n FROM GENERATE_SERIES(1, @orders)) numbers
            ORDER BY n;

            INSERT OrderLines (OrderId, [LineNo], ProductId, Quantity, UnitPrice)
            SELECT o.Id, l.n, p.Id, 1 + (o.Id + l.n * 3) % 10, 2.50 + p.Id % 200 * 1.25
            FROM Orders o
            CROSS JOIN GENERATE_SERIES(1, 7) s
            CROSS APPLY (SELECT CAST(s.value AS smallint) AS n) l
            JOIN Products p ON p.Id = 1 + (CAST(o.Id AS bigint) * 31 + l.n * 137) % 1000
            WHERE l.n <= 1 + o.Id % 7;
            """);
        await transaction.CommitAsync();
        await db.Database.ExecuteSqlRawAsync("UPDATE STATISTICS Orders; UPDATE STATISTICS OrderLines;");
        return true;
    }
}
