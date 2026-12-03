/*
 * Copyright 2026 H2Sharp contributors.
 * Licensed under the MIT License (see LICENSE).
 */
using System.Xml;
using System.Xml.Linq;

using H2Sharp.Data;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider.H2Sharp;

using Xunit;

namespace H2Sharp.Linq2Db.Tests.DataProvider;

/// <summary>
///     XML as text, with the parsing function registered on the connection.
/// </summary>
public class H2SharpXmlTests
{
    [Fact]
    public void Xml_is_text_and_the_parse_function_is_registered()
    {
        const string name = nameof(Xml_is_text_and_the_parse_function_is_registered);

        using var source = new H2DataSourceBuilder($"Data Source={name};Storage=Memory")
            .ConfigureExtensions(extensions => extensions.RegisterUdf<string?, string?>(
                "XMLPARSE", xml => xml, deterministic: true))
            .Build();
        using var db = H2SharpTools.CreateDataConnection(source);

        Assert.Equal("<xml/>", db.Execute<string>("SELECT XMLPARSE('<xml/>')"));

        var parsed = db.Execute<XDocument>("SELECT XMLPARSE($p)", new DataParameter("p", "<xml/>"));
        Assert.Equal("<xml />", parsed.ToString(SaveOptions.DisableFormatting));

        // H2 2.5 has XML construction functions of its own; they answer text as well.
        Assert.Equal("<a>x</a>", db.Execute<string>("SELECT XMLNODE('a', NULL, 'x')"));

        var document = db.Execute<XDocument>("SELECT XMLNODE('a', NULL, 'x')");
        Assert.Equal("<a>x</a>", document.ToString(SaveOptions.DisableFormatting));

        var xml = db.Execute<XmlDocument>("SELECT XMLNODE('a', NULL, 'x')");
        Assert.Equal("<a>x</a>", xml.InnerXml);
    }
}
