/*
 * Copyright 2026 H2Sharp contributors.
 * Licensed under the MIT License (see LICENSE).
 */
using H2Sharp.Data;
using H2Sharp.Data.Extensions;

using LinqToDB;
using LinqToDB.DataProvider.H2Sharp;
using LinqToDB.Mapping;

using Xunit;

namespace H2Sharp.Linq2Db.Tests.DataProvider;

/// <summary>
///     A table-valued .NET function whose result is a set of rows — the H2Sharp answer to
///     PostgreSQL's record-returning table function.
/// </summary>
public static class H2SharpRecordFunction
{
    [Sql.TableFunction("RECORD_ROWS", argIndices: new[] { 1, 2 })]
    public static ITable<RecordRows> RecordFunctionRows(this IDataContext db, int? first, int? second)
        => throw new ServerSideOnlyException(nameof(RecordFunctionRows));
}

public sealed class RecordRows
{
    [Column("param3")]
    public int? Param3 { get; set; }

    [Column("param4")]
    public int? Param4 { get; set; }
}

[Table("RecordSeed")]
public sealed class RecordSeed
{
    [Column("Id", IsPrimaryKey = true)]
    public int Id { get; set; }
}

public class H2SharpRecordTableFunctionTests
{
    [Fact]
    public void A_table_function_answers_rows_of_its_own_shape()
    {
        const string name = nameof(A_table_function_answers_rows_of_its_own_shape);

        using var source = new H2DataSourceBuilder($"Data Source={name};Storage=Memory")
            .ConfigureExtensions(extensions => extensions.RegisterTableUdf<int?, int?>(
                "RECORD_ROWS", (first, second) =>
                    new H2TableUdfResult(
                        [
                            new H2TableUdfColumn("param3", typeof(int)),
                            new H2TableUdfColumn("param4", typeof(int)),
                        ],
                        [
                            new object?[] { first, 23 },
                            new object?[] { 333, second },
                        ])))
            .Build();
        using var db = H2SharpTools.CreateDataConnection(source);

        db.CreateTable<RecordSeed>();
        db.Insert(new RecordSeed { Id = 1 });
        db.Insert(new RecordSeed { Id = 2 });

        var rows = (from seed in db.GetTable<RecordSeed>()
                    from row in db.RecordFunctionRows(seed.Id, 2)
                    orderby row.Param3, row.Param4
                    select row).ToArray();

        Assert.Equal(4, rows.Length);
        Assert.Equal(1, rows[0].Param3);
        Assert.Equal(23, rows[0].Param4);
        Assert.Equal(2, rows[1].Param3);
        Assert.Equal(23, rows[1].Param4);
        Assert.Equal(333, rows[2].Param3);
        Assert.Equal(2, rows[2].Param4);
        Assert.Equal(333, rows[3].Param3);
        Assert.Equal(2, rows[3].Param4);
    }
}
