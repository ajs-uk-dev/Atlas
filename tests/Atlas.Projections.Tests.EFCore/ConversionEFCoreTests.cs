using Atlas;
using Atlas.Projections.Tests.EFCore.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace Atlas.Projections.Tests.EFCore;

public class ConversionEFCoreTests
{
    private static MapperConfiguration ItemConfig() =>
        new(c => c.CreateMap<CvItem, CvItemDto>());

    [Fact]
    public void UseAsDataSource_Where_WidenedMember_TranslatesAndFilters()
    {
        using var ctx = ConversionContext.CreateSeeded();

        var ids = ctx.Items.UseAsDataSource(ItemConfig()).For<CvItemDto>()
            .Where(d => d.Qty > 5).ToList().Select(d => d.Id);

        Assert.Equal(new[] { 1 }, ids);
    }

    [Fact]
    public void UseAsDataSource_OrderBy_WidenedMember_TranslatesAndOrders()
    {
        using var ctx = ConversionContext.CreateSeeded();

        var ids = ctx.Items.UseAsDataSource(ItemConfig()).For<CvItemDto>()
            .OrderBy(d => d.Qty).ThenBy(d => d.Id).ToList().Select(d => d.Id);

        Assert.Equal(new[] { 2, 3, 1 }, ids);
    }

    [Fact]
    public void UseAsDataSource_Where_NullableWidenedMember_TranslatesAndFilters()
    {
        using var ctx = ConversionContext.CreateSeeded();

        var ids = ctx.Items.UseAsDataSource(ItemConfig()).For<CvItemDto>()
            .Where(d => d.Stock > 4).ToList().Select(d => d.Id);

        Assert.Equal(new[] { 3 }, ids);
    }

    [Fact]
    public void UseAsDataSource_Where_MemberOfScalarMember_TranslatesToLengthFunction()
    {
        using var ctx = ConversionContext.CreateSeeded();

        var query = ctx.Items.UseAsDataSource(ItemConfig()).For<CvItemDto>().Where(d => d.Name.Length > 3);

        Assert.Equal(new[] { 1, 3 }, query.ToList().Select(d => d.Id).OrderBy(i => i));
        Assert.Contains("length", query.AsQueryable().ToQueryString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ProjectTo_ExplicitMapFromNullableIntoInt_NullRowGivesDefault()
    {
        using var ctx = ConversionContext.CreateSeeded();
        var cfg = new MapperConfiguration(c => c.CreateMap<CvItem, CvStockDto>()
            .ForMember(d => d.Stock, o => o.MapFrom(s => s.Stock)));

        var stocks = ctx.Items.OrderBy(i => i.Id).ProjectTo<CvStockDto>(cfg).ToList().Select(d => d.Stock);

        Assert.Equal(new[] { 3, 0, 8 }, stocks);
    }

    [Fact]
    public void UseAsDataSource_Where_NullableMapFromIntoInt_NullGivesDefault()
    {
        using var ctx = ConversionContext.CreateSeeded();
        var cfg = new MapperConfiguration(c => c.CreateMap<CvItem, CvStockDto>()
            .ForMember(d => d.Stock, o => o.MapFrom(s => s.Stock)));

        var count = ctx.Items.UseAsDataSource(cfg).For<CvStockDto>().Where(d => d.Stock == 0).Count();

        Assert.Equal(1, count);
    }

    [Fact]
    public void ProjectTo_RegisteredEnumMap_TranslatesToCaseExpression_AndMatchesInMemoryMap()
    {
        using var ctx = ConversionContext.CreateSeeded();
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<CvKind, CvDtoKind>()
                .MapValue(CvKind.Live, CvDtoKind.Active)
                .MapValue(CvKind.Retired, CvDtoKind.Archived)
                .WithFallback(CvDtoKind.Unknown);
            c.CreateMap<CvItem, CvKindDto>();
        });
        var mapper = cfg.CreateMapper();
        var query = ctx.Items.OrderBy(i => i.Id).ProjectTo<CvKindDto>(cfg);

        var kinds = query.ToList().Select(d => d.Kind);

        Assert.Equal(ctx.Items.OrderBy(i => i.Id).ToList().Select(i => mapper.Map<CvItem, CvKindDto>(i).Kind), kinds);
        Assert.Equal(new[] { CvDtoKind.Unknown, CvDtoKind.Active, CvDtoKind.Archived }, kinds);
        Assert.Contains("CASE", query.ToQueryString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UseAsDataSource_Where_EnumMappedMember_FiltersOnDestinationEnum()
    {
        using var ctx = ConversionContext.CreateSeeded();
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<CvKind, CvDtoKind>()
                .MapValue(CvKind.Live, CvDtoKind.Active)
                .MapValue(CvKind.Retired, CvDtoKind.Archived)
                .WithFallback(CvDtoKind.Unknown);
            c.CreateMap<CvItem, CvKindDto>();
        });

        var count = ctx.Items.UseAsDataSource(cfg).For<CvKindDto>().Where(d => d.Kind == CvDtoKind.Active).Count();

        Assert.Equal(1, count);
    }
}
