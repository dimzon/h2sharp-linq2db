/*
 * Copyright 2026 H2Sharp contributors.
 * Licensed under the MIT License (see LICENSE).
 */
using System.Data.Common;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.Mapping;

using Xunit;

namespace H2Sharp.Linq2Db.Tests.DataProvider;

/// <summary>
///     The provider checks that other linq2db providers carry as conformance tests: values,
///     enum mapping, bulk copy and transactions.
/// </summary>
public class H2SharpConformanceTests
{
    private enum TestEnum
    {
        [MapValue("A")]
        AA,

        [MapValue("B")]
        BB,
    }

    [Fact]
    public void An_enum_comes_back_by_its_mapped_value()
    {
        using var db = H2SharpDatabase.Open(nameof(An_enum_comes_back_by_its_mapped_value));

        Assert.Equal(TestEnum.AA, db.Execute<TestEnum>("SELECT 'A'"));
        Assert.Equal(TestEnum.AA, db.Execute<TestEnum?>("SELECT 'A'"));
        Assert.Equal(TestEnum.BB, db.Execute<TestEnum>("SELECT 'B'"));
        Assert.Equal(TestEnum.BB, db.Execute<TestEnum?>("SELECT 'B'"));
    }

    [Fact]
    public void An_enum_parameter_uses_its_mapped_value()
    {
        using var db = H2SharpDatabase.Open(nameof(An_enum_parameter_uses_its_mapped_value));

        Assert.Equal("A", db.Execute<string>("SELECT $p", new { p = TestEnum.AA }));
        Assert.Equal("B", db.Execute<string>("SELECT $p", new { p = (TestEnum?)TestEnum.BB }));
    }

    [Fact]
    public void A_date_only_comes_back_as_it_went_in()
    {
        using var db = H2SharpDatabase.Open(nameof(A_date_only_comes_back_as_it_went_in));

        H2SharpTypeRoundTrip.Check<DateOnly?>(
            db, "D", "date", new DateOnly(2025, 4, 3), DataType.Date);
    }

    [Fact]
    public void A_time_only_comes_back_as_it_went_in()
    {
        using var db = H2SharpDatabase.Open(nameof(A_time_only_comes_back_as_it_went_in));

        H2SharpTypeRoundTrip.Check<TimeOnly?>(
            db, "T", "time", new TimeOnly(12, 13, 14), DataType.Time);
    }

    [Fact]
    public void A_duration_comes_back_as_it_went_in()
    {
        using var db = H2SharpDatabase.Open(nameof(A_duration_comes_back_as_it_went_in));

        var value = TimeSpan.FromDays(2) + TimeSpan.FromHours(3);

        db.Execute("""
            CREATE TABLE "Durations" (
                "Id" integer NOT NULL,
                "Value" interval day to second,
                CONSTRAINT "PK_Durations" PRIMARY KEY ("Id")
            )
            """);

        db.Execute(
            "INSERT INTO \"Durations\" VALUES (1, $p)",
            new DataParameter("p", value, DataType.Interval));

        Assert.Equal(value, db.Execute<TimeSpan?>(
            "SELECT \"Value\" FROM \"Durations\" WHERE \"Id\" = 1"));
    }

    [Table("DurationRows")]
    private sealed class DurationRow
    {
        [Column("Id", IsPrimaryKey = true)]
        public int Id { get; set; }

        [Column("Value", DataType = DataType.Interval)]
        public TimeSpan Value { get; set; }
    }

    [Fact]
    public void A_duration_column_is_created_and_written()
    {
        using var db = H2SharpDatabase.Open(nameof(A_duration_column_is_created_and_written));

        var value = TimeSpan.FromDays(2) + TimeSpan.FromHours(3);

        db.CreateTable<DurationRow>();
        db.Insert(new DurationRow { Id = 1, Value = value });

        var read = db.GetTable<DurationRow>().Single();

        Assert.Equal(value, read.Value);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.Epsilon)]
    [InlineData(double.MaxValue)]
    public void A_special_double_comes_back_as_it_went_in(double value)
    {
        using var db = H2SharpDatabase.Open(
            $"{nameof(A_special_double_comes_back_as_it_went_in)}_{value}");

        H2SharpTypeRoundTrip.Check<double?>(db, "D", "double", value, DataType.Double);
    }

    [Fact]
    public void A_large_lob_comes_back_as_it_went_in()
    {
        using var db = H2SharpDatabase.Open(nameof(A_large_lob_comes_back_as_it_went_in));

        var text = new string('x', 100_000);
        var bytes = Enumerable.Repeat((byte)0x5A, 100_000).ToArray();

        db.Execute("""
            CREATE TABLE "Lobs" (
                "Id" integer NOT NULL,
                "Text" clob,
                "Bytes" blob,
                CONSTRAINT "PK_Lobs" PRIMARY KEY ("Id")
            )
            """);

        db.Execute(
            "INSERT INTO \"Lobs\" VALUES (1, $text, $bytes)",
            new DataParameter("text", text, DataType.Text),
            new DataParameter("bytes", bytes, DataType.Blob));

        Assert.Equal(text, db.Execute<string>("SELECT \"Text\" FROM \"Lobs\" WHERE \"Id\" = 1"));
        Assert.Equal(bytes, db.Execute<byte[]>("SELECT \"Bytes\" FROM \"Lobs\" WHERE \"Id\" = 1"));
    }

    [Fact]
    public void The_provider_builds_a_typed_reader_expression()
    {
        using var db = H2SharpDatabase.Open(nameof(The_provider_builds_a_typed_reader_expression));
        using var reader = db.ExecuteReader("SELECT 1");

        var provider = db.DataProvider;
        var raw = reader.Reader!;
        var parameter = Expression.Parameter(typeof(DbDataReader));
        var typedReader = Expression.Convert(parameter, provider.DataReaderType);
        var expression = (Expression<Func<DbDataReader, int, int>>)provider.GetReaderExpression(
            raw, 0, typedReader, typeof(int));
        var read = expression.CompileExpression();

        Assert.True(raw.Read());
        Assert.Equal(1, read(raw, 0));
    }

    [Table("BulkRows")]
    private sealed class BulkRow
    {
        [Column("Id", IsPrimaryKey = true)]
        public int Id { get; set; }

        [Column("Name")]
        public string Name { get; set; } = "";

        [Column("Price")]
        public decimal Price { get; set; }
    }

    [Theory]
    [InlineData(BulkCopyType.RowByRow)]
    [InlineData(BulkCopyType.MultipleRows)]
    [InlineData(BulkCopyType.ProviderSpecific)]
    public void Bulk_copy_writes_the_rows(BulkCopyType type)
    {
        using var db = H2SharpDatabase.Open($"{nameof(Bulk_copy_writes_the_rows)}_{type}");

        db.CreateTable<BulkRow>();

        BulkRow[] rows =
        [
            new() { Id = 1, Name = "a", Price = 1.5m },
            new() { Id = 2, Name = "b", Price = 2.5m },
        ];

        db.BulkCopy(new BulkCopyOptions { BulkCopyType = type }, rows);

        var read = db.GetTable<BulkRow>().OrderBy(row => row.Id).ToArray();

        Assert.Equal(rows.Length, read.Length);
        Assert.Equal(rows[0].Name, read[0].Name);
        Assert.Equal(rows[0].Price, read[0].Price);
        Assert.Equal(rows[1].Name, read[1].Name);
        Assert.Equal(rows[1].Price, read[1].Price);
    }

    [Fact]
    public void A_row_is_inserted_or_updated()
    {
        using var db = H2SharpDatabase.Open(nameof(A_row_is_inserted_or_updated));

        db.CreateTable<BulkRow>();

        var table = db.GetTable<BulkRow>();

        table.InsertOrUpdate(
            () => new BulkRow { Id = 1, Name = "a", Price = 1.5m },
            _ => new BulkRow { Name = "a", Price = 1.5m });
        table.InsertOrUpdate(
            () => new BulkRow { Id = 1, Name = "b", Price = 2.5m },
            _ => new BulkRow { Name = "b", Price = 2.5m });

        var row = table.Single();

        Assert.Equal("b", row.Name);
        Assert.Equal(2.5m, row.Price);
    }
}
