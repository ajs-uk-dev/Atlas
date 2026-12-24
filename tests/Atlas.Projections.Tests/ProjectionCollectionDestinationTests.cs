using System.Collections.ObjectModel;
using Atlas;

namespace Atlas.Projections.Tests;

public class ProjectionCollectionDestinationTests
{
    private static TDto ProjectInts<TDto>() where TDto : class
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<PcdIntSrc, TDto>());
        var source = new[] { new PcdIntSrc { Values = { 3, 1, 2 } } }.AsQueryable();
        return source.ProjectTo<TDto>(cfg).Single();
    }

    private static TDto ProjectItems<TDto>() where TDto : class
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<PcdItem, PcdItemDto>();
            c.CreateMap<PcdItemSrc, TDto>();
        });
        var source = new[] { new PcdItemSrc { Values = { new PcdItem { Name = "b" }, new PcdItem { Name = "a" } } } }.AsQueryable();
        return source.ProjectTo<TDto>(cfg).Single();
    }

    private static void AssertRejected<TDto>() where TDto : class
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<PcdIntSrc, TDto>());

        var ex = Assert.Throws<AtlasProjectionException>(
            () => Array.Empty<PcdIntSrc>().AsQueryable().ProjectTo<TDto>(cfg));

        var diagnostic = Assert.Single(ex.Diagnostics);
        Assert.Equal("Values", diagnostic.Member);
        Assert.Contains(typeof(List<int>).ToString(), diagnostic.Reason);
        Assert.Contains(typeof(TDto).GetProperty("Values")!.PropertyType.ToString(), diagnostic.Reason);
    }

    [Fact]
    public void Identity_ListArrayAndInterfaces_Project()
    {
        Assert.Equal(new[] { 3, 1, 2 }, ProjectInts<PcdDto<List<int>>>().Values);
        Assert.Equal(new[] { 3, 1, 2 }, ProjectInts<PcdDto<int[]>>().Values);
        Assert.Equal(new[] { 3, 1, 2 }, ProjectInts<PcdDto<IEnumerable<int>>>().Values);
        Assert.Equal(new[] { 3, 1, 2 }, ProjectInts<PcdDto<ICollection<int>>>().Values);
        Assert.Equal(new[] { 3, 1, 2 }, ProjectInts<PcdDto<IReadOnlyList<int>>>().Values);
    }

    [Fact]
    public void Identity_SetShapes_Project()
    {
        Assert.Equal(new[] { 1, 2, 3 }, ProjectInts<PcdDto<HashSet<int>>>().Values.OrderBy(v => v));
        Assert.Equal(new[] { 1, 2, 3 }, ProjectInts<PcdDto<ISet<int>>>().Values.OrderBy(v => v));
        Assert.Equal(new[] { 1, 2, 3 }, ProjectInts<PcdDto<IReadOnlySet<int>>>().Values.OrderBy(v => v));
    }

    [Fact]
    public void Converted_AllSupportedShapes_Project()
    {
        var expected = new long[] { 3, 1, 2 };
        Assert.Equal(expected, ProjectInts<PcdDto<List<long>>>().Values);
        Assert.Equal(expected, ProjectInts<PcdDto<long[]>>().Values);
        Assert.Equal(expected, ProjectInts<PcdDto<IEnumerable<long>>>().Values);
        Assert.Equal(expected, ProjectInts<PcdDto<ICollection<long>>>().Values);
        Assert.Equal(expected, ProjectInts<PcdDto<IReadOnlyList<long>>>().Values);
        Assert.Equal(new long[] { 1, 2, 3 }, ProjectInts<PcdDto<HashSet<long>>>().Values.OrderBy(v => v));
        Assert.Equal(new long[] { 1, 2, 3 }, ProjectInts<PcdDto<ISet<long>>>().Values.OrderBy(v => v));
    }

    [Fact]
    public void Converted_ConstructedCollection_Projects()
    {
        Assert.Equal(new long[] { 3, 1, 2 }, ProjectInts<PcdDto<ObservableCollection<long>>>().Values);
    }

    [Fact]
    public void Mapped_AllSupportedShapes_Project()
    {
        var expected = new[] { "b", "a" };
        Assert.Equal(expected, ProjectItems<PcdDto<List<PcdItemDto>>>().Values.Select(v => v.Name));
        Assert.Equal(expected, ProjectItems<PcdDto<PcdItemDto[]>>().Values.Select(v => v.Name));
        Assert.Equal(expected, ProjectItems<PcdDto<IEnumerable<PcdItemDto>>>().Values.Select(v => v.Name));
        Assert.Equal(expected, ProjectItems<PcdDto<ICollection<PcdItemDto>>>().Values.Select(v => v.Name));
        Assert.Equal(expected, ProjectItems<PcdDto<IReadOnlyList<PcdItemDto>>>().Values.Select(v => v.Name));
        Assert.Equal(new[] { "a", "b" }, ProjectItems<PcdDto<HashSet<PcdItemDto>>>().Values.Select(v => v.Name).OrderBy(n => n));
        Assert.Equal(new[] { "a", "b" }, ProjectItems<PcdDto<ISet<PcdItemDto>>>().Values.Select(v => v.Name).OrderBy(n => n));
    }

    [Fact]
    public void UnsupportedDestination_IsRejectedByValidatorNamingMemberAndTypes()
    {
        AssertRejected<PcdDto<Collection<long>>>();
        AssertRejected<PcdDto<int[,]>>();
    }

    [Fact]
    public void UnsupportedDestinationOfMappedElements_IsRejectedByValidator()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<PcdItem, PcdItemDto>();
            c.CreateMap<PcdItemSrc, PcdDto<Collection<PcdItemDto>>>();
        });

        var ex = Assert.Throws<AtlasProjectionException>(
            () => Array.Empty<PcdItemSrc>().AsQueryable().ProjectTo<PcdDto<Collection<PcdItemDto>>>(cfg));

        Assert.Contains(ex.Diagnostics, d => d.Member == "Values");
    }
}

public class PcdItem { public string Name { get; set; } = ""; }
public class PcdItemDto { public string Name { get; set; } = ""; }
public class PcdIntSrc { public List<int> Values { get; set; } = new(); }
public class PcdItemSrc { public List<PcdItem> Values { get; set; } = new(); }
public class PcdDto<TCollection> { public TCollection Values { get; set; } = default!; }
