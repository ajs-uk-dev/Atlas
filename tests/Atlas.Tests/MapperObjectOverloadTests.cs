namespace Atlas.Tests;

public class MapperObjectOverloadTests
{
    public class Order { public int Id { get; set; } = 7; }
    public class OrderProxy : Order { }
    public class OrderDto { public int Id { get; set; } public string Via { get; set; } = ""; }

    public class Animal { public string Name { get; set; } = "a"; }
    public class Dog : Animal { }
    public class Puppy : Dog { }
    public class AnimalDto { public string Name { get; set; } = ""; public string Via { get; set; } = ""; }

    public interface IShape { string Name { get; } }
    public interface IPolygon : IShape { }
    public class Square : IPolygon { public string Name => "sq"; }
    public class ShapeDto { public string Name { get; set; } = ""; public string Via { get; set; } = ""; }

    public struct Coordinates { public int X { get; set; } }
    public class CoordinatesDto { public int X { get; set; } }

    public class Unmapped { }
    public class UnmappedDto { }

    private static IMapper Create(Action<MapperConfigurationExpression> configure) =>
        new MapperConfiguration(configure).CreateMapper();

    [Fact]
    public void RuntimeTypeDerivedFromMappedSource_UsesTheBaseMap()
    {
        var mapper = Create(c => c.CreateMap<Order, OrderDto>());

        Assert.Equal(7, mapper.Map<OrderDto>(new OrderProxy()).Id);
    }

    [Fact]
    public void ExactRuntimeMap_WinsOverBaseMap()
    {
        var mapper = Create(c =>
        {
            c.CreateMap<Order, OrderDto>().ForMember(d => d.Via, o => o.MapFrom(_ => "base"));
            c.CreateMap<OrderProxy, OrderDto>().ForMember(d => d.Via, o => o.MapFrom(_ => "exact"));
        });

        Assert.Equal("exact", mapper.Map<OrderDto>(new OrderProxy()).Via);
        Assert.Equal("base", mapper.Map<OrderDto>(new Order()).Via);
    }

    [Fact]
    public void NearestRegisteredBaseType_IsChosen()
    {
        var mapper = Create(c =>
        {
            c.CreateMap<Animal, AnimalDto>().ForMember(d => d.Via, o => o.MapFrom(_ => "animal"));
            c.CreateMap<Dog, AnimalDto>().ForMember(d => d.Via, o => o.MapFrom(_ => "dog"));
        });

        Assert.Equal("dog", mapper.Map<AnimalDto>(new Puppy()).Via);
    }

    [Fact]
    public void RegisteredInterface_IsUsedWhenNoBaseTypeIsRegistered()
    {
        var mapper = Create(c => c.CreateMap<IShape, ShapeDto>());

        Assert.Equal("sq", mapper.Map<ShapeDto>(new Square()).Name);
    }

    [Fact]
    public void MostSpecificRegisteredInterface_IsChosen()
    {
        var mapper = Create(c =>
        {
            c.CreateMap<IShape, ShapeDto>().ForMember(d => d.Via, o => o.MapFrom(_ => "shape"));
            c.CreateMap<IPolygon, ShapeDto>().ForMember(d => d.Via, o => o.MapFrom(_ => "polygon"));
        });

        Assert.Equal("polygon", mapper.Map<ShapeDto>(new Square()).Via);
    }

    [Fact]
    public void BoxedStruct_MapsThroughItsOwnMap()
    {
        var mapper = Create(c => c.CreateMap<Coordinates, CoordinatesDto>());

        Assert.Equal(4, mapper.Map<CoordinatesDto>((object)new Coordinates { X = 4 }).X);
    }

    [Fact]
    public void NullSource_GivesDefault()
    {
        var mapper = Create(c => c.CreateMap<Order, OrderDto>());

        Assert.Null(mapper.Map<OrderDto>(null!));
    }

    [Fact]
    public void NoMapAnywhereInTheHierarchy_ThrowsTheOriginalMessage()
    {
        var mapper = Create(_ => { });

        var ex = Assert.Throws<InvalidOperationException>(() => mapper.Map<UnmappedDto>(new Unmapped()));

        Assert.Equal("No map registered for Unmapped -> UnmappedDto.", ex.Message);
        Assert.Throws<InvalidOperationException>(() => mapper.Map<UnmappedDto>(new Unmapped()));
    }

    [Fact]
    public void RuntimeCollection_StillMapsElementWise()
    {
        var mapper = Create(c => c.CreateMap<Order, OrderDto>());

        var dtos = mapper.Map<List<OrderDto>>(new List<Order> { new() { Id = 3 } });

        Assert.Equal(3, Assert.Single(dtos).Id);
    }

    [Fact]
    public void SameType_ReturnsTheSourceUnchanged()
    {
        var mapper = Create(_ => { });

        Assert.Equal("x", mapper.Map<string>("x"));
    }

    [Fact]
    public void MappingFailure_SurfacesUnwrapped()
    {
        var mapper = Create(c => c.CreateMap<Order, OrderDto>()
            .ForMember(d => d.Id, o => o.MapFrom(s => Fail(s.Id))));

        Assert.Throws<AtlasMappingException>(() => mapper.Map<OrderDto>(new Order()));
    }

    [Fact]
    public void ConcurrentCalls_AllGetCorrectResults()
    {
        var mapper = Create(c => c.CreateMap<Order, OrderDto>());

        Parallel.For(0, 200, i =>
        {
            object source = i % 2 == 0 ? new Order { Id = i } : new OrderProxy { Id = i };
            Assert.Equal(i, mapper.Map<OrderDto>(source).Id);
        });
    }

    private static int Fail(int id) => throw new AtlasMappingException($"boom {id}");
}
