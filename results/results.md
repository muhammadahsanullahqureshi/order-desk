# Results

2026-12-23, SQL Server 17.0.4025.3, Express Edition (64-bit), local machine, 250,000 orders, 999,997 order lines.
Time is the median of the runs after one warm-up, measured in the application, with data already in memory.

| Case | Version | Time | Logical reads | SQL queries | How SQL Server reads the tables |
|---|---|---|---|---|---|
| 1. One customer's orders | Slow: no index on customer and date | 38 ms | 1,308 | 1 | Index Seek IX_Customers_Name, Index Scan IX_Orders_OrderDate, Clustered Index Seek PK_OrderLines |
| | Fixed: index on (CustomerId, OrderDate) | 1.0 ms | 175 | 1 | Index Seek IX_Customers_Name, Index Seek IX_Orders_CustomerId_OrderDate, Clustered Index Seek PK_OrderLines |
| 2. First page of the order list | Slow: one query per order for its customer and total | 30 ms | 259 | 103 | Clustered Index Seek PK_OrderLines |
| | Fixed: one query for the whole page | 1.3 ms | 214 | 1 | Clustered Index Scan PK_Customers, Index Scan IX_Orders_OrderDate, Clustered Index Seek PK_OrderLines |
| 3. Orders in one month | Slow: YEAR() and MONTH() around the date column | 40 ms | 654 | 1 | Index Scan IX_Orders_CustomerId_OrderDate |
| | Fixed: a plain date range | 1.4 ms | 50 | 1 | Index Seek IX_Orders_OrderDate |
| 4. Page 3 of the order list | Slow: load every order, then page in memory | 999 ms | 6,404 | 1 | Clustered Index Scan PK_OrderLines, Clustered Index Scan PK_Customers, Index Scan IX_Orders_CustomerId_OrderDate |
| | Fixed: page in SQL | 1.4 ms | 216 | 1 | Clustered Index Scan PK_Customers, Index Scan IX_Orders_OrderDate, Clustered Index Seek PK_OrderLines |
| 5. Sales report for one month | Slow: a cursor adding up one order line at a time | 1,206 ms | 248,116 | 1 | Cursor, row by row |
| | Fixed: one grouped query | 105 ms | 3,626 | 1 | Clustered Index Scan PK_Products, Index Seek IX_Orders_OrderDate, Clustered Index Scan PK_OrderLines |
