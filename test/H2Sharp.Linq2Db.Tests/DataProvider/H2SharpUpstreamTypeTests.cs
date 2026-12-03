/*
 * Copyright 2026 H2Sharp contributors.
 * Licensed under the MIT License (see LICENSE).
 */
using System.Numerics;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Mapping;

using Xunit;

namespace H2Sharp.Linq2Db.Tests.DataProvider;

/// <summary>
///     The upstream type tests that were set aside because the engine was not ready.
/// </summary>
public class H2SharpUpstreamTypeTests
{
    [Table("BigIntegerRows")]
    private sealed class BigIntegerRow
    {
        [Column("Id", IsPrimaryKey = true)]
        public int Id { get; set; }

        [Column("Value1", DataType = DataType.Decimal, Precision = 78, Scale = 0)]
        public BigInteger Value1 { get; set; }

        [Column("Value2", DataType = DataType.Decimal, Precision = 78, Scale = 0)]
        public BigInteger? Value2 { get; set; }
    }

    [Fact]
    public void A_big_integer_comes_back_as_it_went_in()
    {
        using var db = H2SharpDatabase.Open(nameof(A_big_integer_comes_back_as_it_went_in));

        var value1 = BigInteger.Parse("-12345678901234567890123456789012345678901234567890");
        var value2 = BigInteger.Parse("-22345678901234567890123456789012345678901234567890");

        db.CreateTable<BigIntegerRow>();

        db.Insert(new BigIntegerRow { Id = 1, Value1 = value1, Value2 = value2 });

        var row = db.GetTable<BigIntegerRow>().Single(r => r.Id == 1);

        Assert.Equal(value1, row.Value1);
        Assert.Equal(value2, row.Value2);

        Assert.Equal(1, db.Execute<int>(
            "SELECT COUNT(*) FROM \"BigIntegerRows\" WHERE \"Value1\" = $p",
            new { p = value1 }));

        // The value also survives as a literal instead of a parameter.
        db.InlineParameters = true;
        db.Insert(new BigIntegerRow { Id = 2, Value1 = value2, Value2 = value1 });

        var inline = db.GetTable<BigIntegerRow>().Single(r => r.Id == 2);

        Assert.Equal(value2, inline.Value1);
        Assert.Equal(value1, inline.Value2);
    }

    [Table("UIntRows")]
    private sealed class UIntRow
    {
        [Column("Id", IsPrimaryKey = true)]
        public int Id { get; set; }

        [Column("Field16")]
        public ushort Field16 { get; set; }

        [Column("Field16N")]
        public ushort? Field16N { get; set; }

        [Column("Field32")]
        public uint Field32 { get; set; }

        [Column("Field32N")]
        public uint? Field32N { get; set; }

        [Column("Field64")]
        public ulong Field64 { get; set; }

        [Column("Field64N")]
        public ulong? Field64N { get; set; }
    }

    [Fact]
    public void Unsigned_integers_take_the_wider_H2_types()
    {
        using var db = H2SharpDatabase.Open(nameof(Unsigned_integers_take_the_wider_H2_types));

        db.CreateTable<UIntRow>();

        Assert.Equal("INTEGER", db.Execute<string>(
            "SELECT DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = 'UIntRows' AND COLUMN_NAME = 'Field16'"));
        Assert.Equal("BIGINT", db.Execute<string>(
            "SELECT DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = 'UIntRows' AND COLUMN_NAME = 'Field32'"));
        Assert.Equal("NUMERIC", db.Execute<string>(
            "SELECT DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = 'UIntRows' AND COLUMN_NAME = 'Field64'"));

        var row = new UIntRow
        {
            Id = 1,
            Field16 = ushort.MaxValue,
            Field16N = ushort.MaxValue,
            Field32 = uint.MaxValue,
            Field32N = uint.MaxValue,
            Field64 = ulong.MaxValue,
            Field64N = ulong.MaxValue,
        };

        db.Insert(row);

        // The values are put in as literals as well, not only as parameters.
        db.InlineParameters = true;
        db.Insert(new UIntRow
        {
            Id = 2,
            Field16 = ushort.MaxValue,
            Field16N = null,
            Field32 = uint.MaxValue,
            Field32N = null,
            Field64 = ulong.MaxValue,
            Field64N = null,
        });

        var read = db.GetTable<UIntRow>().OrderBy(r => r.Id).ToArray();

        Assert.Equal(2, read.Length);

        Assert.Equal(row.Field16, read[0].Field16);
        Assert.Equal(row.Field16N, read[0].Field16N);
        Assert.Equal(row.Field32, read[0].Field32);
        Assert.Equal(row.Field32N, read[0].Field32N);
        Assert.Equal(row.Field64, read[0].Field64);
        Assert.Equal(row.Field64N, read[0].Field64N);

        Assert.Equal(ushort.MaxValue, read[1].Field16);
        Assert.Null(read[1].Field16N);
        Assert.Equal(uint.MaxValue, read[1].Field32);
        Assert.Null(read[1].Field32N);
        Assert.Equal(ulong.MaxValue, read[1].Field64);
        Assert.Null(read[1].Field64N);
    }
}
