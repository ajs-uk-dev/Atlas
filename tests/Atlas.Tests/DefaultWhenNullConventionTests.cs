#pragma warning disable IDE1006 // snake_case fixtures

using System.Reflection;
using System.Reflection.Emit;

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
    public void DefaultWhenNull_WithoutFrom_NullInterfaceTypedIntermediateSubstitutes()
    {
        var mapper = BuildMapper();

        var dto = mapper.Map<DwncInterfaceDto>(new DwncInterfaceSrc { Customer = null });

        Assert.Equal("(unknown)", dto.CustomerName);
    }

    [Fact]
    public void DefaultWhenNull_ConventionSetAfterAddMaps_StillResolves()
    {
        var generated = DwncDynamicTypes.Create(typeof(DwncSnakeSrc), typeof(DwncSnakeDestBase));

        var config = new MapperConfiguration(c =>
        {
            c.AddMaps(generated.Assembly);
            c.SourceMemberNamingConvention = NamingConvention.SnakeCase;
        });

        var dto = DwncDynamicTypes.Map<DwncSnakeDestBase>(config.CreateMapper(), new DwncSnakeSrc { email_address = null }, generated.Destination);
        Assert.Equal("(no email)", dto.EmailAddress);
    }

    [Fact]
    public void DefaultWhenNull_ConventionSetBeforeAddMaps_StillResolves()
    {
        var generated = DwncDynamicTypes.Create(typeof(DwncSnakeSrc), typeof(DwncSnakeDestBase));

        var config = new MapperConfiguration(c =>
        {
            c.SourceMemberNamingConvention = NamingConvention.SnakeCase;
            c.AddMaps(generated.Assembly);
        });

        var dto = DwncDynamicTypes.Map<DwncSnakeDestBase>(config.CreateMapper(), new DwncSnakeSrc { email_address = null }, generated.Destination);
        Assert.Equal("(no email)", dto.EmailAddress);
    }

    [Fact]
    public void DefaultWhenNull_WithoutFromAndNoResolvableSource_RaisesConfigurationErrorWhenBuilt()
    {
        var generated = DwncDynamicTypes.Create(typeof(DwncUnresolvableSrc), typeof(DwncUnresolvableDestBase));
        var expression = new MapperConfigurationExpression();
        expression.AddMaps(generated.Assembly);

        var ex = Assert.Throws<AtlasConfigurationException>(() => new MapperConfiguration(expression));

        Assert.Contains(ex.Errors, e =>
            e.DestinationType == generated.Destination
            && e.DestinationMemberName == nameof(DwncUnresolvableDestBase.Nickname)
            && e.Reason.Contains("DefaultWhenNull"));
    }

    [Fact]
    public void DefaultWhenNull_FlattenedMember_KeepsReverseUnflatteningAndForwardSubstitute()
    {
        var mapper = BuildMapper();

        var back = mapper.Map<DwncFl>(new DwncFlDto { CustomerName = "Ann" });
        var forward = mapper.Map<DwncFlDto>(new DwncFl { Customer = new DwncCustomer { Name = null } });

        Assert.Equal("Ann", back.Customer?.Name);
        Assert.Equal("(unknown)", forward.CustomerName);
    }

    [Fact]
    public void DefaultWhenNull_ConventionResolvedSource_IsAMemberPathBinding()
    {
        var generated = DwncDynamicTypes.Create(typeof(DwncSnakeSrc), typeof(DwncSnakeDestBase), reverseMap: true);
        var config = new MapperConfiguration(c =>
        {
            c.AddMaps(generated.Assembly);
            c.SourceMemberNamingConvention = NamingConvention.SnakeCase;
        });

        var map = config.Internal_Registry.GetTypeMap(new Atlas.Internal.TypePair(typeof(DwncSnakeSrc), generated.Destination))!;

        var binding = map.PropertyMaps.Single(p => p.Name == nameof(DwncSnakeDestBase.EmailAddress));
        Assert.Equal(nameof(DwncSnakeSrc.email_address), binding.SourcePath!.Members[^1].Name);
        Assert.Null(binding.CustomExpression);
    }

    [Fact]
    public void DefaultWhenNull_BuildingTwiceFromOneExpression_FailsTheSameWayBothTimes()
    {
        var generated = DwncDynamicTypes.Create(typeof(DwncUnresolvableSrc), typeof(DwncUnresolvableDestBase));
        var expression = new MapperConfigurationExpression();
        expression.AddMaps(generated.Assembly);

        var first = Assert.Throws<AtlasConfigurationException>(() => new MapperConfiguration(expression));
        var second = Assert.Throws<AtlasConfigurationException>(() => new MapperConfiguration(expression));

        Assert.Equal(first.Message, second.Message);
    }

    [Fact]
    public void DefaultWhenNull_BuildingTwiceFromOneExpression_AppliesTheBindingOnce()
    {
        var generated = DwncDynamicTypes.Create(typeof(DwncSnakeSrc), typeof(DwncSnakeDestBase));
        var expression = new MapperConfigurationExpression { SourceMemberNamingConvention = NamingConvention.SnakeCase };
        expression.AddMaps(generated.Assembly);

        var first = new MapperConfiguration(expression);
        var second = new MapperConfiguration(expression);

        var map = second.Internal_Registry.GetTypeMap(new Atlas.Internal.TypePair(typeof(DwncSnakeSrc), generated.Destination))!;
        Assert.Single(map.PropertyMaps, p => p.Name == nameof(DwncSnakeDestBase.EmailAddress));
        var dto = DwncDynamicTypes.Map<DwncSnakeDestBase>(second.CreateMapper(), new DwncSnakeSrc { email_address = null }, generated.Destination);
        Assert.Equal("(no email)", dto.EmailAddress);
        Assert.NotNull(first);
    }
}

public static class DwncDynamicTypes
{
    public sealed record Generated(Assembly Assembly, Type Destination);

    public static Generated Create(Type sourceType, Type destinationBase, bool reverseMap = false)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName("DwncDynamic" + Guid.NewGuid().ToString("N")), AssemblyBuilderAccess.Run);
        var type = assembly.DefineDynamicModule("Main")
            .DefineType("DwncGenerated", TypeAttributes.Public | TypeAttributes.Class, destinationBase);
        var mapConstructor = typeof(MapAttribute).GetConstructor([typeof(Type)])!;
        var reverseProperty = typeof(MapAttribute).GetProperty(nameof(MapAttribute.ReverseMap))!;
        type.SetCustomAttribute(new CustomAttributeBuilder(mapConstructor, [sourceType], [reverseProperty], [reverseMap]));
        type.DefineDefaultConstructor(MethodAttributes.Public);
        return new Generated(assembly, type.CreateType());
    }

    public static T Map<T>(IMapper mapper, object source, Type destination)
    {
        var map = typeof(IMapper).GetMethods().Single(m =>
            m.Name == nameof(IMapper.Map) && m.GetGenericArguments().Length == 1 && m.GetParameters().Length == 1
            && m.GetParameters()[0].ParameterType == typeof(object));
        return (T)map.MakeGenericMethod(destination).Invoke(mapper, [source])!;
    }
}

public class DwncSnakeDestBase
{
    [DefaultWhenNull("(no email)")]
    public string EmailAddress { get; set; } = "";
}

public class DwncUnresolvableDestBase
{
    [DefaultWhenNull("none")]
    public string Nickname { get; set; } = "";
}

public interface IDwncCustomer { string? Name { get; } }
public class DwncInterfaceSrc { public IDwncCustomer? Customer { get; set; } }
[Map(typeof(DwncInterfaceSrc))]
public class DwncInterfaceDto
{
    [DefaultWhenNull("(unknown)")]
    public string CustomerName { get; set; } = "";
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

public class DwncUnresolvableSrc { public string? Other { get; set; } }

public class DwncFl { public DwncCustomer? Customer { get; set; } }
[Map(typeof(DwncFl), ReverseMap = true)]
public class DwncFlDto
{
    [DefaultWhenNull("(unknown)")]
    public string CustomerName { get; set; } = "";
}
