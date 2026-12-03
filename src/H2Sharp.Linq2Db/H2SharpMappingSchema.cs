/*
 * Copyright 2026 H2Sharp contributors.
 * Licensed under the MIT License (see LICENSE).
 */
using System.Data;

using LinqToDB;
using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

namespace LinqToDB.DataProvider.H2Sharp;

/// <summary>
///     The H2 data types, as linq2db sees them.
/// </summary>
/// <remarks>
///     The names are the ones the frozen H2 documentation in the engine's repository lists: a type
///     the documentation does not have is not a type the provider invents.
/// </remarks>
public class H2SharpMappingSchema : MappingSchema
{
    /// <summary>
    ///     Creates the mapping schema.
    /// </summary>
    public H2SharpMappingSchema()
        // The ordinary mappings, not an empty schema under a configuration name: linq2db decides
        // from them that a member is a column, and an entity whose members are not columns has
        // nothing to insert.
        : base((string?)null)
    {
        // An array is a column of its own, and linq2db asks the schema for the type of a column
        // before the provider is asked to write it. The name of an array in H2 is the name of the
        // type of its elements and the word ARRAY after it, and the provider writes that name
        // itself -- the schema only has to know that the type is an array at all.
        SetDataType(typeof(int[]), DataType.Int32 | DataType.Array);
        SetDataType(typeof(long[]), DataType.Int64 | DataType.Array);
        SetDataType(typeof(short[]), DataType.Int16 | DataType.Array);
        SetDataType(typeof(byte[]), DataType.Byte | DataType.Array);
        SetDataType(typeof(sbyte[]), DataType.SByte | DataType.Array);
        SetDataType(typeof(bool[]), DataType.Boolean | DataType.Array);
        SetDataType(typeof(decimal[]), DataType.Decimal | DataType.Array);
        SetDataType(typeof(double[]), DataType.Double | DataType.Array);
        SetDataType(typeof(float[]), DataType.Single | DataType.Array);
        SetDataType(typeof(string[]), DataType.VarChar | DataType.Array);
        SetDataType(typeof(char[]), DataType.Char | DataType.Array);
        SetDataType(typeof(Guid[]), DataType.Guid | DataType.Array);
        SetDataType(typeof(DateTime[]), DataType.DateTime | DataType.Array);
        SetDataType(typeof(DateTimeOffset[]), DataType.DateTimeOffset | DataType.Array);
        SetDataType(typeof(TimeSpan[]), DataType.Time | DataType.Array);
        SetDataType(typeof(List<int>), DataType.Int32 | DataType.Array);
        SetDataType(typeof(List<string>), DataType.VarChar | DataType.Array);

        // A byte array is a binary column and not an array of bytes: H2 keeps a sequence of
        // bytes in a VARBINARY column, and the array of small integers is a different thing
        // altogether. The column of a byte array was created as "smallint ARRAY" before.
        SetDataType(typeof(byte[]), DataType.Binary);

        // H2's NUMERIC has scale 0 unless it is declared, so a decimal column written as a
        // bare "numeric" rounded 1.5 to 2. The .NET decimal has 28-29 significant digits;
        // 18 integer digits and 2 fractional digits is the H2-shaped default linq2db uses
        // for a decimal without an explicit precision and scale.
        SetDataType(typeof(decimal), new SqlDataType(DataType.Decimal, typeof(decimal), precision: 18, scale: 2));

        // H2 2.5 has no unsigned integer types. The values still fit: ushort fits in
        // INTEGER, uint in BIGINT, and ulong in NUMERIC(20, 0). Without the mappings the
        // provider wrote them as varchar, because the column type was unknown.
        SetDataType(typeof(ushort), DataType.Int32);
        SetDataType(typeof(uint), DataType.Int64);
        SetDataType(typeof(ulong), new SqlDataType(DataType.Decimal, typeof(ulong), precision: 20, scale: 0));
        SetConvertExpression<ushort, DataParameter>(value => new DataParameter(null, (int)value, DataType.Int32));
        SetConvertExpression<uint, DataParameter>(value => new DataParameter(null, (long)value, DataType.Int64));
        SetConvertExpression<ulong, DataParameter>(value => new DataParameter(null, (decimal)value, DataType.Decimal));

        // The engine hands a TIME value over as a TimeSpan, and the model holds a TimeOnly:
        // without the conversion the row cannot be read back.
        SetConvertExpression<TimeSpan, TimeOnly>(span => TimeOnly.FromTimeSpan(span));

        // The engine hands a JSON document over as UTF-8 bytes (the way the reference maps
        // ValueJson), and the model holds the document as a string.
        SetConvertExpression<byte[], string>(bytes => System.Text.Encoding.UTF8.GetString(bytes));
    }
}
