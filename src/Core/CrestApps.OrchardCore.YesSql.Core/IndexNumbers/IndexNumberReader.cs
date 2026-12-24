using System.Data;
using System.Globalization;
using System.Runtime.CompilerServices;
using Dapper;
using YesSql;

namespace CrestApps.OrchardCore.YesSql.Core.IndexNumbers;

/// <summary>
/// Reads the <see cref="decimal"/>, <see cref="double"/> and <see cref="float"/> values of index rows whatever number type
/// the database hands each of them out as.
/// </summary>
/// <remarks>
/// SQLite has no decimal type: one column keeps 995.00 as an integer and 224.68 as a floating-point number. Dapper decides
/// how to read a column from the first row only, so a query over both threw on the first row of the other kind.
/// A floating-point number read as a decimal is the number that was saved, through <see cref="DecimalConversion"/>: Dapper's
/// own cast makes 224.68000000000000682 of 224.68 since .NET 11.
/// Dapper keeps these readers for the whole process, so every query in it uses them. A value that has the right type already,
/// as the decimal columns of the other databases have, is returned as it is, and Dapper never asks them to write a
/// parameter, because it knows how to write these types.
/// </remarks>
internal static class IndexNumberReader
{
    static IndexNumberReader()
    {
        // YesSql removes every reader when its store class is first used, so that has to be behind us.
        RuntimeHelpers.RunClassConstructor(typeof(Store).TypeHandle);

        Add(DecimalConversion.FromObject);
        Add(value => Convert.ToDouble(value, CultureInfo.InvariantCulture));
        Add(value => Convert.ToSingle(value, CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Adds the readers. Only the first call in the process does something.
    /// </summary>
    public static void Register()
    {
        // The static constructor does the work.
    }

    private static void Add<T>(Func<object, T> convert)
        where T : struct
    {
        // A reader the site added itself stays.
        if (!SqlMapper.HasTypeHandler(typeof(T)))
        {
            SqlMapper.AddTypeHandler(new Reader<T>(convert));
        }
    }

    private sealed class Reader<T> : SqlMapper.TypeHandler<T>
        where T : struct
    {
        private readonly Func<object, T> _convert;

        public Reader(Func<object, T> convert)
        {
            _convert = convert;
        }

        public override T Parse(object value)
            => value is T number ? number : _convert(value);

        public override void SetValue(IDbDataParameter parameter, T value)
            => parameter.Value = value;
    }
}
