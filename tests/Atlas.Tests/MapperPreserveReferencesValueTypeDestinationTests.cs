namespace Atlas.Tests;

public class MapperPreserveReferencesValueTypeDestinationTests
{
    public class Source { public int Id { get; set; } public string Name { get; set; } = ""; }
    public struct PlainStruct { public int Id { get; set; } public string? Name { get; set; } }
    public struct CtorStruct
    {
        public CtorStruct(int id) { Id = id; Name = null; }
        public int Id { get; }
        public string? Name { get; set; }
    }

    public class Owner { public Source? First { get; set; } public Source? Second { get; set; } }
    public class OwnerDto { public PlainStruct First { get; set; } public PlainStruct Second { get; set; } }

    private static IMapper Create(Action<MapperConfigurationExpression> configure) =>
        new MapperConfiguration(configure).CreateMapper();

    private static Source Shared() => new() { Id = 5, Name = "five" };

    [Fact]
    public void List_ToArrayOfStructs_RepeatedInstanceIsPopulatedBothTimes()
    {
        var mapper = Create(c => c.CreateMap<Source, PlainStruct>().PreserveReferences());
        var source = Shared();

        var result = mapper.Map<List<Source>, PlainStruct[]>([source, source]);

        Assert.All(result, s => { Assert.Equal(5, s.Id); Assert.Equal("five", s.Name); });
    }

    [Fact]
    public void List_ToListOfStructs_RepeatedInstanceIsPopulatedBothTimes()
    {
        var mapper = Create(c => c.CreateMap<Source, PlainStruct>().PreserveReferences());
        var source = Shared();

        var result = mapper.Map<List<Source>, List<PlainStruct>>([source, source]);

        Assert.All(result, s => { Assert.Equal(5, s.Id); Assert.Equal("five", s.Name); });
    }

    [Fact]
    public void Dictionary_ToStructValues_RepeatedInstanceIsPopulatedBothTimes()
    {
        var mapper = Create(c =>
        {
            c.CreateMap<Source, PlainStruct>().PreserveReferences();
            c.CreateMap<Dictionary<string, Source>, Dictionary<string, PlainStruct>>();
        });
        var source = Shared();

        var result = mapper.Map<Dictionary<string, Source>, Dictionary<string, PlainStruct>>(
            new() { ["a"] = source, ["b"] = source });

        Assert.All(result.Values, s => { Assert.Equal(5, s.Id); Assert.Equal("five", s.Name); });
    }

    [Fact]
    public void StructWithConstructorParameters_RepeatedInstanceKeepsNonConstructorMembers()
    {
        var mapper = Create(c => c.CreateMap<Source, CtorStruct>().PreserveReferences());
        var source = Shared();

        var result = mapper.Map<List<Source>, CtorStruct[]>([source, source]);

        Assert.All(result, s => { Assert.Equal(5, s.Id); Assert.Equal("five", s.Name); });
    }

    [Fact]
    public void StructMembersInsideAFlaggedClassMap_AreBothPopulated()
    {
        var mapper = Create(c =>
        {
            c.CreateMap<Source, PlainStruct>();
            c.CreateMap<Owner, OwnerDto>().PreserveReferences();
        });
        var source = Shared();

        var result = mapper.Map<Owner, OwnerDto>(new Owner { First = source, Second = source });

        Assert.Equal("five", result.First.Name);
        Assert.Equal("five", result.Second.Name);
    }

    [Fact]
    public void ReferenceTypeDestinations_StillShareOneInstance()
    {
        var mapper = Create(c => c.CreateMap<Source, SourceDto>().PreserveReferences());
        var source = Shared();

        var result = mapper.Map<List<Source>, List<SourceDto>>([source, source]);

        Assert.Same(result[0], result[1]);
    }

    public class SourceDto { public int Id { get; set; } public string Name { get; set; } = ""; }
}
