/*
 * Copyright 2026 H2Sharp contributors.
 * Licensed under the MIT License (see LICENSE).
 */
using LinqToDB;
using LinqToDB.DataProvider.H2Sharp;
using LinqToDB.Mapping;

using Xunit;

namespace H2Sharp.Linq2Db.Tests.DataProvider;

/// <summary>
///     `UNNEST` over the array of each row, as the upstream PostgreSQL test does.
/// </summary>
/// <remarks>
///     H2 2.5 has `UNNEST` as a table function. The upstream test calls it with the array of
///     an outer row, which needs `LATERAL`; the H2Sharp engine reads `LATERAL` as the approved
///     deviation D-057, and the provider writes `CROSS JOIN LATERAL` for linq2db's `CROSS APPLY`.
/// </remarks>
public class H2SharpUnnestTests
{
    [Table("ArrayRows")]
    private sealed class ArrayRow
    {
        [Column("Id", IsPrimaryKey = true)]
        public int Id { get; set; }

        [Column("Values")]
        public string[] Values { get; set; } = [];
    }

    [Fact]
    public void The_array_of_every_row_is_read_as_rows()
    {
        using var db = H2SharpDatabase.Open(nameof(The_array_of_every_row_is_read_as_rows));

        db.CreateTable<ArrayRow>();
        db.Insert(new ArrayRow { Id = 1, Values = ["a", "b"] });
        db.Insert(new ArrayRow { Id = 2, Values = ["c"] });

        var values = (from row in db.GetTable<ArrayRow>()
                      from value in db.Unnest(row.Values)
                      orderby row.Id, value.Value
                      select value.Value).ToArray();

        Assert.Equal(["a", "b", "c"], values);
    }
}
