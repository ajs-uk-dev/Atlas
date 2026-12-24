#pragma warning disable IDE1006 // snake_case fixtures

namespace Atlas.Tests;

public class ProfileConventionOptionsTests
{
    [Fact]
    public void Profile_SourceSnakeCase_AppliesToItsMaps()
    {
        var mapper = new MapperConfiguration(c => c.AddProfile<PcoSnakeSourceProfile>()).CreateMapper();

        var dto = mapper.Map<PcoSnakeSrc, PcoPascalDto>(new PcoSnakeSrc { first_name = "Al" });

        Assert.Equal("Al", dto.FirstName);
    }

    [Fact]
    public void Profile_DestinationCamelCase_AppliesToItsMaps()
    {
        var mapper = new MapperConfiguration(c => c.AddProfile<PcoCamelDestinationProfile>()).CreateMapper();

        var dto = mapper.Map<PcoPascalSrc, PcoCamelDto>(new PcoPascalSrc { FirstName = "Al" });

        Assert.Equal("Al", dto.firstName);
    }

    [Fact]
    public void Profile_CaseInsensitive_OverridesConfigurationCaseSensitive()
    {
        var mapper = new MapperConfiguration(c => c.AddProfile<PcoCaseInsensitiveProfile>()).CreateMapper();

        var dto = mapper.Map<PcoUpperSrc, PcoPascalDto>(new PcoUpperSrc { FIRSTNAME = "Al" });

        Assert.Equal("Al", dto.FirstName);
    }

    [Fact]
    public void Profile_CaseSensitive_OverridesConfigurationCaseInsensitive()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.CaseSensitive = false;
            c.AddProfile<PcoCaseSensitiveProfile>();
        }).CreateMapper();

        var dto = mapper.Map<PcoUpperSrc, PcoPascalDto>(new PcoUpperSrc { FIRSTNAME = "Al" });

        Assert.Equal("", dto.FirstName);
    }

    [Fact]
    public void Profile_NothingSet_UsesConfigurationLevelValues()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.SourceMemberNamingConvention = NamingConvention.SnakeCase;
            c.AddProfile<PcoPlainProfile>();
        }).CreateMapper();

        var dto = mapper.Map<PcoSnakeSrc, PcoPascalDto>(new PcoSnakeSrc { first_name = "Al" });

        Assert.Equal("Al", dto.FirstName);
    }

    [Fact]
    public void Profile_Settings_DoNotLeakIntoOtherMaps()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.AddProfile<PcoSnakeSourceProfile>();
            c.CreateMap<PcoSnakeSrc, PcoOtherDto>();
        }).CreateMapper();

        var dto = mapper.Map<PcoSnakeSrc, PcoOtherDto>(new PcoSnakeSrc { first_name = "Al" });

        Assert.Equal("", dto.FirstName);
    }

    [Fact]
    public void Profile_OpenGeneric_UsesProfileConventions()
    {
        var mapper = new MapperConfiguration(c => c.AddProfile<PcoOpenGenericProfile>()).CreateMapper();

        var dto = mapper.Map<PcoSnakeBox<int>, PcoPascalBox<int>>(new PcoSnakeBox<int> { box_value = 9 });

        Assert.Equal(9, dto.BoxValue);
    }

    public class PcoSnakeSourceProfile : MapperProfile
    {
        public PcoSnakeSourceProfile()
        {
            SourceMemberNamingConvention = NamingConvention.SnakeCase;
            CreateMap<PcoSnakeSrc, PcoPascalDto>();
        }
    }

    public class PcoCamelDestinationProfile : MapperProfile
    {
        public PcoCamelDestinationProfile()
        {
            DestinationMemberNamingConvention = NamingConvention.CamelCase;
            CreateMap<PcoPascalSrc, PcoCamelDto>();
        }
    }

    public class PcoCaseInsensitiveProfile : MapperProfile
    {
        public PcoCaseInsensitiveProfile()
        {
            CaseSensitive = false;
            CreateMap<PcoUpperSrc, PcoPascalDto>();
        }
    }

    public class PcoCaseSensitiveProfile : MapperProfile
    {
        public PcoCaseSensitiveProfile()
        {
            CaseSensitive = true;
            CreateMap<PcoUpperSrc, PcoPascalDto>();
        }
    }

    public class PcoPlainProfile : MapperProfile
    {
        public PcoPlainProfile() => CreateMap<PcoSnakeSrc, PcoPascalDto>();
    }

    public class PcoOpenGenericProfile : MapperProfile
    {
        public PcoOpenGenericProfile()
        {
            SourceMemberNamingConvention = NamingConvention.SnakeCase;
            CreateMap(typeof(PcoSnakeBox<>), typeof(PcoPascalBox<>));
        }
    }

}

public class PcoSnakeSrc { public string first_name { get; set; } = ""; }
public class PcoPascalSrc { public string FirstName { get; set; } = ""; }
public class PcoUpperSrc { public string FIRSTNAME { get; set; } = ""; }
public class PcoPascalDto { public string FirstName { get; set; } = ""; }
public class PcoOtherDto { public string FirstName { get; set; } = ""; }
public class PcoCamelDto { public string firstName { get; set; } = ""; }

public class PcoSnakeBox<T> { public T? box_value { get; set; } }
public class PcoPascalBox<T> { public T? BoxValue { get; set; } }
