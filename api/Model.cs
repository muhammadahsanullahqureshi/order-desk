using Microsoft.EntityFrameworkCore;

namespace OrderDesk.Api;

public enum OrderStatus : byte { New, Paid, Shipped, Cancelled }

public class Customer
{
    public int Id { get; set; }
    public required string Name { get; set; }
}

public class Product
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Category { get; set; }
}

public class Order
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;
    public DateTime OrderDate { get; set; }
    public OrderStatus Status { get; set; }
    public List<OrderLine> Lines { get; } = [];
}

public class OrderLine
{
    public int OrderId { get; set; }
    public short LineNo { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
}

public class OrderDeskDb(DbContextOptions<OrderDeskDb> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderLine> OrderLines => Set<OrderLine>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Customer>(e =>
        {
            e.Property(c => c.Name).HasMaxLength(100);
            e.HasIndex(c => c.Name);
        });
        model.Entity<Product>(e =>
        {
            e.Property(p => p.Name).HasMaxLength(100);
            e.Property(p => p.Category).HasMaxLength(50);
        });
        model.Entity<Order>(e =>
        {
            e.Property(o => o.OrderDate).HasPrecision(0);
            // One customer's orders, newest first.
            e.HasIndex(o => new { o.CustomerId, o.OrderDate }).IncludeProperties(o => o.Status);
            // The unfiltered list, date filters and the sales report.
            e.HasIndex(o => o.OrderDate).IncludeProperties(o => new { o.CustomerId, o.Status });
        });
        model.Entity<OrderLine>(e =>
        {
            // Clustered on the order, so one order's lines sit together on disk.
            e.HasKey(l => new { l.OrderId, l.LineNo });
            e.Property(l => l.UnitPrice).HasPrecision(10, 2);
        });
    }
}
