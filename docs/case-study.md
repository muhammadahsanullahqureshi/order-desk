# Five slow SQL Server patterns, measured and fixed

Order Desk is an independent demo with invented data: 250,000 orders and 1 million order lines. Each slow version below is code that looks reasonable and works well on a small test database.

**How it was measured.** Each version runs once to warm up, then 3 to 21 times. The table shows the median time seen by the application. Logical reads are the 8 KB pages SQL Server touched. For every pair the benchmark checks that both versions return the same answer. The numbers are from one PC on 2026-12-23, with the database on the same machine and already in memory.

| Case | Slow | Fixed | Logical reads |
|---|---|---|---|
| 1. Missing index | 38 ms | 1.0 ms | 1,308 to 175 |
| 2. One query per row | 30 ms | 1.3 ms | 259 to 214 |
| 3. Function on a column | 40 ms | 1.4 ms | 654 to 50 |
| 4. Paging in memory | 999 ms | 1.4 ms | 6,404 to 216 |
| 5. Cursor report | 1,206 ms | 105 ms | 248,116 to 3,626 |

## 1. Missing index
**Problem:** showing one customer's orders made SQL Server scan an index holding all 250,000 orders.
**Fix:** an index on `(CustomerId, OrderDate)` that also carries the status. SQL Server goes straight to that customer.
**Cost:** every index makes inserts a little slower and takes space, so it should serve a query people really run.

## 2. One query per row
**Problem:** the order list loaded 51 orders, then asked for each customer name and each total separately: 103 queries for one page.
**Fix:** one query that returns the finished rows.
**Worth knowing:** logical reads barely changed. The cost is the 102 extra trips to the database. Here the database is on the same PC, so a trip is nearly free. Over a network with 1 ms per trip, those trips alone would add about 100 ms.

## 3. A function around a column
**Problem:** `OrderDate.Year == 2025 && OrderDate.Month == 3` becomes `DATEPART(...)` in SQL. SQL Server must calculate it for every order, so it cannot jump to March.
**Fix:** `OrderDate >= '2025-03-01' AND OrderDate < '2025-04-01'`. Same answer, and the index on the date is used properly.

## 4. Paging in memory
**Problem:** a `ToListAsync()` placed before `Skip` and `Take` loaded all 250,000 orders to show 50.
**Fix:** page in SQL. The page also asks for one extra row to know whether a next page exists, which avoids counting the whole table.
**Limit:** `OFFSET` still reads the rows it skips, so very deep pages get slower. Paging from the last seen order would fix that if users needed it.

## 5. A report added up row by row
**Problem:** a cursor fetched each order line of the month and updated a running total.
**Fix:** one grouped query.
**What is left:** the plan still scans the whole order-line table for one month of data. At 105 ms that is fine for this report. If it ran often, an indexed summary would be the next thing to test.

## The order I work in
1. Measure first, and keep the slow version's numbers.
2. Read the execution plan to see where the work goes.
3. Change one thing.
4. Check that the answer is the same, then measure again.
