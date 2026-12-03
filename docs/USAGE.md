# Using H2 with linq2db

The **linq2db** provider for **H2Sharp** — the C# port of H2 Database 2.5. This guide is about
using it: connecting, querying, mapping, the functions of H2, reading the catalogue, and what
does not work yet.

- [Quick start](#quick-start)
- [Getting the provider](#getting-the-provider)
- [Opening a connection](#opening-a-connection)
- [The data context](#the-data-context)
- [Mapping](#mapping)
- [Scaffolding](#scaffolding)
- [The functions of H2](#the-functions-of-h2)
- [Window functions](#window-functions)
- [The catalogue](#the-catalogue)
- [The SQL it generates](#the-sql-it-generates)
- [What does not work yet](#what-does-not-work-yet)
- [Building and testing](#building-and-testing)

## Quick start

```csharp
using LinqToDB;
using LinqToDB.DataProvider.H2Sharp;

await using var db = H2SharpTools.CreateDataConnection("Data Source=quickstart;Storage=Memory");

await db.ExecuteAsync("""
    CREATE TABLE "Blogs" (
        "Id" integer NOT NULL,
        "Name" varchar(100) NOT NULL,
        "Created" timestamp NOT NULL,
        CONSTRAINT "PK_Blogs" PRIMARY KEY ("Id")
    )
    """);

await db.InsertAsync(new Blog { Id = 1, Name = "Foo", Created = DateTime.UtcNow });

var foo = await db.GetTable<Blog>()
    .Where(b => b.Name.StartsWith("F"))
    .OrderBy(b => b.Id)
    .ToListAsync();

[Table("Blogs")]
public class Blog
{
    [Column("Id", IsPrimaryKey = true)]
    public int Id { get; set; }

    [Column("Name")]
    public string Name { get; set; } = "";

    [Column("Created")]
    public DateTime Created { get; set; }
}
```

The database is in memory, so it is gone when the connection is closed. A database that outlives
a connection is a file database: `Data Source=./data/mydb;Storage=File`. `Storage` defaults to
`File`, so it is worth writing in every connection string.

## Getting the provider

The provider is built for **.NET 8** and **.NET 10**, and so is the engine under it:

```sh
dotnet add package H2Sharp.Linq2Db --prerelease
```

The package depends on the published `H2Sharp` engine package and on `linq2db 6.5.0`. The
current prerelease is `6.5.3-alpha.4`; the engine is `0.1.44-alpha.2`.

The repository itself builds against the engine's sibling checkout while both are being developed;
linq2db comes from its released package. The paths are overridden with the `H2SharpProject` and
`LinqToDbProject` properties: the engine defaults to `../h2sharp`, and `LinqToDbProject` switches
linq2db to a local checkout:

```xml
<ProjectReference Include="..\..\h2sharp\src\H2Sharp\H2Sharp.csproj" />
```

## Opening a connection

Four ways, all of them naming the same database.

**A data connection of your own.** The connection string is the classic ADO.NET spelling:

```csharp
using LinqToDB.DataProvider.H2Sharp;

await using var db = H2SharpTools.CreateDataConnection("Data Source=mydb;Storage=Memory");
```

**An owning data source.** The data source keeps an in-memory database alive between connections
and applies its extension registrations to every connection it creates:

```csharp
using H2Sharp.Data;

using var source = new H2DataSourceBuilder("Data Source=mydb;Storage=Memory")
    .ConfigureExtensions(extensions => extensions.RegisterUdf<int, int>(
        "DOUBLE_IT", value => value * 2, deterministic: true))
    .Build();

await using var db = H2SharpTools.CreateDataConnection(source);
```

`H2SharpTools.CreateDataConnection(source)` uses linq2db's connection factory: every connection
the data context needs is opened by the same data source, so the in-memory database outlives a
single connection and the registered functions are available on each one.

A bare `H2Connection` is not an owner of the database and does not share it: the engine's own
guide makes `H2DataSource` the only correct entry point, and the provider follows that rule by
keeping one data source per connection string and creating every connection through it.

**A data context.** The provider is asked for by hand and the connection string is given to it:

```csharp
using LinqToDB;
using LinqToDB.DataProvider.H2Sharp;

public class BlogContext : DataContext
{
    public BlogContext(string connectionString)
        : base(new DataOptions()
            .UseConnectionString(H2SharpTools.GetDataProvider(), connectionString))
    {
    }

    public ITable<Blog> Blogs => GetTable<Blog>();
}
```

A data context closes its connection between commands. The connection string is resolved through
`H2SharpDataSources`, which keeps one data source per database, so an in-memory database lives
for the lifetime of that data source and is not lost between the context's connections. A file
database is still the way to make the data survive the process:

```csharp
using var ctx = new BlogContext("Data Source=./data/blogs;Storage=File");
```

When you own the data source yourself, give the context its connection factory; then its
extensions apply to every connection:

```csharp
using var source = new H2DataSourceBuilder("Data Source=./data/blogs;Storage=File")
    .ConfigureExtensions(extensions => extensions.RegisterUdf<int, int>(
        "DOUBLE_IT", value => value * 2, deterministic: true))
    .Build();

using var ctx = new DataContext(new DataOptions()
    .UseConnectionFactory(H2SharpTools.GetDataProvider(), _ => source.OpenConnection()));
```

**By the name of a configuration.** The provider registers itself under the name `H2Sharp`
when its assembly is loaded, so a connection configured under that name is found:

```csharp
var db = new DataConnection("H2Sharp");
```

### The connection string

The connection string is the classic `key=value` spelling the engine's ADO layer takes:

| What is written | What the engine opens |
|---|---|
| `Data Source=mydb;Storage=Memory` | the in-memory database `mydb` |
| `Data Source=./data/mydb;Storage=File` | the file database `./data/mydb` |
| `Data Source=mydb;Storage=Memory;Mode=PostgreSQL` | the same, in PostgreSQL compatibility mode |

`Data Source` names the database, `Storage` selects `Memory` or `File`, and the other keys are
the engine's settings (`Mode`, `PAGE_SIZE`, `IFEXISTS`, …). A JDBC URL (`jdbc:h2:mem:mydb`) is
not a connection string here: the engine's ADO layer accepts only the classic form.

## The data context

`DataConnection` is the whole API; `DataContext` is the same thing with a type that knows its
tables. Both work with the async methods, and both take part in a transaction:

```csharp
await using var tx = await db.BeginTransactionAsync();
try
{
    await db.InsertAsync(new Blog { Id = 2, Name = "Bar", Created = DateTime.UtcNow });
    await tx.CommitAsync();
}
catch
{
    await tx.RollbackAsync();
    throw;
}
```

### Seeing the SQL

The last statement the provider sent is on the connection:

```csharp
db.GetTable<Blog>().Where(b => b.Name == "Foo").ToList();

Console.WriteLine(db.LastQuery);
```

The text is put there when the statement is sent, so a statement the engine refuses *while it
runs* is there too. A statement the engine refuses to *read* — one it cannot parse — never
reaches the database and is not on the connection.

## Mapping

The attributes are linq2db's own: `[Table]`, `[Column]`, and the rest.

```csharp
[Table("Blogs")]
public class Blog
{
    [Column("Id", IsPrimaryKey = true)]
    public int Id { get; set; }

    [Column("Name", Length = 100)]
    public string Name { get; set; } = "";

    [Column("Created")]
    public DateTime Created { get; set; }
}
```

The types are H2's, not the ones of some other database:

| C# | H2 |
|---|---|
| `bool` | `boolean` |
| `byte`, `sbyte`, `short` | `smallint` |
| `int` | `integer` |
| `long` | `bigint` |
| `float` | `real` |
| `double` | `double` |
| `decimal` | `numeric(18,2)`, unless precision and scale are given |
| `string` | `varchar` |
| `char` | `char` |
| `string` (long) | `clob` |
| `byte[]` | `varbinary` |
| `Guid` | `uuid` |
| `DateTime` | `timestamp` |
| `DateOnly` | `date` |
| `TimeOnly` | `time` |
| `DateTimeOffset` | `timestamp with time zone` |
| `TimeSpan` | `time`; with `DataType.Interval`, `interval day to second` |
| `ushort`, `uint`, `ulong` | `integer`, `bigint`, `numeric(20,0)` |
| `BigInteger` | `numeric`; precision is taken from the column when it is declared |
| `int[]` | `integer ARRAY` |

The name of an array is the name of the type of its elements and the word `ARRAY` after it —
`integer ARRAY`, `varchar ARRAY`. H2 does not know the brackets of PostgreSQL (`integer[]`).
The mapping schema of the provider knows the array types, so the name does not have to be
said by hand; it can still be, for a type the schema does not know:

```csharp
db.MappingSchema.SetDataType(typeof(int[]), DataType.Int32 | DataType.Array);
```

The functions of H2 for an array are `H2SharpSpecificExtensions.ArrayAppend`,
`ArrayCat`, `ArrayContains`, `Cardinality` and `ArrayLength` — they are the functions of
H2 2.5: `ARRAY_APPEND`, `ARRAY_CAT`, `ARRAY_CONTAINS`, `CARDINALITY` and `ARRAY_LENGTH`.

The engine reads the type `ARRAY`, creates a table with such a column, and reads array literals
and functions.

An identity column and a sequence are the two things the engine draws numbers with, and
the engine reads both now: the DDL `GENERATED BY DEFAULT AS IDENTITY` it takes, the
`CREATE SEQUENCE` it takes, and the value of a key comes back through `FINAL TABLE` — the
form the H2 grammar has for it.

An enum is stored as its mapped value when `[MapValue]` is used, and `InsertOrUpdate` is
written as H2's `MERGE INTO … USING … ON … WHEN MATCHED/NOT MATCHED`. `BulkCopy` supports
`RowByRow`, `MultipleRows` and the provider-specific fallback.

## Scaffolding

Scaffolding reads the catalogue, and linq2db has three ways to do it. All of them ask the
provider's schema provider, and the schema provider reads `INFORMATION_SCHEMA` the way H2 2.5
keeps it.

**The command line.** linq2db ships a tool called `dbtools` with a `scaffold` command:

```bash
dbtools scaffold --config h2sharp.json --provider H2Sharp --output BlogContext.cs
```

**The API.** `LinqToDB.Scaffold` builds the model and the code:

```csharp
using LinqToDB.Scaffold;

var scaffolder = new Scaffolder(
    new CSharpLanguageProvider(),
    new DefaultNameConversionProvider(),
    ScaffoldOptions.Default());

var model = scaffolder.LoadDataModel(new DataOptions()
    .UseConnectionString(H2SharpTools.GetDataProvider(), "Data Source=mydb;Storage=Memory"));

var files = scaffolder.GenerateCodeModel(model);
```

**A template.** The templates of linq2db belong to the providers that ship with it, so a
provider outside it needs a template of its own.

Whichever way is used, the catalogue has to be there. It is in the port now, so scaffolding
reads it — with the tables, their columns, the primary keys and the references ✓.

## The functions of H2

H2 has functions of its own, and the provider offers them under
`H2SharpSpecificExtensions`. They are called in the query like any other method:

```csharp
using LinqToDB.DataProvider.H2Sharp;

var names = await db.GetTable<Blog>()
    .Where(b => H2SharpSpecificExtensions.ILike(b.Name, "f%"))
    .Select(b => H2SharpSpecificExtensions.Upper(b.Name))
    .ToListAsync();
```

| Group | Functions |
|---|---|
| Date and time | `DateAdd`, `DateDiff`, `DateTrunc`, `Year`, `Month`, `Day`, `DayOfMonth`, `DayOfWeek`, `DayOfYear`, `Hour`, `Minute`, `Second`, `Quarter`, `Week`, `DayName`, `MonthName` |
| Strings | `ILike`, `Locate`, `LeftPad`, `RightPad`, `Translate`, `Repeat`, `Space`, `QuoteIdentifier`, `Ascii`, `Char`, `Chr`, `StringDecode`, `StringEncode`, `StringToUtf8`, `Utf8ToString`, `HexToRaw`, `RawToHex`, `Insert`, `ConcatWithSeparator` |
| Numbers | `Sign`, `Truncate`, `Cotangent`, `RoundMagic` |
| Bits | `BitAnd`, `BitOr`, `BitXor`, `BitNot`, `BitNand`, `BitNor`, `BitXnor`, `BitGet`, `BitCount`, `LeftShift`, `RightShift`, `UnsignedLeftShift`, `UnsignedRightShift`, `RotateLeft`, `RotateRight` |
| Compressed text | `Compress`, `Expand` |
| Sounds | `Soundex`, `SoundexDifference` |

Three of them are worth a word.

**`ILike` is an operator in H2, not a function.** H2 2.5 has `ILIKE` as an operator, so the
text it stands on has to be a column of the table: a parameter is not a value an operator can
stand on.

**The unit of a date function is written out.** H2 wants the unit of `DATEADD` as a word in
the statement and not as a parameter, so the provider writes it in:

```csharp
H2SharpSpecificExtensions.DateAdd("DAY", 1, blog.Created)
// DATEADD('DAY', $p0, "Created")
```

**`LOCATE` takes the substring first.** H2 2.5 has the arguments the other way round from the
function of the SQL standard: `Locate(substring, value)` is `LOCATE(substring, value)`.

The calls belong to the database and nowhere else. A call whose arguments are known is still
sent to the database, because there the function may be a different one, or may not be there
at all.

### XML as text

H2 2.5 has no `XML` data type, but it has the XML construction functions `XMLNODE`, `XMLTEXT`,
`XMLATTR`, `XMLCOMMENT`, `XMLCDATA` and `XMLSTARTDOC`; they produce text. linq2db reads that
text into `XDocument` and `XmlDocument`, and a parse function is registered like any other
.NET function:

```csharp
using H2Sharp.Data;

using var source = new H2DataSourceBuilder("Data Source=xml;Storage=Memory")
    .ConfigureExtensions(extensions => extensions.RegisterUdf<string?, string?>(
        "XMLPARSE", xml => xml, deterministic: true))
    .Build();

using var db = H2SharpTools.CreateDataConnection(source);

var document = db.Execute<XDocument>("SELECT XMLPARSE($p)", new DataParameter("p", "<xml/>"));
var built = db.Execute<string>("SELECT XMLNODE('a', NULL, 'x')");   // <a>x</a>
```

### Functions and aggregates of your own

A SQL alias of H2 2.5 is Java code stored in the database, and the port does not store
executable code (D-037). A .NET function, table function or aggregate is registered on the
connection instead; the SQL call is then an ordinary call:

```csharp
using H2Sharp.Data;
using H2Sharp.Data.Extensions;
using H2Sharp.Values;

using var source = new H2DataSourceBuilder("Data Source=functions;Storage=Memory")
    .ConfigureExtensions(extensions =>
        extensions.RegisterAggregate("CUSTOM_AVG", () => new CustomAverage()))
    .Build();
using var db = H2SharpTools.CreateDataConnection(source);

var rows = await db.GetTable<Row>()
    .GroupBy(row => row.GroupName)
    .Select(group => group.CustomAvg(row => row.Value))
    .ToListAsync();
```

`CustomAverage` is an `IH2Aggregate` (or `AggregateBase`); the registration happens before
the connection is opened, and the name is called from SQL like a built-in aggregate.

## Table functions

H2 has table functions: a function that gives a *table*. The provider offers the range table
of H2 and `UNNEST` under `H2SharpTableFunctions`, and they are called in the query like any
other method:

```csharp
using LinqToDB.DataProvider.H2Sharp;

var rows = await (from blog in db.GetTable<Blog>()
                  from number in db.SystemRange(1, 3)
                  where number.X <= blog.Id
                  select new { blog.Name, number.X })
    .ToListAsync();
```

`SYSTEM_RANGE(min, max)` gives a row per number of the range, and the number is the only
column it has — `H2SharpRangeRow.X`. The step, when there is one, is added to the start and
the range stops at the end: `SYSTEM_RANGE(1, 10, 2)` gives 1, 3, 5, 7, 9.

The statement the provider writes for it is H2's own:

```sql
SELECT "row_1"."Name", "range_1"."X"
FROM "Rows" "row_1", "SYSTEM_RANGE"(1, 3) "range_1"
WHERE "range_1"."X" <= CAST("row_1"."Id" AS bigint)
```

**A table function can read the outer row.** H2 2.5 itself has no `LATERAL` and no
`CROSS APPLY` — the reference refuses both. The H2Sharp engine reads `LATERAL` as the approved
deviation D-057, and the provider writes linq2db's `CROSS APPLY`/`OUTER APPLY` as
`CROSS JOIN LATERAL`/`LEFT JOIN LATERAL … ON 1=1`. That is what lets `UNNEST(row.Values)` and
registered table UDFs read the row of an outer table:

```csharp
var values = await (from row in db.GetTable<RowWithArray>()
                    from value in db.Unnest(row.Values)
                    select value.Value)
    .ToListAsync();
```

`SYSTEM_RANGE` is still resolved only as an ordinary `FROM` item, so its bound cannot read an
outer row. The rows a query needs per row of a table are cut by a condition, as in the example
above: the range is asked for its own bounds, and the condition says how many of them belong to
the row.

The engine reads the comma join, `CROSS JOIN` and `JOIN … ON`, so the range table's rows come
back as the H2 2.5 statement describes.

## Window functions

H2 2.5 has the window functions: `ROW_NUMBER`, `RANK`, `DENSE_RANK`, `LAG`, `LEAD`,
`FIRST_VALUE`, `LAST_VALUE`, `NTH_VALUE`, `NTILE`, `PERCENT_RANK` and `CUME_DIST`. In linq2db
they are a chain:

```csharp
using LinqToDB;

var ranked = await db.GetTable<Blog>()
    .OrderBy(b => b.Id)
    .Select(b => new
    {
        b.Id,
        Number = Sql.Ext.RowNumber().Over().OrderBy(b.Id).ToValue(),
    })
    .ToListAsync();
```

and with a partition and a running neighbour:

```csharp
var withPrevious = await db.GetTable<Blog>()
    .OrderBy(b => b.Id)
    .Select(b => new
    {
        b.Id,
        Previous = Sql.Ext.Lag(b.Name).Over().PartitionBy(b.Name).OrderBy(b.Id).ToValue(),
    })
    .ToListAsync();
```

The window clause is linq2db's; the provider's part is the dialect around it — the identifiers
in quotes, the parameters named. The engine reads `OVER` and runs the window functions.

## The catalogue

The provider reads the catalogue the way H2 2.5 keeps it: the objects in
`INFORMATION_SCHEMA.TABLES`, the columns in `INFORMATION_SCHEMA.COLUMNS`, the keys in
`INFORMATION_SCHEMA.TABLE_CONSTRAINTS` and `INFORMATION_SCHEMA.KEY_COLUMN_USAGE`, the
references in `INFORMATION_SCHEMA.REFERENTIAL_CONSTRAINTS`, the routines in
`INFORMATION_SCHEMA.ROUTINES` and their parameters in `INFORMATION_SCHEMA.PARAMETERS`.

```csharp
var schema = db.DataProvider.GetSchemaProvider().GetSchema(db);

var table = schema.Tables.First(t => t.TableName == "Blogs");
var id = table.Columns.First(c => c.ColumnName == "Id");

Console.WriteLine(id.DataType);        // Int32
Console.WriteLine(id.IsPrimaryKey);    // True
```

The options of `GetSchemaOptions` work as they do everywhere else in linq2db: the schemas to
include or to leave out, the default schema, whether the tables and the references are wanted
at all.

The catalogue's own tables are left out unless that schema is asked for by name.

The keys are read with three questions and matched in the provider — the constraints, the columns
of every constraint, and the constraint every reference points at. H2 2.5 can answer those with a
join of the catalogue views too, but the separate questions are enough for the provider and keep
the catalogue read independent of the join support of the engine.

The catalogue names the database the way H2 2.5 does (its short name), and the collation of a
character column is the database collation.

## The SQL it generates

| | |
|---|---|
| Identifiers | always quoted, the way H2 documents it: an unquoted identifier folds to upper case and a quoted one does not |
| Types | H2's own: `varchar`, `char`, `numeric`, `varbinary`, `uuid`, `json`, `clob`, `blob`, `timestamp`, `time`, `boolean`, `smallint`, `integer`, `bigint`, `real`, `double` |
| Paging | `LIMIT n` / `OFFSET n`, with the number as a parameter |
| Concatenation | `CONCAT(a, b)` — the function H2 2.5 has |
| Parameters | named `$name`, which the ADO layer rewrites into `$N` before the statement is parsed |
| Table alias | without the `AS`: `FROM "Blogs" "b"` — the grammar allows both spellings ("[ [ AS ] newTableAlias ]"), and the bare one is the shorter |

The capabilities the provider declares are H2 2.5's, not the engine's current ones: a provider
that declared the engine's abilities would be describing a database that does not exist.

Two things to know when a query does not do what it should:

* The engine has no `SCOPE_IDENTITY()`, `IDENTITY()` or `LAST_INSERT_ID()` — H2 2.5 has
  neither, and no `RETURNING` either. The value of a generated key comes back through
  `FINAL TABLE`, which is the form the H2 grammar has for it:

  ```sql
  SELECT "Id" FROM FINAL TABLE (INSERT INTO "Rows" ("Name") VALUES ($Name));
  ```

  The engine reads `FINAL TABLE` now, so the value comes to the caller.

## What does not work yet

Both suites are green, and there are no `BlockedByPort` tests: every form the tests exercise is
read by the engine. What remains is of two kinds.

**Not in H2 2.5.** The provider does not translate PostgreSQL-only features, because H2 has no
counterpart for them: `jsonb`, `xml` as a separate type, range types, unsigned integer types,
PostgreSQL composite types, `CREATE AGGREGATE` with a SQL body, PostgreSQL's binary `COPY`, and
the Npgsql types. They are listed with the reason in [DIVERGENCES.md](DIVERGENCES.md).

Several of those have H2-shaped answers and are supported: XML is text (`XMLNODE`/`XMLTEXT` and
a registered `XMLPARSE`), `XDocument` and `XmlDocument` are read from it, SQL `ROW` is a value,
and .NET scalar, table and aggregate functions are registered through `IH2Extensions` and called
from linq2db.

**Not in the port by design.** `CREATE ALIAS` is Java code stored in the database, and the port
does not store executable code (D-037 in the engine's
[APPROVED_DEVIATIONS.md](https://github.com/dimzon/h2sharp/blob/main/docs/APPROVED_DEVIATIONS.md)).
A function is registered on the connection through the engine's `IH2Extensions.RegisterUdf`, not
created with SQL.

A memory database lives as long as its data source. `H2SharpDataSources` keeps one data source
per database named by a connection string, so a data context works with `Storage=Memory` as
well; use an explicit `H2DataSource` when the context must see registered extensions.

## Building and testing

The engine is a sibling checkout; the path is overridden with the `H2SharpProject` property.

```bash
dotnet build src/H2Sharp.Linq2Db/H2Sharp.Linq2Db.csproj -c Release
dotnet test test/H2Sharp.Linq2Db.Tests/H2Sharp.Linq2Db.Tests.csproj -c Release
```

The tests come in two runs. The first is what the provider can do; the second is the list of the
engine's remaining defects, and it is empty: the provider suite passes 104 tests on both
frameworks, and no test carries `BlockedByPort`.

```bash
# green: everything that can pass does pass
dotnet test test/H2Sharp.Linq2Db.Tests/H2Sharp.Linq2Db.Tests.csproj -c Release --filter "Category!=BlockedByPort"

# the port's defects, listed
dotnet test test/H2Sharp.Linq2Db.Tests/H2Sharp.Linq2Db.Tests.csproj -c Release --filter "Category=BlockedByPort"
```

The `ModelTests` set asks the provider about a live database — a forum, filled with the same
rows every run — and it comes in the same two runs. It passes 180 tests on both frameworks, and
its `BlockedByPort` run is empty as well:

```bash
dotnet test test/H2Sharp.Linq2Db.ModelTests/H2Sharp.Linq2Db.ModelTests.csproj -c Release --filter "Category!=BlockedByPort"
dotnet test test/H2Sharp.Linq2Db.ModelTests/H2Sharp.Linq2Db.ModelTests.csproj -c Release --filter "Category=BlockedByPort"
```
