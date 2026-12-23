# Order Desk

A small order-management app built to show five common SQL Server performance problems, each measured before and after its fix.

This is an independent demo. All customers, products and orders are invented.

**Stack:** ASP.NET Core on .NET 10, EF Core, SQL Server, React, TypeScript, Vite

## Results
250,000 orders and 1 million order lines, SQL Server 2025 Express LocalDB on one PC:

| Problem | Slow | Fixed | Logical reads |
|---|---|---|---|
| Missing index for one customer's orders | 38 ms | 1.0 ms | 1,308 to 175 |
| One query per row: 103 queries for a page | 30 ms | 1.3 ms | 259 to 214 |
| `YEAR()` and `MONTH()` around a date column | 40 ms | 1.4 ms | 654 to 50 |
| Loading every order, then paging in memory | 999 ms | 1.4 ms | 6,404 to 216 |
| Report added up row by row with a cursor | 1,206 ms | 105 ms | 248,116 to 3,626 |

The [case study](docs/case-study.md) explains each one. [Full results](results/results.md) and the [execution plans](results/plans) come straight from the benchmark. Your times will differ.

## Run it
You need Windows with [SQL Server LocalDB](https://learn.microsoft.com/en-us/sql/database-engine/configure-windows/sql-server-express-localdb) 2022 or later, the .NET 10 SDK and Node.js 24.

```powershell
./start.ps1
```

Then open http://localhost:5253. The first run creates the sample data.

Other commands:
- `dotnet test tests`: API tests against a separate small database, dropped afterwards
- `dotnet run --project bench -c Release`: repeat the measurements. It switches one index off and rebuilds it, so use it only on this demo database.
- `dotnet run --project api`, then `npm --prefix web run dev`: work on the site with live reload

To use another SQL Server (2022 or later), set `ConnectionStrings__OrderDesk` for the app and `ORDERDESK_DB` for the benchmark.

## Where things are
- `api/OrderQueries.cs`: every query the app runs; the benchmark measures these same methods
- `api/Model.cs`: tables and indexes
- `bench/Program.cs`: the slow versions and the measurements
- `web/src`: order list, order details, sales report

## Not included
Login, editing orders and production monitoring. The app is read-only.
