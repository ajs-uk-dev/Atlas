#pragma warning disable IDE1006 // snake_case fixtures

namespace Atlas.Tests;

public class ConventionFlatteningFindingsTests
{
    [Fact]
    public void Flattening_MultiWordIntermediate_Resolves()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<CffBillingSrc, CffBillingDto>()).CreateMapper();

        var dto = mapper.Map<CffBillingSrc, CffBillingDto>(new CffBillingSrc { BillingAddress = new CffAddress { City = "London" } });

        Assert.Equal("London", dto.BillingAddressCity);
    }

    [Fact]
    public void Flattening_MultiWordIntermediate_PassesValidation()
    {
        var config = new MapperConfiguration(c => c.CreateMap<CffBillingSrc, CffBillingDto>());

        config.AssertConfigurationIsValid();
    }

    [Fact]
    public void Flattening_MultiWordAtTwoLevels_Resolves()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<CffDeepSrc, CffDeepDto>()).CreateMapper();

        var dto = mapper.Map<CffDeepSrc, CffDeepDto>(
            new CffDeepSrc { CustomerRecord = new CffCustomerRecord { HomeAddress = new CffHome { StreetName = "High St" } } });

        Assert.Equal("High St", dto.CustomerRecordHomeAddressStreetName);
    }

    [Fact]
    public void Flattening_SnakeCaseSourceWithMultiWordIntermediate_Resolves()
    {
        var mapper = new MapperConfiguration(c =>
        {
            c.SourceMemberNamingConvention = NamingConvention.SnakeCase;
            c.CreateMap<CffSnakeSrc, CffBillingDto>();
        }).CreateMapper();

        var dto = mapper.Map<CffSnakeSrc, CffBillingDto>(new CffSnakeSrc { billing_address = new CffSnakeAddress { city = "Leeds" } });

        Assert.Equal("Leeds", dto.BillingAddressCity);
    }

    [Fact]
    public void Flattening_ExactSameNameMember_WinsOverFlattenedPath()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<CffBothSrc, CffBillingDto>()).CreateMapper();

        var dto = mapper.Map<CffBothSrc, CffBillingDto>(
            new CffBothSrc { BillingAddressCity = "direct", BillingAddress = new CffAddress { City = "flattened" } });

        Assert.Equal("direct", dto.BillingAddressCity);
    }

    [Fact]
    public void Flattening_ShortestSegmentJoinIsTriedFirst()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<CffAmbiguousSrc, CffBillingDto>()).CreateMapper();

        var dto = mapper.Map<CffAmbiguousSrc, CffBillingDto>(new CffAmbiguousSrc
        {
            Billing = new CffBillingParts { AddressCity = "short-first" },
            BillingAddress = new CffAddress { City = "long" },
        });

        Assert.Equal("short-first", dto.BillingAddressCity);
    }

    [Fact]
    public void Flattening_SingleWordIntermediate_StillResolves()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<CffCustomerSrc, CffCustomerDto>()).CreateMapper();

        var dto = mapper.Map<CffCustomerSrc, CffCustomerDto>(new CffCustomerSrc { Customer = new CffName { Name = "Ann" } });

        Assert.Equal("Ann", dto.CustomerName);
    }

    [Fact]
    public void NullableToNonNullable_SameName_IsBoundByConvention()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<CffNullableSrc, CffNonNullableDto>()).CreateMapper();

        var dto = mapper.Map<CffNullableSrc, CffNonNullableDto>(new CffNullableSrc { Age = 5, Stamp = new DateTime(2020, 1, 2) });

        Assert.Equal(5, dto.Age);
        Assert.Equal(new DateTime(2020, 1, 2), dto.Stamp);
    }

    [Fact]
    public void NullableToNonNullable_NullSource_MapsToDefault()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<CffNullableSrc, CffNonNullableDto>()).CreateMapper();

        var dto = mapper.Map<CffNullableSrc, CffNonNullableDto>(new CffNullableSrc { Age = null, Stamp = null });

        Assert.Equal(0, dto.Age);
        Assert.Equal(default, dto.Stamp);
    }

    [Fact]
    public void NullableToNonNullable_PassesValidation()
    {
        var config = new MapperConfiguration(c => c.CreateMap<CffNullableSrc, CffNonNullableDto>());

        config.AssertConfigurationIsValid();
    }

    [Fact]
    public void NullableToWiderNonNullable_IsBoundByConvention()
    {
        var mapper = new MapperConfiguration(c => c.CreateMap<CffNullableSrc, CffWidenedDto>()).CreateMapper();

        var dto = mapper.Map<CffNullableSrc, CffWidenedDto>(new CffNullableSrc { Age = 7 });

        Assert.Equal(7L, dto.Age);
    }

    [Fact]
    public void NullableToUnrelatedNonNullable_StaysUnmapped()
    {
        var config = new MapperConfiguration(c => c.CreateMap<CffNullableSrc, CffUnrelatedDto>());

        var ex = Assert.Throws<AtlasConfigurationException>(() => config.AssertConfigurationIsValid());
        Assert.Contains(ex.Errors, e => e.DestinationMemberName == nameof(CffUnrelatedDto.Age));
    }
}

public class CffAddress { public string City { get; set; } = ""; }
public class CffBillingSrc { public CffAddress BillingAddress { get; set; } = new(); }
public class CffBillingDto { public string? BillingAddressCity { get; set; } }

public class CffHome { public string StreetName { get; set; } = ""; }
public class CffCustomerRecord { public CffHome HomeAddress { get; set; } = new(); }
public class CffDeepSrc { public CffCustomerRecord CustomerRecord { get; set; } = new(); }
public class CffDeepDto { public string? CustomerRecordHomeAddressStreetName { get; set; } }

public class CffSnakeAddress { public string city { get; set; } = ""; }
public class CffSnakeSrc { public CffSnakeAddress billing_address { get; set; } = new(); }

public class CffBothSrc
{
    public string? BillingAddressCity { get; set; }
    public CffAddress BillingAddress { get; set; } = new();
}

public class CffBillingParts { public string AddressCity { get; set; } = ""; }
public class CffAmbiguousSrc
{
    public CffBillingParts Billing { get; set; } = new();
    public CffAddress BillingAddress { get; set; } = new();
}

public class CffName { public string Name { get; set; } = ""; }
public class CffCustomerSrc { public CffName Customer { get; set; } = new(); }
public class CffCustomerDto { public string? CustomerName { get; set; } }

public class CffNullableSrc
{
    public int? Age { get; set; }
    public DateTime? Stamp { get; set; }
}

public class CffNonNullableDto
{
    public int Age { get; set; }
    public DateTime Stamp { get; set; }
}

public class CffWidenedDto { public long Age { get; set; } }
public class CffUnrelatedDto { public Guid Age { get; set; } }
