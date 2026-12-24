using Atlas;
using Atlas.Projections.Tests.EFCore.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace Atlas.Projections.Tests.EFCore;

public class ProjectionEdgeEFCoreTests
{
    private const int UndefinedValue = 99;

    [Fact]
    public void ProjectTo_MapFromSelectIntoList_TranslatesAndProjects()
    {
        using var ctx = BlogContext.CreateInMemory();
        ctx.Seed();
        var cfg = new MapperConfiguration(c => c.CreateMap<Blog, CvBodiesDto>(MemberList.None)
            .ForMember(d => d.Bodies, o => o.MapFrom(s => s.Posts.OrderBy(p => p.Id).Select(p => p.Body))));

        var result = ctx.Blogs.ProjectTo<CvBodiesDto>(cfg).Single();

        Assert.Equal(new[] { "p1", "p2" }, result.Bodies);
    }

    [Fact]
    public void ProjectTo_EnumMapUndefinedSourceValue_TranslatesAndPassesRawValueThrough()
    {
        using var ctx = ConversionContext.CreateSeeded();
        ctx.Items.Add(new CvItem { Id = 4, Name = "x", Kind = (CvKind)UndefinedValue });
        ctx.SaveChanges();
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<CvKind, CvDtoKind>();
            c.CreateMap<CvItem, CvKindDto>();
        });
        var query = ctx.Items.OrderBy(i => i.Id).ProjectTo<CvKindDto>(cfg);

        var kinds = query.ToList().Select(d => d.Kind).ToList();

        Assert.Equal((CvDtoKind)UndefinedValue, kinds[3]);
        Assert.Equal(CvDtoKind.Active, kinds[1]);
        Assert.Contains("CASE", query.ToQueryString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ProjectTo_EnumMapUndefinedSourceValueWithFallback_TranslatesAndProjectsFallback()
    {
        using var ctx = ConversionContext.CreateSeeded();
        ctx.Items.Add(new CvItem { Id = 4, Name = "x", Kind = (CvKind)UndefinedValue });
        ctx.SaveChanges();
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<CvKind, CvDtoKind>().WithFallback(CvDtoKind.Unknown);
            c.CreateMap<CvItem, CvKindDto>();
        });

        var kinds = ctx.Items.OrderBy(i => i.Id).ProjectTo<CvKindDto>(cfg).ToList().Select(d => d.Kind).ToList();

        Assert.Equal(CvDtoKind.Unknown, kinds[3]);
    }

    [Fact]
    public void ProjectTo_NavigationCollectionOfMappedEnums_TranslatesAndProjectsEachElement()
    {
        using var ctx = ConversionContext.CreateSeeded();
        ctx.Owners.Add(new CvOwner
        {
            Id = 1,
            Rows =
            {
                new CvKindRow { Id = 1, Kind = CvKind.Live },
                new CvKindRow { Id = 2, Kind = CvKind.Retired },
            },
        });
        ctx.SaveChanges();
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<CvKind, CvDtoKind>();
            c.CreateMap<CvOwner, CvOwnerDto>(MemberList.None)
                .ForMember(d => d.Kinds, o => o.MapFrom(s => s.Rows.OrderBy(r => r.Id).Select(r => r.Kind)));
        });

        var result = ctx.Owners.ProjectTo<CvOwnerDto>(cfg).Single();

        Assert.Equal(new[] { CvDtoKind.Active, CvDtoKind.Archived }, result.Kinds);
    }

    [Fact]
    public void ProjectTo_NavigationCollectionIntoHashSet_ProjectsDistinctElements()
    {
        using var ctx = BlogContext.CreateInMemory();
        ctx.Seed();
        var cfg = new MapperConfiguration(c => c.CreateMap<Blog, CvBodySetDto>(MemberList.None)
            .ForMember(d => d.Bodies, o => o.MapFrom(s => s.Posts.Select(p => p.Body))));

        var result = ctx.Blogs.ProjectTo<CvBodySetDto>(cfg).Single();

        Assert.Equal(new[] { "p1", "p2" }, result.Bodies.OrderBy(b => b));
    }

    [Fact]
    public void ProjectTo_NavigationCollectionIntoISet_ProjectsDistinctElements()
    {
        using var ctx = BlogContext.CreateInMemory();
        ctx.Seed();
        var cfg = new MapperConfiguration(c => c.CreateMap<Blog, CvBodyISetDto>(MemberList.None)
            .ForMember(d => d.Bodies, o => o.MapFrom(s => s.Posts.Select(p => p.Body))));

        var result = ctx.Blogs.ProjectTo<CvBodyISetDto>(cfg).Single();

        Assert.Equal(new[] { "p1", "p2" }, result.Bodies.OrderBy(b => b));
    }
}
