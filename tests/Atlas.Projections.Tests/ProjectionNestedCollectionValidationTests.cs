using System.Collections.ObjectModel;
using Atlas;

namespace Atlas.Projections.Tests;

public class ProjectionNestedCollectionValidationTests
{
    private const int TwoLevels = 2;

    public class Outer<T> { public List<Middle<T>> Items { get; set; } = []; }
    public class Middle<T> { public List<T> Items { get; set; } = []; }

    public class Leaf { public int Id { get; set; } }
    public class LeafWithUnmappedMember { public int Id { get; set; } public int Missing { get; set; } }

    public class Numbers { public List<int> Values { get; set; } = []; }
    public class NumbersInUnsupportedCollection { public Collection<long> Values { get; set; } = []; }

    private static MapperConfiguration Configure<TLeaf, TLeafDto>() => new(c =>
    {
        c.CreateMap<Outer<TLeaf>, Outer<TLeafDto>>();
        c.CreateMap<Middle<TLeaf>, Middle<TLeafDto>>();
        c.CreateMap<TLeaf, TLeafDto>();
    });

    private static IQueryable<Outer<TLeaf>> NoRows<TLeaf>() => Array.Empty<Outer<TLeaf>>().AsQueryable();

    [Fact]
    public void ProjectTo_UnmappedMemberTwoListsDown_IsReportedAtTheDefaultDepth()
    {
        var cfg = Configure<Leaf, LeafWithUnmappedMember>();

        var ex = Assert.Throws<AtlasProjectionException>(
            () => NoRows<Leaf>().ProjectTo<Outer<LeafWithUnmappedMember>>(cfg));

        Assert.Contains(ex.Diagnostics, d => d.Member == nameof(LeafWithUnmappedMember.Missing));
    }

    [Fact]
    public void ProjectTo_UnsupportedCollectionTwoListsDown_IsReportedAtTheDefaultDepth()
    {
        var cfg = Configure<Numbers, NumbersInUnsupportedCollection>();

        var ex = Assert.Throws<AtlasProjectionException>(
            () => NoRows<Numbers>().ProjectTo<Outer<NumbersInUnsupportedCollection>>(cfg));

        Assert.Contains(ex.Diagnostics, d => d.Member == nameof(NumbersInUnsupportedCollection.Values));
    }

    [Fact]
    public void ProjectTo_UnsupportedCollectionBelowTheValidatedDepth_StillFailsWithAProjectionException()
    {
        var cfg = Configure<Numbers, NumbersInUnsupportedCollection>();

        var ex = Assert.Throws<AtlasProjectionException>(
            () => NoRows<Numbers>().ProjectTo<Outer<NumbersInUnsupportedCollection>>(cfg, maxDepth: TwoLevels));

        Assert.Contains(ex.Diagnostics, d => d.Reason.Contains(typeof(Collection<long>).ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public void ProjectTo_ValidMapsTwoListsDown_Project()
    {
        var cfg = Configure<Leaf, Leaf>();
        var rows = new[] { new Outer<Leaf> { Items = [new Middle<Leaf> { Items = [new Leaf { Id = 7 }] }] } }.AsQueryable();

        var projected = rows.ProjectTo<Outer<Leaf>>(cfg).Single();

        Assert.Equal(7, projected.Items.Single().Items.Single().Id);
    }
}
