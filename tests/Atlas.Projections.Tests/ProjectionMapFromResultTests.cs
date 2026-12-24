using Atlas;

namespace Atlas.Projections.Tests;

public class ProjectionMapFromResultTests
{
    private static List<T> Project<T>(MapperConfiguration cfg, params PmrSrc[] items) =>
        items.AsQueryable().ProjectTo<T>(cfg).ToList();

    private static MapperConfiguration ScalarConfig() =>
        new(c => c.CreateMap<PmrSrc, PmrScalarDto>(MemberList.None)
            .ForMember(d => d.Wide, o => o.MapFrom(s => s.Count))
            .ForMember(d => d.Plain, o => o.MapFrom(s => s.Maybe))
            .ForMember(d => d.Label, o => o.MapFrom(s => s.Name + "!")));

    private static PmrSrc Sample() => new()
    {
        Count = 4,
        Maybe = null,
        Name = "n",
        Items = { new PmrItem { Name = "a", Number = 1 }, new PmrItem { Name = "b", Number = 2 } },
        Location = new PmrPlace { City = "Oslo" },
    };

    [Fact]
    public void ProjectTo_MapFromSelectIntoList_WithSameElementType_Projects()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<PmrSrc, PmrNamesDto>(MemberList.None)
            .ForMember(d => d.Names, o => o.MapFrom(s => s.Items.Select(i => i.Name))));

        cfg.AssertConfigurationIsValid();
        var result = Project<PmrNamesDto>(cfg, Sample());

        Assert.Equal(new[] { "a", "b" }, result[0].Names);
    }

    [Fact]
    public void ProjectTo_MapFromSelectIntoArray_WithSameElementType_Projects()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<PmrSrc, PmrArrayDto>(MemberList.None)
            .ForMember(d => d.Names, o => o.MapFrom(s => s.Items.Select(i => i.Name))));

        var result = Project<PmrArrayDto>(cfg, Sample());

        Assert.Equal(new[] { "a", "b" }, result[0].Names);
    }

    [Fact]
    public void ProjectTo_MapFromSelectIntoListWithWidenedElements_Projects()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<PmrSrc, PmrWideDto>(MemberList.None)
            .ForMember(d => d.Numbers, o => o.MapFrom(s => s.Items.Select(i => i.Number))));

        var result = Project<PmrWideDto>(cfg, Sample());

        Assert.Equal(new long[] { 1, 2 }, result[0].Numbers);
    }

    [Fact]
    public void ProjectTo_MapFromIntIntoLong_Projects()
    {
        var cfg = ScalarConfig();

        Assert.Equal(4L, Project<PmrScalarDto>(cfg, Sample())[0].Wide);
    }

    [Fact]
    public void ProjectTo_MapFromNullableIntoInt_Projects()
    {
        var cfg = ScalarConfig();

        Assert.Equal(0, Project<PmrScalarDto>(cfg, Sample())[0].Plain);
    }

    [Fact]
    public void ProjectTo_MapFromStringIntoString_Projects()
    {
        var cfg = ScalarConfig();

        Assert.Equal("n!", Project<PmrScalarDto>(cfg, Sample())[0].Label);
    }

    [Fact]
    public void ProjectTo_MapFromNestedObjectOfDestinationMemberType_Projects()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<PmrSrc, PmrPlaceDto>(MemberList.None)
            .ForMember(d => d.Where, o => o.MapFrom(s => s.Location)));

        Assert.Equal("Oslo", Project<PmrPlaceDto>(cfg, Sample())[0].Where.City);
    }

    [Fact]
    public void ProjectTo_MapFromListOfSameType_Projects()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<PmrSrc, PmrSameListDto>(MemberList.None)
            .ForMember(d => d.Items, o => o.MapFrom(s => s.Items)));

        Assert.Equal(2, Project<PmrSameListDto>(cfg, Sample())[0].Items.Count);
    }

    [Fact]
    public void ProjectTo_MapFromSelectOfNestedConvertUsingMap_IsStillRejected()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<PmrItem, PmrItemDto>().ConvertUsing(i => new PmrItemDto { Name = "converted" });
            c.CreateMap<PmrSrc, PmrItemsDto>(MemberList.None)
                .ForMember(d => d.Items, o => o.MapFrom(s => s.Items.Select(i => i)));
        });

        var ex = Assert.Throws<AtlasProjectionException>(
            () => Array.Empty<PmrSrc>().AsQueryable().ProjectTo<PmrItemsDto>(cfg));

        Assert.Contains(ex.Diagnostics, d => d.Reason.Contains("ConvertUsing"));
    }
}

public class PmrItem { public string Name { get; set; } = ""; public int Number { get; set; } }
public class PmrItemDto { public string Name { get; set; } = ""; }
public class PmrPlace { public string City { get; set; } = ""; }
public class PmrSrc
{
    public int Count { get; set; }
    public int? Maybe { get; set; }
    public string Name { get; set; } = "";
    public List<PmrItem> Items { get; set; } = new();
    public PmrPlace Location { get; set; } = new();
}
public class PmrNamesDto { public List<string> Names { get; set; } = new(); }
public class PmrArrayDto { public string[] Names { get; set; } = Array.Empty<string>(); }
public class PmrWideDto { public List<long> Numbers { get; set; } = new(); }
public class PmrScalarDto { public long Wide { get; set; } public int Plain { get; set; } public string Label { get; set; } = ""; }
public class PmrPlaceDto { public PmrPlace Where { get; set; } = new(); }
public class PmrSameListDto { public List<PmrItem> Items { get; set; } = new(); }
public class PmrItemsDto { public List<PmrItemDto> Items { get; set; } = new(); }
