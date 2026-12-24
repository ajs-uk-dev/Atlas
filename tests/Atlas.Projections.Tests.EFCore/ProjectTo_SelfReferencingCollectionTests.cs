using Atlas;
using Atlas.Projections;
using Atlas.Projections.Tests.EFCore.Fixtures;

namespace Atlas.Projections.Tests.EFCore;

public class ProjectTo_SelfReferencingCollectionTests
{
    private const int TwoLevels = 2;

    private static MapperConfiguration CategoryMapping() => new(c => c.CreateMap<Category, CategoryDto>());

    private static CategoryDto ProjectRoot(CategoryContext ctx, MapperConfiguration cfg, int? maxDepth = null)
    {
        var roots = ctx.Categories.Where(c => c.ParentId == null);
        var projected = maxDepth is { } depth ? roots.ProjectTo<CategoryDto>(cfg, depth) : roots.ProjectTo<CategoryDto>(cfg);
        return projected.Single();
    }

    [Fact]
    public void EFCore_SelfReferencingCollection_LoadsTheDefaultThreeLevelsAndCutsTheFourth()
    {
        using var ctx = CategoryContext.CreateInMemory();
        ctx.SeedChain("root", "child", "grandchild", "great-grandchild");

        var root = ProjectRoot(ctx, CategoryMapping());

        var grandchild = root.Children.Single().Children.Single();
        Assert.Equal("grandchild", grandchild.Name);
        Assert.Null(grandchild.Children);
    }

    [Fact]
    public void EFCore_SelfReferencingCollection_AtTwoLevels_CutsTheThird()
    {
        using var ctx = CategoryContext.CreateInMemory();
        ctx.SeedChain("root", "child", "grandchild");

        var root = ProjectRoot(ctx, CategoryMapping(), TwoLevels);

        var child = root.Children.Single();
        Assert.Equal("child", child.Name);
        Assert.Null(child.Children);
    }
}
