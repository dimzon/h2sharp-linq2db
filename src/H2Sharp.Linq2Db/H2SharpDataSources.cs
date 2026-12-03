/*
 * Copyright 2026 H2Sharp contributors.
 * Licensed under the MIT License (see LICENSE).
 */
using System.Collections.Concurrent;
using System.IO;

using H2Sharp.Data;
using H2Sharp.Engine;
using H2Sharp.Store;

namespace LinqToDB.DataProvider.H2Sharp;

/// <summary>
///     The data sources of the provider: one data source per database.
/// </summary>
/// <remarks>
///     <para>
///         An H2 database is owned by an <see cref="H2DataSource" />: the data source creates it,
///         keeps it alive and hands out connections to it. Two connections from two data sources
///         are two databases, even when they carry the same name.
///     </para>
///     <para>
///         A connection string names a database, and this table keeps the one data source that
///         owns it. Every connection the provider creates for that string comes from that data
///         source, so an in-memory database outlives a single connection and a file database has
///         one owner.
///     </para>
/// </remarks>
public static class H2SharpDataSources
{
    private static readonly ConcurrentDictionary<string, H2DataSource> Sources = new(StringComparer.Ordinal);

    /// <summary>
    ///     The data source that owns the database the connection string names.
    /// </summary>
    /// <param name="connectionString">The classic ADO.NET connection string.</param>
    /// <returns>The data source that owns the database.</returns>
    public static H2DataSource GetOrCreate(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        return Sources.GetOrAdd(Key(connectionString), _ => new H2DataSourceBuilder(connectionString).Build());
    }

    /// <summary>
    ///     The data source that owns the database the connection string names, if there is one.
    /// </summary>
    /// <param name="connectionString">The classic ADO.NET connection string.</param>
    /// <returns>The data source, or null.</returns>
    public static H2DataSource? Find(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        return Sources.TryGetValue(Key(connectionString), out var dataSource) ? dataSource : null;
    }

    /// <summary>
    ///     The key the database of the connection string is held under.
    /// </summary>
    private static string Key(string connectionString)
    {
        ConnectionInfo info = new H2ConnectionStringBuilder(connectionString).ToConnectionInfo();

        var name = info.DataSource ?? string.Empty;
        if (info.Storage == StorageKind.File && name.Length > 0)
        {
            // The same file under two spellings is one database, and the path decides which
            // file it is: the engine opens the file relative to the current directory as well.
            name = Path.GetFullPath(name);
        }

        return string.Join('\u001f', info.Storage, name, info.Mode.Name, info.Options.Init ?? string.Empty);
    }
}
