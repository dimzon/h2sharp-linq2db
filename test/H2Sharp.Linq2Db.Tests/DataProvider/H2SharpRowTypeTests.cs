/*
 * Copyright 2026 H2Sharp contributors.
 * Licensed under the MIT License (see LICENSE).
 */
using LinqToDB;
using LinqToDB.Data;

using Xunit;

namespace H2Sharp.Linq2Db.Tests.DataProvider;

/// <summary>
///     A SQL ROW value, which H2 2.5 has and the engine reads as an array of fields.
/// </summary>
public class H2SharpRowTypeTests
{
    [Fact]
    public void A_row_comes_back_as_its_fields()
    {
        using var db = H2SharpDatabase.Open(nameof(A_row_comes_back_as_its_fields));

        var row = Assert.IsType<object[]>(db.Execute<object>("SELECT ROW(1, 'x')"));

        Assert.Equal(2, row.Length);
        Assert.Equal(1, Convert.ToInt32(row[0], System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("x", row[1]);
    }
}
