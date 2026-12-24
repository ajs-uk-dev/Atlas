namespace Atlas.Tests;

public class EnumToStringConversionTests
{
    public enum Plain { Zero, One, Two }
    public enum Aliased { A = 1, B = 1, C = 2 }
    public enum Negative { Down = -5, Zero = 0, Up = 5 }
    public enum Wide : ulong { Small = 1, Huge = ulong.MaxValue }
    public enum Narrow : byte { Low = 1, High = 255 }

    [Flags]
    public enum Mode { None = 0, Read = 1, Write = 2, ReadWrite = 3, Execute = 4 }

    public class PlainSrc { public Plain Value { get; set; } }
    public class AliasedSrc { public Aliased Value { get; set; } }
    public class NegativeSrc { public Negative Value { get; set; } }
    public class WideSrc { public Wide Value { get; set; } }
    public class NarrowSrc { public Narrow Value { get; set; } }
    public class ModeSrc { public Mode Value { get; set; } }
    public class NullablePlainSrc { public Plain? Value { get; set; } }
    public class StringDst { public string? Value { get; set; } }

    private static string? Convert<TSrc>(TSrc source) where TSrc : class =>
        new MapperConfiguration(c => c.CreateMap<TSrc, StringDst>()).CreateMapper().Map<TSrc, StringDst>(source).Value;

    private static void AssertMatchesEnumGetName<TEnum, TSrc>(Func<TEnum, TSrc> create, IEnumerable<TEnum> values)
        where TEnum : struct, Enum
        where TSrc : class
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<TSrc, StringDst>()).CreateMapper();
        foreach (var value in values)
            Assert.Equal(Enum.GetName(typeof(TEnum), value), mapper.Map<TSrc, StringDst>(create(value)).Value);
    }

    [Fact]
    public void DefinedValues_GiveMemberNames()
    {
        AssertMatchesEnumGetName<Plain, PlainSrc>(v => new PlainSrc { Value = v }, Enum.GetValues<Plain>());
        Assert.Equal("Two", Convert(new PlainSrc { Value = Plain.Two }));
    }

    [Fact]
    public void UndefinedValue_GivesNull()
    {
        Assert.Null(Convert(new PlainSrc { Value = (Plain)99 }));
        Assert.Null(Convert(new PlainSrc { Value = (Plain)(-1) }));
    }

    [Fact]
    public void AliasedMembers_GiveSameNameAsEnumGetName()
    {
        AssertMatchesEnumGetName<Aliased, AliasedSrc>(v => new AliasedSrc { Value = v }, Enum.GetValues<Aliased>());
        Assert.Equal(Enum.GetName(Aliased.B), Convert(new AliasedSrc { Value = Aliased.A }));
    }

    [Fact]
    public void FlagsEnum_NamedCombinationGivesItsName_UnnamedCombinationGivesNull()
    {
        AssertMatchesEnumGetName<Mode, ModeSrc>(v => new ModeSrc { Value = v }, Enum.GetValues<Mode>());
        Assert.Equal("ReadWrite", Convert(new ModeSrc { Value = Mode.Read | Mode.Write }));
        Assert.Null(Convert(new ModeSrc { Value = Mode.Read | Mode.Execute }));
        Assert.Null(Convert(new ModeSrc { Value = (Mode)64 }));
        Assert.Equal("None", Convert(new ModeSrc { Value = Mode.None }));
    }

    [Fact]
    public void NegativeAndNarrowAndWideUnderlyingTypes_MatchEnumGetName()
    {
        AssertMatchesEnumGetName<Negative, NegativeSrc>(v => new NegativeSrc { Value = v }, Enum.GetValues<Negative>().Append((Negative)3));
        AssertMatchesEnumGetName<Narrow, NarrowSrc>(v => new NarrowSrc { Value = v }, Enum.GetValues<Narrow>().Append((Narrow)7));
        AssertMatchesEnumGetName<Wide, WideSrc>(v => new WideSrc { Value = v }, Enum.GetValues<Wide>().Append((Wide)2));
    }

    [Fact]
    public void NullableSource_NullGivesNull_ValueGivesName()
    {
        Assert.Null(Convert(new NullablePlainSrc { Value = null }));
        Assert.Equal("One", Convert(new NullablePlainSrc { Value = Plain.One }));
        Assert.Null(Convert(new NullablePlainSrc { Value = (Plain)42 }));
    }
}
