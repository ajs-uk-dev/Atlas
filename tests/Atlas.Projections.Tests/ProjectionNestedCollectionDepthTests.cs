using Atlas;

namespace Atlas.Projections.Tests;

public class ProjectionNestedCollectionDepthTests
{
    private const int OneLevel = 1;
    private const string NoMapRegistered = "(no map registered)";

    public class D { public int Id { get; set; } }
    public class DDto { public int Id { get; set; } }
    public class C { public D D { get; set; } = new(); }
    public class CDto { public DDto D { get; set; } = new(); }
    public class B { public string Name { get; set; } = ""; public C C { get; set; } = new(); }
    public class BDto { public string Name { get; set; } = ""; public CDto C { get; set; } = new(); }
    public class A { public List<List<B>> Bs { get; set; } = []; }
    public class ADto { public List<List<BDto>> Bs { get; set; } = []; }

    public class E { public int Id { get; set; } }
    public class EDto { public int Id { get; set; } public int Missing { get; set; } }
    public class L { public E E { get; set; } = new(); }
    public class LDto { public EDto E { get; set; } = new(); }
    public class W { public L L { get; set; } = new(); }
    public class WDto { public LDto L { get; set; } = new(); }
    public class R { public W W { get; set; } = new(); public List<List<L>> Ls { get; set; } = []; }
    public class RDto { public WDto W { get; set; } = new(); public List<List<LDto>> Ls { get; set; } = []; }

    public class I { public int Id { get; set; } }
    public class IDto { public int Id { get; set; } }
    public class Matrix { public List<List<I>> Rows { get; set; } = []; }
    public class MatrixDto { public List<List<IDto>> Rows { get; set; } = []; }

    public class Cube { public List<List<List<I>>> Layers { get; set; } = []; }
    public class CubeDto { public List<List<List<IDto>>> Layers { get; set; } = []; }

    public class BaseBag : List<int> { }
    public class DerivedBag : BaseBag { }
    public class Sack { public List<DerivedBag> Bags { get; set; } = []; }
    public class SackDto { public List<BaseBag> Bags { get; set; } = []; }

    [Fact]
    public void ProjectTo_MissingMapBelowTheCutInACollectionOfCollections_IsNotReported()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<A, ADto>();
            c.CreateMap<B, BDto>();
            c.CreateMap<C, CDto>();
        });
        var a = new A { Bs = [[new B { Name = "b" }]] };

        var projected = new[] { a }.AsQueryable().ProjectTo<ADto>(cfg).Single();

        var b = projected.Bs.Single().Single();
        Assert.Equal("b", b.Name);
        Assert.Null(b.C);
    }

    [Fact]
    public void ProjectTo_UnmappedMemberBelowTheCutInACollectionOfCollections_IsNotReported()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<R, RDto>();
            c.CreateMap<W, WDto>();
            c.CreateMap<L, LDto>();
            c.CreateMap<E, EDto>();
        });
        var r = new R { Ls = [[new L()]] };

        var projected = new[] { r }.AsQueryable().ProjectTo<RDto>(cfg).Single();

        Assert.Null(projected.W.L.E);
        Assert.Null(projected.Ls.Single().Single().E);
    }

    [Fact]
    public void ProjectTo_UnmappedElementOfACollectionOfCollectionsAtTheDepthLimit_ReportsTheMissingMap()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<Matrix, MatrixDto>());

        var ex = Assert.Throws<AtlasProjectionException>(
            () => Array.Empty<Matrix>().AsQueryable().ProjectTo<MatrixDto>(cfg, maxDepth: OneLevel));

        Assert.Contains(ex.Diagnostics, d => d.Member == NoMapRegistered);
    }

    [Fact]
    public void ProjectTo_UnmappedElementOfAMappedInnerCollection_ReportsTheMissingMap()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<Matrix, MatrixDto>();
            c.CreateMap<List<I>, List<IDto>>();
        });

        var ex = Assert.Throws<AtlasProjectionException>(
            () => Array.Empty<Matrix>().AsQueryable().ProjectTo<MatrixDto>(cfg));

        Assert.Contains(ex.Diagnostics, d =>
            d.Member == NoMapRegistered && d.SourceType == typeof(I) && d.DestinationType == typeof(IDto));
    }

    [Fact]
    public void ProjectTo_MappedAssignableElementCollection_IsBuiltFromTheElementMapWithoutItsItems()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<Sack, SackDto>();
            c.CreateMap<DerivedBag, BaseBag>();
        });
        var sack = new Sack { Bags = [new DerivedBag { 1, 2 }] };

        var projected = new[] { sack }.AsQueryable().ProjectTo<SackDto>(cfg).Single();

        var bag = Assert.IsType<BaseBag>(projected.Bags.Single());
        Assert.Empty(bag);
    }

    [Fact]
    public void ProjectTo_MappedInnerCollectionBeyondMaxDepth_DoesNotRequireAMapForItsItems()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<Matrix, MatrixDto>();
            c.CreateMap<List<I>, List<IDto>>();
        });
        var matrix = new Matrix { Rows = [[new I()]] };

        var projected = new[] { matrix }.AsQueryable().ProjectTo<MatrixDto>(cfg, maxDepth: OneLevel).Single();

        Assert.Null(projected.Rows);
    }

    [Fact]
    public void ProjectTo_UnmappedElementBelowAMappedMiddleCollection_ReportsTheMissingMap()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<Cube, CubeDto>();
            c.CreateMap<List<List<I>>, List<List<IDto>>>();
        });

        var ex = Assert.Throws<AtlasProjectionException>(
            () => Array.Empty<Cube>().AsQueryable().ProjectTo<CubeDto>(cfg));

        Assert.Contains(ex.Diagnostics, d =>
            d.Member == NoMapRegistered && d.SourceType == typeof(I) && d.DestinationType == typeof(IDto));
    }
}
