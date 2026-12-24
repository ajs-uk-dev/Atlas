using Atlas;

namespace Atlas.Projections.Tests;

public class ProjectionCutOffMemberTests
{
    private const int OneLevel = 1;
    private const int TwoLevels = 2;

    public class Person { public string Name { get; set; } = ""; public Person? Boss { get; set; } }
    public class PersonDto { public string Name { get; set; } = ""; public PersonDto? Boss { get; set; } }
    public record PersonRecord(string Name, PersonRecord? Boss);

    private static IQueryable<Person> Staff() =>
        new[] { new Person { Name = "worker", Boss = new Person { Name = "boss" } } }.AsQueryable();

    private static MapperConfiguration WithBossTransformer() => new(c => c.CreateMap<Person, PersonDto>()
        .AddTransform<PersonDto>(p => new PersonDto { Name = p.Name.ToUpperInvariant(), Boss = p.Boss }));

    [Fact]
    public void ProjectTo_ConditionOnAMemberBeyondMaxDepth_IsNotEvaluated()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<Person, PersonDto>()
            .ForMember(d => d.Boss, o =>
            {
                o.MapFrom(s => s.Boss);
                o.Condition((_, boss) => boss!.Name.Length > 0);
            }));

        var projected = Staff().ProjectTo<PersonDto>(cfg, maxDepth: OneLevel).Single();

        Assert.Null(projected.Boss);
    }

    [Fact]
    public void ProjectTo_ValueTransformerOnAMemberBeyondMaxDepth_IsNotApplied()
    {
        var projected = Staff().ProjectTo<PersonDto>(WithBossTransformer(), maxDepth: OneLevel).Single();

        Assert.Null(projected.Boss);
    }

    [Fact]
    public void ProjectTo_ValueTransformerOnAMemberWithinMaxDepth_IsStillApplied()
    {
        var projected = Staff().ProjectTo<PersonDto>(WithBossTransformer(), maxDepth: TwoLevels).Single();

        Assert.Equal("BOSS", projected.Boss!.Name);
    }

    [Fact]
    public void ProjectTo_ValueTransformerOnAConstructorParameterBeyondMaxDepth_IsNotApplied()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<Person, PersonRecord>()
            .AddTransform<PersonRecord>(p => new PersonRecord(p.Name.ToUpperInvariant(), p.Boss)));

        var projected = Staff().ProjectTo<PersonRecord>(cfg, maxDepth: OneLevel).Single();

        Assert.Null(projected.Boss);
    }
}
