/*
 * Copyright 2026 H2Sharp contributors.
 * Licensed under the MIT License (see LICENSE).
 */
using System.IO;

using H2Sharp.Data;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider.H2Sharp;

using Xunit;

namespace H2Sharp.Linq2Db.Tests.DataProvider;

/// <summary>
///     The provider over an owning <see cref="H2DataSource"/>.
/// </summary>
public class H2SharpDataSourceTests
{
    [Fact]
    public void A_connection_string_uses_the_one_data_source_of_its_database()
    {
        const string name = nameof(A_connection_string_uses_the_one_data_source_of_its_database);
        var connectionString = $"Data Source={name};Storage=Memory";

        using (var db = H2SharpTools.CreateDataConnection(connectionString))
        {
            db.Execute("CREATE TABLE \"Rows\" (\"Id\" integer NOT NULL)");
            db.Execute("INSERT INTO \"Rows\" VALUES (1)");
        }

        Assert.Same(
            H2SharpDataSources.GetOrCreate(connectionString),
            H2SharpDataSources.GetOrCreate(connectionString));
        Assert.Same(
            H2SharpDataSources.GetOrCreate(connectionString),
            H2SharpDataSources.Find(connectionString));

        using (var db = H2SharpTools.CreateDataConnection(connectionString))
        {
            Assert.Equal(1, db.Execute<int>("SELECT COUNT(*) FROM \"Rows\""));
        }
    }

    [Fact]
    public void An_in_memory_database_lives_as_long_as_the_data_source()
    {
        const string name = nameof(An_in_memory_database_lives_as_long_as_the_data_source);

        using var source = new H2DataSourceBuilder($"Data Source={name};Storage=Memory").Build();

        using (var db = H2SharpTools.CreateDataConnection(source))
        {
            db.Execute("CREATE TABLE \"Rows\" (\"Id\" integer NOT NULL)");
            db.Execute("INSERT INTO \"Rows\" VALUES (1)");
        }

        using (var db = H2SharpTools.CreateDataConnection(source))
        {
            Assert.Equal(1, db.Execute<int>("SELECT COUNT(*) FROM \"Rows\""));
        }
    }

    [Fact]
    public void The_extensions_of_the_data_source_apply_to_every_connection()
    {
        const string name = nameof(The_extensions_of_the_data_source_apply_to_every_connection);

        using var source = new H2DataSourceBuilder($"Data Source={name};Storage=Memory")
            .ConfigureExtensions(extensions => extensions.RegisterUdf<int, int>(
                "DOUBLE_IT", value => value * 2, deterministic: true))
            .Build();

        using (var db = H2SharpTools.CreateDataConnection(source))
        {
            Assert.Equal(42, db.Execute<int>("SELECT DOUBLE_IT(21)"));
        }

        using (var db = H2SharpTools.CreateDataConnection(source))
        {
            Assert.Equal(42, db.Execute<int>("SELECT DOUBLE_IT(21)"));
        }
    }

    [Fact]
    public void A_data_context_gets_a_new_connection_from_the_data_source()
    {
        const string name = nameof(A_data_context_gets_a_new_connection_from_the_data_source);

        using var source = new H2DataSourceBuilder($"Data Source={name};Storage=Memory").Build();
        using var context = new DataContext(new DataOptions()
            .UseConnectionFactory(H2SharpTools.GetDataProvider(), _ => source.OpenConnection()));

        context.Execute("CREATE TABLE \"Rows\" (\"Id\" integer NOT NULL)");
        context.Execute("INSERT INTO \"Rows\" VALUES (1)");

        Assert.Equal(1, context.Execute<int>("SELECT COUNT(*) FROM \"Rows\""));
    }

    [Fact]
    public void A_data_context_with_a_string_uses_the_registered_data_source()
    {
        const string name = nameof(A_data_context_with_a_string_uses_the_registered_data_source);
        var connectionString = $"Data Source={name};Storage=Memory";

        using var context = new DataContext(new DataOptions()
            .UseConnectionString(H2SharpTools.GetDataProvider(), connectionString));

        context.Execute("CREATE TABLE \"Rows\" (\"Id\" integer NOT NULL)");
        context.Execute("INSERT INTO \"Rows\" VALUES (1)");

        Assert.Equal(1, context.Execute<int>("SELECT COUNT(*) FROM \"Rows\""));
    }

    [Fact]
    public void A_file_database_survives_the_data_source()
    {
        string path = Path.Combine(
            Path.GetTempPath(), "h2sharp_linq2db_" + Guid.NewGuid().ToString("N"));

        try
        {
            using (var source = new H2DataSourceBuilder($"Data Source={path};Storage=File").Build())
            using (var db = H2SharpTools.CreateDataConnection(source))
            {
                db.Execute("CREATE TABLE \"Rows\" (\"Id\" integer NOT NULL)");
                db.Execute("INSERT INTO \"Rows\" VALUES (1)");
            }

            using (var source = new H2DataSourceBuilder($"Data Source={path};Storage=File").Build())
            using (var db = H2SharpTools.CreateDataConnection(source))
            {
                Assert.Equal(1, db.Execute<int>("SELECT COUNT(*) FROM \"Rows\""));
            }
        }
        finally
        {
            foreach (string file in Directory.GetFiles(
                Path.GetTempPath(), Path.GetFileName(path) + "*"))
            {
                File.Delete(file);
            }
        }
    }
}
