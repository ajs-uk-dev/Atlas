#pragma warning disable IDE1006 // snake_case fixtures

namespace Atlas.Tests;

public class DefaultWhenNullConventionTests
{
    private static IMapper BuildMapper(Action<MapperConfigurationExpression>? configure = null)
    {
        var cfg = new MapperConfiguration(c =>
        {
            configure?.Invoke(c);
            try { Atlas.Internal.AttributeScanner.Discover(typeof(DwncFlattenedDto).Assembly, c); }
            catch (AtlasConfigurationException) { /* other fixtures in this assembly are deliberately invalid */ }
        });
        return cfg.CreateMapper();
    }

    [Fact]
    public void DefaultWhenNull_WithoutFrom_AppliesToFlattenedConventionSource()
    {
        var mapper = BuildMapper();

        var dto = mapper.Map<DwncFlattenedDto>(new DwncFlattenedSrc { Customer = new DwncCustomer { Name = null } });

        Assert.Equal("(unknown)", dto.CustomerName);
    }

    [Fact]
    public void DefaultWhenNull_WithoutFrom_FlattenedSourceValuePassesThrough()
    {
        var mapper = BuildMapper();

        var dto = mapper.Map<DwncFlattenedDto>(new DwncFlattenedSrc { Customer = new DwncCustomer { Name = "Ann" } });

        Assert.Equal("Ann", dto.CustomerName);
    }

    [Fact]
    public void DefaultWhenNull_WithoutFrom_NullIntermediateSubstitutes()
    {
        var mapper = BuildMapper();

        var dto = mapper.Map<DwncFlattenedDto>(new DwncFlattenedSrc { Customer = null! });

        Assert.Equal("(unknown)", dto.CustomerName);
    }

    [Fact]
    public void DefaultWhenNull_WithoutFrom_AppliesToSnakeCaseConventionSource()
    {
        var mapper = BuildMapper(c => c.SourceMemberNamingConvention = NamingConvention.SnakeCase);

        var dto = mapper.Map<DwncSnakeDto>(new DwncSnakeSrc { email_address = null });

        Assert.Equal("(no email)", dto.EmailAddress);
    }

    [Fact]
    public void DefaultWhenNull_WithoutFromAndNoResolvableSource_RaisesConfigurationError()
    {
        AtlasConfigurationException? caught = null;
        try
        {
            Atlas.Internal.AttributeScanner.Discover(typeof(DwncUnresolvableDto).Assembly, new MapperConfigurationExpression());
        }
        catch (AtlasConfigurationException ex)
        {
            caught = ex;
        }

        Assert.NotNull(caught);
        Assert.Contains(caught!.Errors, e =>
            e.DestinationType == typeof(DwncUnresolvableDto)
            && e.DestinationMemberName == nameof(DwncUnresolvableDto.Nickname)
            && e.Reason.Contains("DefaultWhenNull"));
    }
}

public class DwncCustomer { public string? Name { get; set; } }
public class DwncFlattenedSrc { public DwncCustomer Customer { get; set; } = new(); }
[Map(typeof(DwncFlattenedSrc))]
public class DwncFlattenedDto
{
    [DefaultWhenNull("(unknown)")]
    public string CustomerName { get; set; } = "";
}

public class DwncSnakeSrc { public string? email_address { get; set; } }
[Map(typeof(DwncSnakeSrc))]
public class DwncSnakeDto
{
    [DefaultWhenNull("(no email)")]
    public string EmailAddress { get; set; } = "";
}

public class DwncUnresolvableSrc { public string? Other { get; set; } }
[Map(typeof(DwncUnresolvableSrc))]
public class DwncUnresolvableDto
{
    [DefaultWhenNull("none")]
    public string Nickname { get; set; } = "";
}
