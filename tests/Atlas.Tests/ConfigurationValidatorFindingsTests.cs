namespace Atlas.Tests;

public class ConfigurationValidatorFindingsTests
{
    [Fact]
    public void MemberListSource_MemberConsumedThroughMapFrom_IsValid()
    {
        var config = new MapperConfiguration(c =>
            c.CreateMap<CvfNameSrc, CvfFullNameDto>(MemberList.Source)
                .ForMember(d => d.FullName, o => o.MapFrom(s => s.Name)));

        config.AssertConfigurationIsValid();
    }

    [Fact]
    public void MemberListSource_MemberConsumedThroughNestedMapFromAccess_IsValid()
    {
        var config = new MapperConfiguration(c =>
            c.CreateMap<CvfNestedSrc, CvfFullNameDto>(MemberList.Source)
                .ForMember(d => d.FullName, o => o.MapFrom(s => s.Inner.Name)));

        config.AssertConfigurationIsValid();
    }

    [Fact]
    public void MemberListSource_MapFromUsingWholeSource_ConsumesEveryMember()
    {
        var config = new MapperConfiguration(c =>
            c.CreateMap<CvfTwoMemberSrc, CvfFullNameDto>(MemberList.Source)
                .ForMember(d => d.FullName, o => o.MapFrom(s => CvfHelper.Describe(s))));

        config.AssertConfigurationIsValid();
    }

    [Fact]
    public void MemberListSource_MemberNotTouchedByAnyBinding_StillReported()
    {
        var config = new MapperConfiguration(c =>
            c.CreateMap<CvfTwoMemberSrc, CvfFullNameDto>(MemberList.Source)
                .ForMember(d => d.FullName, o => o.MapFrom(s => s.Name)));

        var ex = Assert.Throws<AtlasConfigurationException>(() => config.AssertConfigurationIsValid());
        Assert.Single(ex.Errors);
        Assert.Equal(nameof(CvfTwoMemberSrc.Extra), ex.Errors[0].DestinationMemberName);
    }

    [Fact]
    public void MapFrom_ResultTypeNotConvertible_IsReported()
    {
        var config = new MapperConfiguration(c =>
            c.CreateMap<CvfNameSrc, CvfCountDto>()
                .ForMember(d => d.Count, o => o.MapFrom(s => s.Name)));

        var ex = Assert.Throws<AtlasConfigurationException>(() => config.AssertConfigurationIsValid());
        Assert.Contains(ex.Errors, e => e.DestinationMemberName == nameof(CvfCountDto.Count));
    }

    [Fact]
    public void MapFrom_ResultTypeNotConvertible_ReallyFailsAtMapTime()
    {
        var mapper = new MapperConfiguration(c =>
            c.CreateMap<CvfNameSrc, CvfCountDto>()
                .ForMember(d => d.Count, o => o.MapFrom(s => s.Name))).CreateMapper();

        Assert.ThrowsAny<Exception>(() => mapper.Map<CvfNameSrc, CvfCountDto>(new CvfNameSrc { Name = "x" }));
    }

    [Fact]
    public void MapFrom_ResultTypesThePlanBuilderConverts_AreValid()
    {
        var config = new MapperConfiguration(c =>
            c.CreateMap<CvfConvertibleSrc, CvfConvertibleDto>()
                .ForMember(d => d.Widened, o => o.MapFrom(s => s.Small))
                .ForMember(d => d.Wrapped, o => o.MapFrom(s => s.Small))
                .ForMember(d => d.Unwrapped, o => o.MapFrom(s => s.Optional))
                .ForMember(d => d.Label, o => o.MapFrom(s => s.Mode)));

        config.AssertConfigurationIsValid();
    }

    [Fact]
    public void MapFrom_ResultMappedThroughRegisteredNestedMap_IsValid()
    {
        var config = new MapperConfiguration(c =>
        {
            c.CreateMap<CvfNestedSrc, CvfNestedDto>()
                .ForMember(d => d.Target, o => o.MapFrom(s => s.Inner));
            c.CreateMap<CvfInner, CvfTarget>();
        });

        config.AssertConfigurationIsValid();
    }

    [Fact]
    public void MapFrom_ResultWithoutRegisteredNestedMap_IsReported()
    {
        var config = new MapperConfiguration(c =>
            c.CreateMap<CvfNestedSrc, CvfNestedDto>()
                .ForMember(d => d.Target, o => o.MapFrom(s => s.Inner)));

        var ex = Assert.Throws<AtlasConfigurationException>(() => config.AssertConfigurationIsValid());
        Assert.Contains(ex.Errors, e => e.DestinationMemberName == nameof(CvfNestedDto.Target));
    }

    [Fact]
    public void CtorParam_UnresolvedOnNonRecordClass_IsReported()
    {
        var config = new MapperConfiguration(c => c.CreateMap<CvfNameSrc, CvfCtorDto>());

        var ex = Assert.Throws<AtlasConfigurationException>(() => config.AssertConfigurationIsValid());
        Assert.Contains(ex.Errors, e => string.Equals(e.DestinationMemberName, "age", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CtorParam_MapFromResultNotConvertible_IsReported()
    {
        var config = new MapperConfiguration(c =>
            c.CreateMap<CvfNameSrc, CvfCtorDto>()
                .ForCtorParam("age", o => o.MapFrom(s => s.Name)));

        var ex = Assert.Throws<AtlasConfigurationException>(() => config.AssertConfigurationIsValid());
        Assert.Contains(ex.Errors, e => string.Equals(e.DestinationMemberName, "age", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CtorParam_AllResolved_IsValid()
    {
        var config = new MapperConfiguration(c => c.CreateMap<CvfFullSrc, CvfCtorDto>());

        config.AssertConfigurationIsValid();
    }

    [Fact]
    public void CtorParam_ConstantMapFrom_IsValid()
    {
        var config = new MapperConfiguration(c =>
            c.CreateMap<CvfNameSrc, CvfCtorDto>()
                .ForCtorParam("age", o => o.MapFrom(5)));

        config.AssertConfigurationIsValid();
    }

    [Fact]
    public void CtorParam_UnresolvedWithDefaultValue_IsValid()
    {
        var config = new MapperConfiguration(c => c.CreateMap<CvfNameSrc, CvfCtorDefaultDto>());

        config.AssertConfigurationIsValid();
    }

    [Fact]
    public void CtorParam_Record_ReportedOnceNotTwice()
    {
        var config = new MapperConfiguration(c => c.CreateMap<CvfNameSrc, CvfRecordDto>());

        var ex = Assert.Throws<AtlasConfigurationException>(() => config.AssertConfigurationIsValid());
        Assert.Single(ex.Errors);
    }
}

public static class CvfHelper
{
    public static string Describe(CvfTwoMemberSrc s) => s.Name + s.Extra;
}

public class CvfNameSrc { public string Name { get; set; } = ""; }
public class CvfFullNameDto { public string FullName { get; set; } = ""; }
public class CvfTwoMemberSrc { public string Name { get; set; } = ""; public string Extra { get; set; } = ""; }
public class CvfInner { public string Name { get; set; } = ""; }
public class CvfNestedSrc { public CvfInner Inner { get; set; } = new(); }
public class CvfTarget { public string Name { get; set; } = ""; }
public class CvfNestedDto { public CvfTarget Target { get; set; } = new(); }

public class CvfCountDto { public int Count { get; set; } }

public enum CvfMode { Fast, Slow }
public class CvfConvertibleSrc
{
    public int Small { get; set; }
    public int? Optional { get; set; }
    public CvfMode Mode { get; set; }
}
public class CvfConvertibleDto
{
    public long Widened { get; set; }
    public int? Wrapped { get; set; }
    public int Unwrapped { get; set; }
    public string Label { get; set; } = "";
}

public class CvfFullSrc { public string Name { get; set; } = ""; public int Age { get; set; } }
public class CvfCtorDto
{
    public CvfCtorDto(string name, int age) { Name = name; Age = age; }
    public string Name { get; }
    public int Age { get; }
}
public class CvfCtorDefaultDto
{
    public CvfCtorDefaultDto(string name, int age = 3) { Name = name; Age = age; }
    public string Name { get; }
    public int Age { get; }
}
public record CvfRecordDto(string Name, int Age);
