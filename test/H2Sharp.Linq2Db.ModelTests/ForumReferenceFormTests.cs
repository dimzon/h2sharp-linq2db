/*
 * Copyright 2026 H2Sharp contributors.
 * Licensed under the MIT License (see LICENSE).
 */
using LinqToDB;
using LinqToDB.Data;

using Xunit;

namespace H2Sharp.Linq2Db.ModelTests;

/// <summary>
///     The forms of H2 2.5 that were once unread, now read by the port.
/// </summary>
/// <remarks>
///     <para>
///         Every test here is a form the reference takes: the reference was asked about each of
///         them, and it answered. They were kept in the suite while the port could not read them;
///         now they pass, and they stay as the regression check for the forms.
///     </para>
///     <para>
///         The remaining differences are listed in <c>docs/DIVERGENCES.md</c>.
///     </para>
/// </remarks>
public class ForumReferenceFormTests
{
    [Fact]
    public void The_texts_are_joined_with_the_pipes()
    {
        using var db = ForumDatabase.Filled(nameof(The_texts_are_joined_with_the_pipes));

        string joined = db.Query<string>("SELECT 'a' || 'b'").First();

        Assert.Equal("ab", joined);
    }

    [Fact]
    public void The_moment_of_the_database_is_asked_for()
    {
        using var db = ForumDatabase.Filled(nameof(The_moment_of_the_database_is_asked_for));

        DateTime now = db.Query<DateTime>("SELECT CURRENT_TIMESTAMP").First();

        Assert.True(now > new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Unspecified));
    }

    [Fact]
    public void The_rows_are_asked_for_through_a_table_of_their_own()
    {
        using var db = ForumDatabase.Filled(nameof(The_rows_are_asked_for_through_a_table_of_their_own));

        int count = db.Query<int>(
                """
                SELECT COUNT(*) FROM (
                    SELECT "Id" FROM "Topics"
                ) "T"
                """)
            .First();

        Assert.Equal(7, count);
    }

    [Fact]
    public void The_rows_are_asked_for_with_a_list_of_parameters()
    {
        using var db = ForumDatabase.Filled(nameof(The_rows_are_asked_for_with_a_list_of_parameters));

        // The array is handed over as a DataParameter: linq2db's object-parameter mechanism
        // drops an array property of an anonymous object instead of adding it to the command
        // (tracked in DIVERGENCES), while a DataParameter arrives and the engine reads
        // = ANY($ids).
        List<int> ids = db.Query<int>(
                """
                SELECT "Id" FROM "Topics" WHERE "Id" = ANY($ids)
                """,
                new DataParameter("ids", new[] { 1, 2, 3 }))
            .ToList();

        Assert.Equal([1, 2, 3], ids);
    }
}
