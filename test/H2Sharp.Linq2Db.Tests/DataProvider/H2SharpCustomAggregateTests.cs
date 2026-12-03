/*
 * Copyright 2026 H2Sharp contributors.
 * Licensed under the MIT License (see LICENSE).
 */
using System.Linq.Expressions;

using H2Sharp.Data;
using H2Sharp.Data.Extensions;
using H2Sharp.Values;

using LinqToDB;
using LinqToDB.DataProvider.H2Sharp;
using LinqToDB.Mapping;

using Xunit;

namespace H2Sharp.Linq2Db.Tests.DataProvider;

public static class H2SharpAggregateExtensions
{
    [Sql.Function("CUSTOM_AVG", ServerSideOnly = true, IsAggregate = true, ArgIndices = new[] { 1 })]
    public static double CustomAvg<TSource>(
        this IEnumerable<TSource> source,
        Expression<Func<TSource, double>> value)
        => throw new ServerSideOnlyException(nameof(CustomAvg));
}

/// <summary>
///     A .NET aggregate registered on the connection, called through linq2db.
/// </summary>
/// <remarks>
///     H2 2.5 makes a SQL aggregate from a Java class. The H2Sharp engine replaces that with
///     the .NET extension API (ADR-001): an <see cref="IH2Aggregate"/> is registered on the
///     connection and the SQL name is called as an ordinary aggregate.
/// </remarks>
public class H2SharpCustomAggregateTests
{
    [Table("AggregateRows")]
    private sealed class AggregateRow
    {
        [Column("Id", IsPrimaryKey = true)]
        public int Id { get; set; }

        [Column("GroupName")]
        public string GroupName { get; set; } = "";

        [Column("Value")]
        public double Value { get; set; }
    }

    private sealed class CustomAverage : AggregateBase
    {
        private double sum;
        private long count;

        public override TypeInfo GetResultType(IReadOnlyList<TypeInfo> inputTypes)
        {
            if (inputTypes.Count != 1)
            {
                throw new ArgumentException("CUSTOM_AVG takes one argument");
            }

            return TypeInfo.TypeDouble;
        }

        public override void Accumulate(object? value)
        {
            if (value is null)
            {
                return;
            }

            sum += Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);
            count++;
        }

        public override object? GetResult()
            => count == 0 ? null : sum / count;
    }

    [Fact]
    public void A_registered_aggregate_is_called_the_same_way_as_the_builtin()
    {
        const string name = nameof(A_registered_aggregate_is_called_the_same_way_as_the_builtin);

        using var source = new H2DataSourceBuilder($"Data Source={name};Storage=Memory")
            .ConfigureExtensions(extensions =>
                extensions.RegisterAggregate("CUSTOM_AVG", () => new CustomAverage()))
            .Build();
        using var db = H2SharpTools.CreateDataConnection(source);

        db.CreateTable<AggregateRow>();
        db.Insert(new AggregateRow { Id = 1, GroupName = "a", Value = 1 });
        db.Insert(new AggregateRow { Id = 2, GroupName = "a", Value = 3 });
        db.Insert(new AggregateRow { Id = 3, GroupName = "b", Value = 10 });

        var rows = db.GetTable<AggregateRow>()
            .GroupBy(row => row.GroupName)
            .Select(group => new
            {
                Group = group.Key,
                Average = group.Average(row => row.Value),
                Custom = group.CustomAvg(row => row.Value),
            })
            .OrderBy(row => row.Group)
            .ToArray();

        Assert.Equal(2, rows.Length);
        Assert.Equal(2, rows[0].Average);
        Assert.Equal(2, rows[0].Custom);
        Assert.Equal(10, rows[1].Average);
        Assert.Equal(10, rows[1].Custom);
    }
}
