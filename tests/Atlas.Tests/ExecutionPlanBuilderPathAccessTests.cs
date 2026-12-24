namespace Atlas.Tests;

public class ExecutionPlanBuilderPathAccessTests
{
    public class Level3 { public static int Gets; public string Value { get { Gets++; return "v"; } } }
    public class Level2 { public static int Gets; public Level3? C { get { Gets++; return new Level3(); } } }
    public class Level1 { public static int Gets; public Level2? B { get { Gets++; return new Level2(); } } }
    public class DeepSrc { public static int Gets; public Level1? A { get { Gets++; return new Level1(); } } }
    public class DeepDst { public string? ABCValue { get; set; } }

    public class NullMiddleLevel1 { public Level2? B { get; set; } }
    public class NullMiddleSrc { public NullMiddleLevel1? A { get; set; } }

    public interface ICustomer { string Name { get; } }
    public class Customer : ICustomer { public string Name { get; set; } = "Ann"; }
    public class OrderSrc { public ICustomer? Customer { get; set; } }
    public class OrderDst { public string? CustomerName { get; set; } }

    [Fact]
    public void FlattenedPath_EachGetterRunsOncePerMap()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<DeepSrc, DeepDst>()).CreateMapper();
        DeepSrc.Gets = Level1.Gets = Level2.Gets = Level3.Gets = 0;

        var dst = mapper.Map<DeepSrc, DeepDst>(new DeepSrc());

        Assert.Equal("v", dst.ABCValue);
        Assert.Equal([1, 1, 1, 1], [DeepSrc.Gets, Level1.Gets, Level2.Gets, Level3.Gets]);
    }

    [Fact]
    public void FlattenedPath_NullFirstIntermediate_GivesDefault()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<NullMiddleSrc, DeepDst>()).CreateMapper();

        Assert.Null(mapper.Map<NullMiddleSrc, DeepDst>(new NullMiddleSrc { A = null }).ABCValue);
        Assert.Null(mapper.Map<NullMiddleSrc, DeepDst>(new NullMiddleSrc { A = new NullMiddleLevel1() }).ABCValue);
    }

    [Fact]
    public void FlattenedPath_InterfaceTypedNullIntermediate_GivesDefaultWithoutThrowing()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<OrderSrc, OrderDst>()).CreateMapper();

        Assert.Null(mapper.Map<OrderSrc, OrderDst>(new OrderSrc { Customer = null }).CustomerName);
        Assert.Equal("Ann", mapper.Map<OrderSrc, OrderDst>(new OrderSrc { Customer = new Customer() }).CustomerName);
    }

    [Fact]
    public void FlattenedPath_InterfaceTypedNullIntermediate_OnUpdatePath_DoesNotThrow()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<OrderSrc, OrderDst>()).CreateMapper();
        var dst = new OrderDst { CustomerName = "old" };

        mapper.Map(new OrderSrc { Customer = null }, dst);

        Assert.Null(dst.CustomerName);
    }
}
