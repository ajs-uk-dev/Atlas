using Atlas;

namespace Atlas.Projections.Tests;

public class UseAsDataSourceMemberConversionTests
{
    private static MapperConfiguration Config() =>
        new(c => c.CreateMap<UmcEnt, UmcDto>());

    private static IQueryable<UmcEnt> Source() =>
        new[]
        {
            new UmcEnt { Id = 1, Qty = 9, Name = "abcd", Stock = 3 },
            new UmcEnt { Id = 2, Qty = 2, Name = "ab", Stock = null },
            new UmcEnt { Id = 3, Qty = 5, Name = "abcdef", Stock = 8 },
        }.AsQueryable();

    [Fact]
    public void Where_WidenedMember_FiltersAgainstDestinationType()
    {
        var count = Source().UseAsDataSource(Config()).For<UmcDto>().Where(d => d.Qty > 5).Count();

        Assert.Equal(1, count);
    }

    [Fact]
    public void Where_WidenedMemberComparedToLongBeyondIntRange_KeepsLongSemantics()
    {
        var count = Source().UseAsDataSource(Config()).For<UmcDto>().Where(d => d.Qty < 10_000_000_000L).Count();

        Assert.Equal(3, count);
    }

    [Fact]
    public void OrderBy_WidenedMember_OrdersByDestinationKey()
    {
        var ids = Source().UseAsDataSource(Config()).For<UmcDto>().OrderBy(d => d.Qty).ToList().Select(d => d.Id);

        Assert.Equal(new[] { 2, 3, 1 }, ids);
    }

    [Fact]
    public void ThenByDescending_WidenedMember_OrdersByDestinationKey()
    {
        var ids = Source().UseAsDataSource(Config()).For<UmcDto>()
            .OrderBy(d => d.Name.Length > 100)
            .ThenByDescending(d => d.Qty)
            .ToList().Select(d => d.Id);

        Assert.Equal(new[] { 1, 3, 2 }, ids);
    }

    [Fact]
    public void Where_NullableSourceToWidenedNullableDestination_FiltersCorrectly()
    {
        var ids = Source().UseAsDataSource(Config()).For<UmcDto>().Where(d => d.Stock > 4).ToList().Select(d => d.Id);

        Assert.Equal(new[] { 3 }, ids);
    }

    [Fact]
    public void Where_MemberOfScalarMember_AppliesOuterMemberUnchanged()
    {
        var ids = Source().UseAsDataSource(Config()).For<UmcDto>().Where(d => d.Name.Length > 3).ToList().Select(d => d.Id);

        Assert.Equal(new[] { 1, 3 }, ids);
    }

    [Fact]
    public void OrderBy_MemberOfScalarMember_OrdersByInnerValue()
    {
        var ids = Source().UseAsDataSource(Config()).For<UmcDto>().OrderByDescending(d => d.Name.Length).ToList().Select(d => d.Id);

        Assert.Equal(new[] { 3, 1, 2 }, ids);
    }

    [Fact]
    public void Where_MemberOfMemberOfMappedNestedMember_AppliesOuterMemberUnchanged()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<UmcOwnerEnt, UmcOwnerDto>();
            c.CreateMap<UmcParentEnt, UmcParentDto>();
        });
        var source = new[]
        {
            new UmcParentEnt { Owner = new UmcOwnerEnt { Title = "long title" } },
            new UmcParentEnt { Owner = new UmcOwnerEnt { Title = "x" } },
        }.AsQueryable();

        var count = source.UseAsDataSource(cfg).For<UmcParentDto>().Where(d => d.Owner.Title.Length > 3).Count();

        Assert.Equal(1, count);
    }

    [Fact]
    public void Where_NullableSourceMapFromIntoNonNullableDestination_NullGivesDefault()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<UmcEnt, UmcFlatDto>(MemberList.None)
            .ForMember(d => d.Stock, o => o.MapFrom(s => s.Stock)));

        var stocks = Source().UseAsDataSource(cfg).For<UmcFlatDto>().Where(d => d.Stock == 0).ToList().Select(d => d.Stock);

        Assert.Equal(new[] { 0 }, stocks);
    }
}

public class UmcEnt
{
    public int Id { get; set; }
    public int Qty { get; set; }
    public string Name { get; set; } = "";
    public int? Stock { get; set; }
}

public class UmcDto
{
    public int Id { get; set; }
    public long Qty { get; set; }
    public string Name { get; set; } = "";
    public long? Stock { get; set; }
}

public class UmcFlatDto { public int Stock { get; set; } }
public class UmcOwnerEnt { public string Title { get; set; } = ""; }
public class UmcOwnerDto { public string Title { get; set; } = ""; }
public class UmcParentEnt { public UmcOwnerEnt Owner { get; set; } = new(); }
public class UmcParentDto { public UmcOwnerDto Owner { get; set; } = new(); }
