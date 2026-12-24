using Microsoft.EntityFrameworkCore;

namespace Atlas.Projections.Tests.EFCore.Fixtures;

public enum CvKind { Draft = 0, Live = 1, Retired = 2 }
public enum CvDtoKind { Unknown = 0, Active = 1, Archived = 2 }

public class CvItem
{
    public int Id { get; set; }
    public int Qty { get; set; }
    public string Name { get; set; } = "";
    public int? Stock { get; set; }
    public CvKind Kind { get; set; }
}

public class CvItemDto
{
    public int Id { get; set; }
    public long Qty { get; set; }
    public string Name { get; set; } = "";
    public long? Stock { get; set; }
}

public class CvOwner
{
    public int Id { get; set; }
    public List<CvKindRow> Rows { get; set; } = new();
}

public class CvKindRow
{
    public int Id { get; set; }
    public int OwnerId { get; set; }
    public CvKind Kind { get; set; }
}

public class CvOwnerDto { public List<CvDtoKind> Kinds { get; set; } = new(); }
public class CvBodiesDto { public List<string> Bodies { get; set; } = new(); }
public class CvBodySetDto { public HashSet<string> Bodies { get; set; } = new(); }
public class CvBodyISetDto { public ISet<string> Bodies { get; set; } = new HashSet<string>(); }

public class CvStockDto { public int Stock { get; set; } }
public class CvKindDto { public CvDtoKind Kind { get; set; } }

public sealed class ConversionContext : DbContext
{
    public DbSet<CvItem> Items => Set<CvItem>();
    public DbSet<CvOwner> Owners => Set<CvOwner>();

    public ConversionContext(DbContextOptions<ConversionContext> options) : base(options) { }

    public static ConversionContext CreateSeeded()
    {
        var options = new DbContextOptionsBuilder<ConversionContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;
        var ctx = new ConversionContext(options);
        ctx.Database.OpenConnection();
        ctx.Database.EnsureCreated();
        ctx.Items.AddRange(
            new CvItem { Id = 1, Qty = 9, Name = "abcd", Stock = 3, Kind = CvKind.Draft },
            new CvItem { Id = 2, Qty = 2, Name = "ab", Stock = null, Kind = CvKind.Live },
            new CvItem { Id = 3, Qty = 5, Name = "abcdef", Stock = 8, Kind = CvKind.Retired });
        ctx.SaveChanges();
        return ctx;
    }
}
