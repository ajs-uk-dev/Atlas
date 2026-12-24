using Microsoft.EntityFrameworkCore;

namespace Atlas.Projections.Tests.EFCore.Fixtures;

public class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int? ParentId { get; set; }
    public Category? Parent { get; set; }
    public List<Category> Children { get; set; } = [];
}

public class CategoryDto
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public List<CategoryDto> Children { get; set; } = [];
}

public sealed class CategoryContext : DbContext
{
    private const string InMemoryConnectionString = "Data Source=:memory:";

    public DbSet<Category> Categories => Set<Category>();

    public CategoryContext(DbContextOptions<CategoryContext> options) : base(options) { }

    public static CategoryContext CreateInMemory()
    {
        var options = new DbContextOptionsBuilder<CategoryContext>()
            .UseSqlite(InMemoryConnectionString)
            .Options;
        var ctx = new CategoryContext(options);
        ctx.Database.OpenConnection();
        ctx.Database.EnsureCreated();
        return ctx;
    }

    protected override void OnModelCreating(ModelBuilder mb)
    {
        mb.Entity<Category>()
            .HasMany(c => c.Children)
            .WithOne(c => c.Parent)
            .HasForeignKey(c => c.ParentId);
    }

    public void SeedChain(params string[] namesFromRootDown)
    {
        Category? parent = null;
        foreach (var name in namesFromRootDown)
        {
            var category = new Category { Name = name, Parent = parent };
            Categories.Add(category);
            parent = category;
        }
        SaveChanges();
    }
}
