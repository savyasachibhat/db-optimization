# Order DB — Database Design & Optimization

An order-processing schema built with ASP.NET Core 10 and SQL Server. This is project 3 of a [backend portfolio](../../ROADMAP.md). Unlike the earlier projects, the point here isn't the API itself — it's the database work behind it: how the tables are designed, how a multi-step write stays safe, how to spot and fix a slow query pattern, and real measured numbers from adding the right index.

## What this project shows

- **A properly normalized schema**, and the reasons for each design choice, not just "because that's how it's done":
  - `Address` is its own table (not flat fields on `Customer`), because a customer can have more than one address, and an order keeps its own shipping address even if the customer edits or deletes that address later.
  - `OrderItem.UnitPrice` is a **snapshot** of the product's price at the moment of purchase, not a live reference to `Product.Price`. Product prices change over time; a past order's total must not.
  - `Order.TotalAmount` is stored directly instead of always being summed from `OrderItem` rows — a deliberate denormalization. Recomputing a total from items on every single list query is wasted work once an order is placed and its items stop changing. The code says so in a comment, instead of hiding the tradeoff.
- **A real multi-step write wrapped in one transaction.** Placing an order checks stock for every item, decrements it, creates the order and its items, and creates the payment record — all inside one transaction. If any item doesn't have enough stock, everything rolls back: no order, no stock change, nothing — not even for the items that *would* have succeeded on their own. Proven by a test that puts a valid item first and a stock-shortage item second, and checks the valid item's stock is still untouched afterward.
- **The N+1 query problem, shown and fixed side by side.** `GET /api/orders?mode=naive` loads the order list, then loops and fetches each order's items with a separate query — the exact mistake a loop over a navigation property produces by accident. `mode=optimized` pulls everything in one query with `Include`. Both modes report back exactly how many SQL queries they issued, so the difference isn't a claim, it's a number in the response.
- **A real before/after index benchmark**, measured on this machine against a 50,000-row synthetic dataset — not a guess. See below.

## The index benchmark (real numbers)

The question: "find all cancelled orders from the last 60 days", a typical reporting query, run against 50,000 orders (2,000 customers × 25 orders each) where `OrderStatus` and `OrderDate` had no supporting index.

**Before adding the index** (`SET STATISTICS IO`, same query, 417 matching rows out of 50,000):

```
Table 'Orders'. Scan count 1, logical reads 424
```

424 logical reads is close to the whole table — SQL Server had to scan nearly every page, because nothing pointed it directly at the matching rows.

**After adding a covering index** (`IX_Orders_Status_OrderDate`, with `CustomerId`/`ShippingAddressId`/`TotalAmount` as `INCLUDE` columns so the index alone can answer the query with no lookup back to the table):

```
Table 'Orders'. Scan count 1, logical reads 8
```

**424 → 8 logical reads — a 53x reduction**, for the exact same query against the exact same data. Wall-clock time moved too, though less dramatically since 50,000 rows comfortably fits in SQL Server's memory cache once warm: average warm-run time went from **7.48 ms to 1.33 ms** (about 5.6x). Logical reads are the fairer comparison, since caching can make even a full scan look fast — but either way, the index wins.

One thing worth calling out: my first attempt at this index (just `Status, OrderDate`, no `INCLUDE`) showed **no improvement at all** — SQL Server's optimizer correctly decided that looking up 417 rows back in the clustered index one at a time wasn't any cheaper than scanning 424 pages directly, so it ignored the index and scanned anyway. A non-covering index isn't automatically a win; it only helped once it was covering. That's a real finding from running this, not something assumed in advance.

### How to reproduce this yourself

```bash
cd src/OrderDb.Api
dotnet run -- seed-benchmark 2000 25      # generates ~50,000 orders (takes a minute or two)
dotnet run -- benchmark-query              # times the query against the current schema
```
Logical reads aren't printed by the app (SQL Server only reports them through its own message channel, which isn't reliably readable from .NET client code) — run the query directly instead:
```bash
sqlcmd -S "(localdb)\MSSQLLocalDB" -d OrderDb -Q "SET STATISTICS IO ON; SELECT Id, CustomerId, OrderDate, ShippingAddressId, Status, TotalAmount FROM Orders WHERE Status='Cancelled' AND OrderDate >= DATEADD(day,-60,GETUTCDATE()) ORDER BY OrderDate DESC;"
```

## The N+1 fix (real numbers)

Listing 20 orders with their items:

| Mode | Queries issued |
|---|---|
| `naive` | 21 (1 for the order list + 1 per order for its items) |
| `optimized` | 1 |

## Running locally

You need the .NET 10 SDK. The connection string points to SQL Server LocalDB — the app creates the database and runs migrations automatically on `dotnet run`. The small built-in seed (5 categories, 50 products, 1 demo customer) is enough to try every endpoint without running the benchmark generator above.

```bash
cd src/OrderDb.Api
dotnet run
```

Try it at `/swagger`.

## API

| Method | Route | What it does |
|---|---|---|
| POST | `/api/orders` | Place an order — transactional, rolls back entirely on insufficient stock |
| GET | `/api/orders?mode=naive\|optimized&customerId=&take=` | List orders with items; reports how many SQL queries it issued |
| GET | `/api/orders/{id}` | Get one order |
| GET | `/api/products`, `/api/products/{id}` | Browse the seeded catalog |
| GET | `/api/customers/{id}` | A customer and their addresses |

## Tests

```bash
dotnet test
```

8 tests covering stock decrement on success, rollback on insufficient stock (including the "first item would succeed, second item fails" case), an unknown product, a missing order, and the naive-vs-optimized query count comparison.

These tests run against **SQLite in-memory**, not EF Core's `InMemory` provider. That wasn't the original plan — `InMemory` was used for the first two projects in this portfolio and failed here for two concrete reasons found while writing these tests: it doesn't support real transactions (`BeginTransactionAsync` throws), and it doesn't execute real ADO.NET commands, so the query-counting interceptor never fires. Since transactions and query counting are the two things this project is actually testing, a fake provider that skips both wasn't good enough. SQLite's in-memory mode is a genuine relational engine — real transactions, real command execution — without needing SQL Server for every test run.

## EF Core migrations

```bash
dotnet tool restore
dotnet tool run dotnet-ef migrations add <Name> --project src/OrderDb.Api --startup-project src/OrderDb.Api --output-dir Data/Migrations
```

## Tools, packages & software

**Software & runtime**

| Item | Version | Why it's used |
|---|---|---|
| .NET SDK / ASP.NET Core | `net10.0` | Builds and runs the API and benchmark CLI commands |
| SQL Server LocalDB | Local dev | Real relational database used for schema, transactions, and index benchmarks |
| `sqlcmd` | SQL Server tools | Runs `SET STATISTICS IO ON` directly to measure logical reads before/after indexing |
| `dotnet-ef` (local tool) | `10.0.1` | Creates and applies database migrations for this repo only (see `dotnet-tools.json`) |

**Backend packages**

| Package | Version | Why it's used |
|---|---|---|
| `Microsoft.EntityFrameworkCore.SqlServer` | `10.0.1` | Connects EF Core to SQL Server, including covering indexes and transactions |
| `Microsoft.EntityFrameworkCore.Design` | `10.0.1` | Lets `dotnet-ef` generate migrations from our C# models |
| `Swashbuckle.AspNetCore` | `11.0.1` | Serves Swagger UI to compare `mode=naive` vs `mode=optimized` |
| `System.Security.Cryptography.Pkcs` | `9.0.23` | Explicit version pin for cryptographic support needed by SQL Server libraries |

**Testing packages**

| Package | Version | Why it's used |
|---|---|---|
| `xunit` | `2.9.3` | Runs transaction rollback and N+1 query-count tests |
| `xunit.runner.visualstudio` | `3.1.4` | Lets `dotnet test` and Visual Studio discover and run xUnit tests |
| `Microsoft.NET.Test.Sdk` | `17.14.1` | Core test runner platform used by `dotnet test` |
| `Microsoft.AspNetCore.Mvc.Testing` | `10.0.1` | Boots the real API in memory for full HTTP integration tests |
| `Microsoft.EntityFrameworkCore.Sqlite` | `10.0.1` | Gives tests a real in-memory relational DB that supports transactions and SQL interceptors |
| `SQLitePCLRaw.lib.e_sqlite3` | `3.53.3` | Native SQLite binary used by EF Core's SQLite provider |
| `Microsoft.EntityFrameworkCore.InMemory` | `10.0.1` | Included alongside SQLite in the test project setup |
| `coverlet.collector` | `6.0.4` | Collects code coverage data when running tests |

## Folder structure

```
backend/
  OrderDb.slnx
  dotnet-tools.json
  src/OrderDb.Api/
    Common/              # query counter + its EF Core interceptor
    Controllers/
    Data/                 # DbContext, seeder (small demo + large benchmark generator), migrations
    Models/
      Entities/
      Dtos/
  tests/OrderDb.Tests/
    Unit/
    Integration/
```

## Next steps (not yet done)

Docker, automatic testing on every push (CI/CD), and putting this online with a live link — still to do for every project in the portfolio, see [ROADMAP.md](../../ROADMAP.md).
