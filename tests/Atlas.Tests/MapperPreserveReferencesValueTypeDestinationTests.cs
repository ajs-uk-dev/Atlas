namespace Atlas.Tests;

public class MapperPreserveReferencesValueTypeDestinationTests
{
    public class Source { public int Id { get; set; } public string Name { get; set; } = ""; }
    public struct PlainStruct { public int Id { get; set; } public string? Name { get; set; } }
    public struct CtorStruct
    {
        public CtorStruct(int id) { Id = id; Name = null; }
        public int Id { get; }
        public string? Name { get; set; }
    }

    public class Owner { public Source? First { get; set; } public Source? Second { get; set; } }
    public class OwnerDto { public PlainStruct First { get; set; } public PlainStruct Second { get; set; } }

    private const int StackBytes = 16 * 1024 * 1024;
    private const int RunawayLimit = 500;

    public class Node { public string Name { get; set; } = ""; public List<Node> Kids { get; set; } = []; }
    public struct NodeStruct
    {
        public NodeStruct() { }
        public string Name { get; set; } = "";
        public List<NodeStruct> Kids { get; set; } = [];
    }

    public class Person { public string Name { get; set; } = ""; public Person[]? Friends { get; set; } }
    public struct PersonStruct { public string? Name { get; set; } public PersonStruct[]? Friends { get; set; } }

    private static int _maps;

    private static void CountMap()
    {
        if (++_maps > RunawayLimit)
            throw new InvalidOperationException("Runaway recursion: the cycle through a value-type destination was not cut.");
    }

    private static T OnBoundedStack<T>(Func<T> work)
    {
        T result = default!;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { result = work(); }
            catch (Exception ex) { failure = ex; }
        }, StackBytes);
        thread.Start();
        thread.Join();
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        return result;
    }

    private static IMapper Create(Action<MapperConfigurationExpression> configure) =>
        new MapperConfiguration(configure).CreateMapper();

    private static Source Shared() => new() { Id = 5, Name = "five" };

    [Fact]
    public void List_ToArrayOfStructs_RepeatedInstanceIsPopulatedBothTimes()
    {
        var mapper = Create(c => c.CreateMap<Source, PlainStruct>().PreserveReferences());
        var source = Shared();

        var result = mapper.Map<List<Source>, PlainStruct[]>([source, source]);

        Assert.All(result, s => { Assert.Equal(5, s.Id); Assert.Equal("five", s.Name); });
    }

    [Fact]
    public void List_ToListOfStructs_RepeatedInstanceIsPopulatedBothTimes()
    {
        var mapper = Create(c => c.CreateMap<Source, PlainStruct>().PreserveReferences());
        var source = Shared();

        var result = mapper.Map<List<Source>, List<PlainStruct>>([source, source]);

        Assert.All(result, s => { Assert.Equal(5, s.Id); Assert.Equal("five", s.Name); });
    }

    [Fact]
    public void Dictionary_ToStructValues_RepeatedInstanceIsPopulatedBothTimes()
    {
        var mapper = Create(c =>
        {
            c.CreateMap<Source, PlainStruct>().PreserveReferences();
            c.CreateMap<Dictionary<string, Source>, Dictionary<string, PlainStruct>>();
        });
        var source = Shared();

        var result = mapper.Map<Dictionary<string, Source>, Dictionary<string, PlainStruct>>(
            new() { ["a"] = source, ["b"] = source });

        Assert.All(result.Values, s => { Assert.Equal(5, s.Id); Assert.Equal("five", s.Name); });
    }

    [Fact]
    public void StructWithConstructorParameters_RepeatedInstanceKeepsNonConstructorMembers()
    {
        var mapper = Create(c => c.CreateMap<Source, CtorStruct>().PreserveReferences());
        var source = Shared();

        var result = mapper.Map<List<Source>, CtorStruct[]>([source, source]);

        Assert.All(result, s => { Assert.Equal(5, s.Id); Assert.Equal("five", s.Name); });
    }

    [Fact]
    public void StructMembersInsideAFlaggedClassMap_AreBothPopulated()
    {
        var mapper = Create(c =>
        {
            c.CreateMap<Source, PlainStruct>();
            c.CreateMap<Owner, OwnerDto>().PreserveReferences();
        });
        var source = Shared();

        var result = mapper.Map<Owner, OwnerDto>(new Owner { First = source, Second = source });

        Assert.Equal("five", result.First.Name);
        Assert.Equal("five", result.Second.Name);
    }

    [Fact]
    public void ReferenceTypeDestinations_StillShareOneInstance()
    {
        var mapper = Create(c => c.CreateMap<Source, SourceDto>().PreserveReferences());
        var source = Shared();

        var result = mapper.Map<List<Source>, List<SourceDto>>([source, source]);

        Assert.Same(result[0], result[1]);
    }

    [Fact]
    public void CycleThroughStructDestination_Terminates_AndYieldsTheRegisteredStructAtTheCycle()
    {
        var mapper = Create(c => c.CreateMap<Node, NodeStruct>().PreserveReferences().BeforeMap((_, _) => CountMap()));
        var node = new Node { Name = "n" };
        node.Kids.Add(node);

        _maps = 0;
        var result = OnBoundedStack(() => mapper.Map<Node, NodeStruct>(node));

        Assert.Equal("n", result.Name);
        Assert.Equal(1, _maps);
        Assert.Equal("", result.Kids[0].Name);
        Assert.Empty(result.Kids[0].Kids);
    }

    [Fact]
    public void CycleThroughStructDestination_InATopLevelCollection_Terminates()
    {
        var mapper = Create(c => c.CreateMap<Node, NodeStruct>().PreserveReferences().BeforeMap((_, _) => CountMap()));
        var node = new Node { Name = "n" };
        node.Kids.Add(node);

        _maps = 0;
        var result = OnBoundedStack(() => mapper.Map<List<Node>, NodeStruct[]>([node]));

        Assert.Equal("n", Assert.Single(result).Name);
        Assert.Equal(1, _maps);
    }

    [Fact]
    public void SelfReferencingMemberThroughStructDestination_Terminates()
    {
        var mapper = Create(c => c.CreateMap<Person, PersonStruct>().PreserveReferences().BeforeMap((_, _) => CountMap()));
        var person = new Person { Name = "p" };
        person.Friends = [person];

        _maps = 0;
        var result = OnBoundedStack(() => mapper.Map<Person, PersonStruct>(person));

        Assert.Equal("p", result.Name);
        Assert.Equal(1, _maps);
        Assert.Single(result.Friends!);
    }

    public class SourceDto { public int Id { get; set; } public string Name { get; set; } = ""; }
}
