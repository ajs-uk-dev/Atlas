using Atlas;

namespace Atlas.Projections.Tests;

public class ProjectionInterfaceTypedMemberTests
{
    [Fact]
    public void ProjectTo_NullInterfaceTypedIntermediateInSourcePath_YieldsDefault()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<PitSrc, PitFlatDto>());
        var source = new[] { new PitSrc { Address = null }, new PitSrc { Address = new PitAddress { City = "Oslo" } } }.AsQueryable();

        var result = source.ProjectTo<PitFlatDto>(cfg).ToList();

        Assert.Null(result[0].AddressCity);
        Assert.Equal("Oslo", result[1].AddressCity);
    }

    [Fact]
    public void ProjectTo_NullInterfaceTypedNestedMember_YieldsDefaultNestedDestination()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<IPitAddress, PitAddressDto>();
            c.CreateMap<PitSrc, PitNestedDto>();
        });
        var source = new[] { new PitSrc { Address = null }, new PitSrc { Address = new PitAddress { City = "Oslo" } } }.AsQueryable();

        var result = source.ProjectTo<PitNestedDto>(cfg).ToList();

        Assert.Null(result[0].Address);
        Assert.Equal("Oslo", result[1].Address!.City);
    }
}

public interface IPitAddress { string? City { get; } }
public class PitAddress : IPitAddress { public string? City { get; set; } }
public class PitSrc { public IPitAddress? Address { get; set; } }
public class PitAddressDto { public string? City { get; set; } }
public class PitFlatDto { public string? AddressCity { get; set; } }
public class PitNestedDto { public PitAddressDto? Address { get; set; } }
