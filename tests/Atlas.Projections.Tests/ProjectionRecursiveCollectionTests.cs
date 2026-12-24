using Atlas;

namespace Atlas.Projections.Tests;

public class ProjectionRecursiveCollectionTests
{
    private const int OneLevel = 1;
    private const int TwoLevels = 2;

    public class Tree { public string Name { get; set; } = ""; public List<Tree> Kids { get; set; } = []; }
    public class TreeDto { public string Name { get; set; } = ""; public List<TreeDto> Kids { get; set; } = []; }

    public class Author { public List<Book> Books { get; set; } = []; }
    public class Book { public List<Author> Authors { get; set; } = []; }
    public class AuthorDto { public List<BookDto> Books { get; set; } = []; }
    public class BookDto { public List<AuthorDto> Authors { get; set; } = []; }

    public class Grid { public List<List<Tree>> Rows { get; set; } = []; }
    public class GridDto { public List<List<TreeDto>> Rows { get; set; } = []; }

    public class Shelf { public List<Box> Boxes { get; set; } = []; }
    public class Box { public List<Item> Items { get; set; } = []; }
    public class Item { public string Name { get; set; } = ""; }
    public class ShelfDto { public List<BoxDto> Boxes { get; set; } = []; }
    public class BoxDto { public List<ItemDto> Items { get; set; } = []; }
    public class ItemDto { public string Name { get; set; } = ""; }
    public class ConvertedItemDto { public string Name { get; set; } = ""; }
    public class BoxOfConvertedDto { public List<ConvertedItemDto> Items { get; set; } = []; }
    public class ShelfOfConvertedDto { public List<BoxOfConvertedDto> Boxes { get; set; } = []; }

    public class ArrayTreeDto { public string Name { get; set; } = ""; public ArrayTreeDto[] Kids { get; set; } = []; }
    public class SetTreeDto { public string Name { get; set; } = ""; public ISet<SetTreeDto> Kids { get; set; } = new HashSet<SetTreeDto>(); }
    public class SequenceTreeDto { public string Name { get; set; } = ""; public IEnumerable<SequenceTreeDto> Kids { get; set; } = []; }
    public record TreeRecord(string Name, List<TreeRecord> Kids);

    public enum Colour { Red, Green }
    public enum ColourDto { Red, Green }
    public class Palette { public List<Colour> Colours { get; set; } = []; public List<int> Weights { get; set; } = []; }
    public class PaletteDto { public List<ColourDto> Colours { get; set; } = []; public List<long> Weights { get; set; } = []; }

    private static readonly string[] FourGenerations = ["root", "child", "grandchild", "great-grandchild"];

    private static Tree Chain(params string[] names)
    {
        Tree? child = null;
        foreach (var name in names.Reverse())
        {
            var node = new Tree { Name = name };
            if (child is not null) node.Kids.Add(child);
            child = node;
        }
        return child!;
    }

    private static IQueryable<T> Rows<T>(params T[] rows) => rows.AsQueryable();

    [Fact]
    public void ProjectTo_SelfReferencingCollection_ProjectsTheDefaultThreeLevelsAndCutsTheFourth()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<Tree, TreeDto>());

        var root = Rows(Chain(FourGenerations)).ProjectTo<TreeDto>(cfg).Single();

        var grandchild = root.Kids.Single().Kids.Single();
        Assert.Equal("grandchild", grandchild.Name);
        Assert.Null(grandchild.Kids);
    }

    [Fact]
    public void ProjectTo_SelfReferencingCollection_AtOneLevel_LeavesTheCollectionAtDefault()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<Tree, TreeDto>());

        var root = Rows(Chain("root", "child")).ProjectTo<TreeDto>(cfg, maxDepth: OneLevel).Single();

        Assert.Equal("root", root.Name);
        Assert.Null(root.Kids);
    }

    [Fact]
    public void ProjectTo_TwoTypesReferencingEachOtherThroughCollections_StopsAtMaxDepth()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<Author, AuthorDto>();
            c.CreateMap<Book, BookDto>();
        });
        var author = new Author { Books = [new Book { Authors = [new Author { Books = [new Book()] }] }] };

        var projected = Rows(author).ProjectTo<AuthorDto>(cfg).Single();

        var coAuthor = projected.Books.Single().Authors.Single();
        Assert.Null(coAuthor.Books);
    }

    [Fact]
    public void ProjectTo_CollectionOfCollectionsBeyondMaxDepth_LeavesTheWholeMemberAtDefault()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<Grid, GridDto>();
            c.CreateMap<Tree, TreeDto>();
        });
        var grid = new Grid { Rows = [[Chain("cell")]] };

        var projected = Rows(grid).ProjectTo<GridDto>(cfg, maxDepth: OneLevel).Single();

        Assert.Null(projected.Rows);
    }

    [Fact]
    public void ProjectTo_CollectionsWithinMaxDepth_AreStillProjected()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<Shelf, ShelfDto>();
            c.CreateMap<Box, BoxDto>();
            c.CreateMap<Item, ItemDto>();
        });
        var shelf = new Shelf { Boxes = [new Box { Items = [new Item { Name = "pen" }] }] };

        var projected = Rows(shelf).ProjectTo<ShelfDto>(cfg).Single();

        Assert.Equal("pen", projected.Boxes.Single().Items.Single().Name);
    }

    [Fact]
    public void ProjectTo_ElementPairBeyondMaxDepthThatValidationNeverSaw_IsNotBuilt()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<Shelf, ShelfOfConvertedDto>();
            c.CreateMap<Box, BoxOfConvertedDto>();
            c.CreateMap<Item, ConvertedItemDto>().ConvertUsing(i => new ConvertedItemDto { Name = i.Name });
        });
        var shelf = new Shelf { Boxes = [new Box { Items = [new Item { Name = "pen" }] }] };

        var projected = Rows(shelf).ProjectTo<ShelfOfConvertedDto>(cfg, maxDepth: TwoLevels).Single();

        Assert.Null(projected.Boxes.Single().Items);
    }

    [Fact]
    public void ProjectTo_ConditionOnACollectionBeyondMaxDepth_IsNotEvaluated()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<Tree, TreeDto>()
            .ForMember(d => d.Kids, o =>
            {
                o.MapFrom(s => s.Kids);
                o.Condition((_, kids) => kids.Count > 0);
            }));

        var root = Rows(Chain(FourGenerations)).ProjectTo<TreeDto>(cfg).Single();

        Assert.Null(root.Kids.Single().Kids.Single().Kids);
    }

    [Fact]
    public void ProjectTo_ValueTransformerOnACollectionBeyondMaxDepth_IsNotApplied()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<Tree, TreeDto>()
            .AddTransform<List<TreeDto>>(kids => kids.Take(1).ToList()));

        var root = Rows(Chain(FourGenerations)).ProjectTo<TreeDto>(cfg).Single();

        Assert.Null(root.Kids.Single().Kids.Single().Kids);
    }

    [Fact]
    public void ProjectTo_SelfReferencingArray_IsCutAtMaxDepth()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<Tree, ArrayTreeDto>());

        var root = Rows(Chain(FourGenerations)).ProjectTo<ArrayTreeDto>(cfg).Single();

        Assert.Null(root.Kids.Single().Kids.Single().Kids);
    }

    [Fact]
    public void ProjectTo_SelfReferencingSet_IsCutAtMaxDepth()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<Tree, SetTreeDto>());

        var root = Rows(Chain(FourGenerations)).ProjectTo<SetTreeDto>(cfg).Single();

        Assert.Null(root.Kids.Single().Kids.Single().Kids);
    }

    [Fact]
    public void ProjectTo_SelfReferencingSequence_IsCutAtMaxDepth()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<Tree, SequenceTreeDto>());

        var root = Rows(Chain(FourGenerations)).ProjectTo<SequenceTreeDto>(cfg).Single();

        Assert.Null(root.Kids.Single().Kids.Single().Kids);
    }

    [Fact]
    public void ProjectTo_SelfReferencingConstructorParameter_IsCutAtMaxDepth()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<Tree, TreeRecord>());

        var root = Rows(Chain(FourGenerations)).ProjectTo<TreeRecord>(cfg).Single();

        Assert.Null(root.Kids.Single().Kids.Single().Kids);
    }

    [Fact]
    public void ProjectTo_CollectionsOfEnumsAndScalars_AreNotLimitedByMaxDepth()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<Colour, ColourDto>();
            c.CreateMap<Palette, PaletteDto>();
        });
        var palette = new Palette { Colours = [Colour.Green], Weights = [7] };

        var projected = Rows(palette).ProjectTo<PaletteDto>(cfg, maxDepth: OneLevel).Single();

        Assert.Equal(ColourDto.Green, projected.Colours.Single());
        Assert.Equal(7L, projected.Weights.Single());
    }

    [Fact]
    public void UseAsDataSource_OnASelfReferencingCollection_FiltersAndCutsAtTheDefaultDepth()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<Tree, TreeDto>());

        var root = Rows(Chain(FourGenerations)).UseAsDataSource(cfg).For<TreeDto>()
            .Where(d => d.Name == FourGenerations[0])
            .ToList()
            .Single();

        Assert.Null(root.Kids.Single().Kids.Single().Kids);
    }
}
