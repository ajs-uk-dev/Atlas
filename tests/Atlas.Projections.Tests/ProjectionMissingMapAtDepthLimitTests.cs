using Atlas;

namespace Atlas.Projections.Tests;

public class ProjectionMissingMapAtDepthLimitTests
{
    private const int OneLevel = 1;
    private const string NoMapRegistered = "(no map registered)";

    public class Line { public int Id { get; set; } }
    public class LineDto { public int Id { get; set; } }
    public class Customer { public int Id { get; set; } }
    public class CustomerDto { public int Id { get; set; } }

    public class Order { public List<Line> Lines { get; set; } = []; }
    public class OrderDto { public List<LineDto> Lines { get; set; } = []; }
    public class Invoice { public Customer Customer { get; set; } = new(); }
    public class InvoiceDto { public CustomerDto Customer { get; set; } = new(); }

    public class Receipt { public Customer Customer { get; set; } = new(); }

    public class ReceiptDto
    {
        public ReceiptDto() { }
        public ReceiptDto(CustomerDto customer) => CustomerId = customer.Id;
        public int CustomerId { get; set; }
    }

    private static AtlasProjectionException FailureAtOneLevel<TRoot, TRootDto>()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<TRoot, TRootDto>());

        return Assert.Throws<AtlasProjectionException>(
            () => Array.Empty<TRoot>().AsQueryable().ProjectTo<TRootDto>(cfg, maxDepth: OneLevel));
    }

    [Fact]
    public void ProjectTo_CollectionOfAnUnmappedPairAtTheDepthLimit_ReportsTheMissingMap()
    {
        var ex = FailureAtOneLevel<Order, OrderDto>();

        var diagnostic = Assert.Single(ex.Diagnostics);
        Assert.Equal(NoMapRegistered, diagnostic.Member);
        Assert.Equal(typeof(Line), diagnostic.SourceType);
    }

    [Fact]
    public void ProjectTo_MemberOfAnUnmappedPairAtTheDepthLimit_ReportsTheMissingMap()
    {
        var ex = FailureAtOneLevel<Invoice, InvoiceDto>();

        var diagnostic = Assert.Single(ex.Diagnostics);
        Assert.Equal(NoMapRegistered, diagnostic.Member);
        Assert.Equal(typeof(Customer), diagnostic.SourceType);
    }

    [Fact]
    public void ProjectTo_UnmappedParameterOfAConstructorThatIsNotUsed_Projects()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<Receipt, ReceiptDto>()
            .ForCtorParam("customer", o => o.MapFrom(s => s.Customer))
            .ForMember(d => d.CustomerId, o => o.MapFrom(s => s.Customer.Id)));
        var receipt = new Receipt { Customer = new Customer { Id = 7 } };

        var projected = new[] { receipt }.AsQueryable().ProjectTo<ReceiptDto>(cfg, maxDepth: OneLevel).Single();

        Assert.Equal(receipt.Customer.Id, projected.CustomerId);
    }
}
