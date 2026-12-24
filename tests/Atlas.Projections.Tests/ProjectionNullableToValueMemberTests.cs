using Atlas;

namespace Atlas.Projections.Tests;

public class ProjectionNullableToValueMemberTests
{
    private static MapperConfiguration Config() =>
        new(c => c.CreateMap<PnvSrc, PnvDto>(MemberList.None)
            .ForMember(d => d.Age, o => o.MapFrom(s => s.Age))
            .ForMember(d => d.Total, o => o.MapFrom(s => s.Age)));

    private static IQueryable<PnvSrc> Source() =>
        new[] { new PnvSrc { Age = 5 }, new PnvSrc { Age = null } }.AsQueryable();

    [Fact]
    public void ProjectTo_ExplicitMapFromNullableIntoInt_NullGivesDefault()
    {
        var result = Source().ProjectTo<PnvDto>(Config()).ToList();

        Assert.Equal(new[] { 5, 0 }, result.Select(r => r.Age));
    }

    [Fact]
    public void ProjectTo_ExplicitMapFromNullableIntoWiderValueType_NullGivesDefault()
    {
        var result = Source().ProjectTo<PnvDto>(Config()).ToList();

        Assert.Equal(new[] { 5L, 0L }, result.Select(r => r.Total));
    }

    [Fact]
    public void ProjectTo_NullableIntoValueMember_PassesValidation()
    {
        var ex = Record.Exception(() => Source().ProjectTo<PnvDto>(Config()));

        Assert.Null(ex);
    }
}

public class PnvSrc { public int? Age { get; set; } }
public class PnvDto { public int Age { get; set; } public long Total { get; set; } }
