using System.Collections.Generic;
using System.Globalization;
using Atlas.Internal;

namespace Atlas.Tests;

public class DynamicValueConverterParityTests
{
    public enum ParityColor { None = 0, Red = 1, Green = 2 }

    public sealed class ParityConvertible : IConvertible
    {
        public TypeCode GetTypeCode() => TypeCode.Object;
        public bool ToBoolean(IFormatProvider? provider) => true;
        public byte ToByte(IFormatProvider? provider) => 42;
        public char ToChar(IFormatProvider? provider) => '*';
        public DateTime ToDateTime(IFormatProvider? provider) => throw new InvalidCastException();
        public decimal ToDecimal(IFormatProvider? provider) => 42m;
        public double ToDouble(IFormatProvider? provider) => 42d;
        public short ToInt16(IFormatProvider? provider) => 42;
        public int ToInt32(IFormatProvider? provider) => 42;
        public long ToInt64(IFormatProvider? provider) => 42;
        public sbyte ToSByte(IFormatProvider? provider) => 42;
        public float ToSingle(IFormatProvider? provider) => 42f;
        public string ToString(IFormatProvider? provider) => "42";
        public object ToType(Type conversionType, IFormatProvider? provider) => Convert.ChangeType(42, conversionType, provider);
        public ushort ToUInt16(IFormatProvider? provider) => 42;
        public uint ToUInt32(IFormatProvider? provider) => 42;
        public ulong ToUInt64(IFormatProvider? provider) => 42;
    }

    public sealed class ParityUnsupportedConvertible : IConvertible
    {
        public TypeCode GetTypeCode() => TypeCode.Object;
        public bool ToBoolean(IFormatProvider? provider) => throw new NotSupportedException();
        public byte ToByte(IFormatProvider? provider) => throw new NotSupportedException();
        public char ToChar(IFormatProvider? provider) => throw new NotSupportedException();
        public DateTime ToDateTime(IFormatProvider? provider) => throw new NotSupportedException();
        public decimal ToDecimal(IFormatProvider? provider) => throw new NotSupportedException();
        public double ToDouble(IFormatProvider? provider) => throw new NotImplementedException();
        public short ToInt16(IFormatProvider? provider) => throw new NotSupportedException();
        public int ToInt32(IFormatProvider? provider) => throw new NotSupportedException();
        public long ToInt64(IFormatProvider? provider) => throw new NotSupportedException();
        public sbyte ToSByte(IFormatProvider? provider) => throw new NotSupportedException();
        public float ToSingle(IFormatProvider? provider) => throw new NotSupportedException();
        public string ToString(IFormatProvider? provider) => throw new NotSupportedException();
        public object ToType(Type conversionType, IFormatProvider? provider) => throw new NotSupportedException();
        public ushort ToUInt16(IFormatProvider? provider) => throw new NotSupportedException();
        public uint ToUInt32(IFormatProvider? provider) => throw new NotSupportedException();
        public ulong ToUInt64(IFormatProvider? provider) => throw new NotSupportedException();
    }

    public class ParityTarget
    {
        public int Number { get; set; }
        public string? Text { get; set; }
        public List<int>? Numbers { get; set; }
    }

    private static readonly Type[] Targets =
    [
        typeof(bool), typeof(char), typeof(sbyte), typeof(byte), typeof(short), typeof(ushort), typeof(int),
        typeof(uint), typeof(long), typeof(ulong), typeof(float), typeof(double), typeof(decimal), typeof(string),
        typeof(int?), typeof(long?), typeof(bool?),
    ];

    private static readonly object[] Sources =
    [
        true, false, 'A', '\0', (sbyte)-1, (sbyte)5, (byte)200, (short)-300, (ushort)65535, 0, 1, 65, -1, 300, 70000,
        uint.MaxValue, 5L, -5L, long.MaxValue, ulong.MaxValue, 1.5f, 2.5, -2.5, 1e30, double.NaN, double.PositiveInfinity,
        1.5m, 2.5m, -2.5m, decimal.MaxValue, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
        ParityColor.Green, DBNull.Value, new ParityConvertible(),
        "1", "0", "1.5", "-1", "300", "abc", "", " 5 ", "true", "False", "x", "xy", "1e3", "1,000", "NaN",
    ];

    public static IEnumerable<object[]> Combinations()
    {
        foreach (var source in Sources)
            foreach (var target in Targets)
                yield return [source, target];
    }

    [Theory]
    [MemberData(nameof(Combinations))]
    public void TryConvert_MatchesConvertChangeTypeWithInvariantCulture(object source, Type target)
    {
        var underlying = Nullable.GetUnderlyingType(target) ?? target;
        var expectedOk = TryOracle(source, underlying, out var expected);

        var actualOk = DynamicValueConverter.TryConvert(source, target, out var actual);

        Assert.Equal(expectedOk, actualOk);
        if (expectedOk) Assert.Equal(expected, actual);
    }

    private static bool TryOracle(object source, Type target, out object? result)
    {
        try
        {
            result = Convert.ChangeType(source, target, CultureInfo.InvariantCulture);
            return true;
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException or ArgumentException)
        {
            result = null;
            return false;
        }
    }

    [Fact]
    public void DictToPoco_CustomConvertibleToInt_Converts()
    {
        var poco = Map(new Dictionary<string, object> { ["Number"] = new ParityConvertible() });

        Assert.Equal(42, poco.Number);
    }

    [Fact]
    public void DictToPoco_CustomConvertibleToString_Converts()
    {
        var poco = Map(new Dictionary<string, object> { ["Text"] = new ParityConvertible() });

        Assert.Equal("42", poco.Text);
    }

    [Fact]
    public void DictToPoco_CustomConvertibleAsListElement_Converts()
    {
        var poco = Map(new Dictionary<string, object> { ["Numbers"] = new List<object> { new ParityConvertible(), 1 } });

        Assert.Equal(new[] { 42, 1 }, poco.Numbers);
    }

    [Fact]
    public void DictToPoco_DBNullToString_GivesEmptyString()
    {
        var poco = Map(new Dictionary<string, object> { ["Text"] = DBNull.Value });

        Assert.Equal("", poco.Text);
    }

    [Fact]
    public void DictToPoco_DBNullToInt_ThrowsAtlasMappingException()
    {
        var dict = new Dictionary<string, object> { ["Number"] = DBNull.Value };

        Assert.Throws<AtlasMappingException>(() => Map(dict));
    }

    [Fact]
    public void DictToPoco_DecimalToInt_RoundsLikeConvert()
    {
        Assert.Equal(2, Map(new Dictionary<string, object> { ["Number"] = 2.5m }).Number);
        Assert.Equal(4, Map(new Dictionary<string, object> { ["Number"] = 3.5 }).Number);
    }

    [Fact]
    public void DictToPoco_EnumSourceToInt_UsesUnderlyingValue()
    {
        Assert.Equal(2, Map(new Dictionary<string, object> { ["Number"] = ParityColor.Green }).Number);
        Assert.Equal("Green", Map(new Dictionary<string, object> { ["Text"] = ParityColor.Green }).Text);
    }

    [Theory]
    [InlineData(1.5)]
    [InlineData('A')]
    [InlineData(true)]
    public void TryConvert_NonIntegralValueToEnum_IsRejected(object value)
    {
        Assert.False(DynamicValueConverter.TryConvert(value, typeof(ParityColor), out _));
    }

    [Fact]
    public void TryConvert_EnumValueToOtherEnum_IsRejected()
    {
        Assert.False(DynamicValueConverter.TryConvert(DayOfWeek.Monday, typeof(ParityColor), out _));
    }

    [Theory]
    [InlineData(typeof(Guid))]
    [InlineData(typeof(DateTime))]
    [InlineData(typeof(TimeSpan))]
    public void TryConvert_NumberToParsedType_IsRejected(Type target)
    {
        Assert.False(DynamicValueConverter.TryConvert(5, target, out _));
    }

    [Fact]
    public void DictToPoco_ThrowingConvertibleWithRegisteredMap_UsesTheMap()
    {
        var mapper = new MapperConfiguration(c =>
            c.CreateMap<ParityUnsupportedConvertible, int>().ConvertUsing(_ => 42)).CreateMapper();

        var poco = mapper.Map<ParityTarget>(new Dictionary<string, object> { ["Number"] = new ParityUnsupportedConvertible() });

        Assert.Equal(42, poco.Number);
    }

    [Fact]
    public void DictToPoco_ThrowingConvertibleWithoutMap_ThrowsAtlasMappingException()
    {
        var dict = new Dictionary<string, object> { ["Number"] = new ParityUnsupportedConvertible() };

        var ex = Assert.Throws<AtlasMappingException>(() => Map(dict));

        Assert.Contains("'Number'", ex.Message);
        Assert.Contains(nameof(ParityUnsupportedConvertible), ex.Message);
    }

    [Fact]
    public void TryConvert_ThrowingConvertibleToDouble_IsRejected()
    {
        Assert.False(DynamicValueConverter.TryConvert(new ParityUnsupportedConvertible(), typeof(double), out _));
    }

    private static ParityTarget Map(Dictionary<string, object> dict)
        => new MapperConfiguration(_ => { }).CreateMapper().Map<ParityTarget>(dict);
}
