using System.Collections.Generic;
using Atlas;

namespace Atlas.Tests;

public class MapperDynamicTransformerEvaluationTests
{
    public sealed class DmfCounted
    {
        public string Text { get; init; } = "";
    }

    public class DmfName
    {
        public string? Name { get; set; }
    }

    [Fact]
    public void DictToPoco_TransformerInput_IsEvaluatedOnce()
    {
        var evaluations = 0;
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<DmfCounted, string>().ConvertUsing(source =>
            {
                evaluations++;
                return source.Text;
            });
            c.ValueTransformers.Add<string>(s => s == null ? null! : s.Trim());
        }).CreateMapper();
        var dict = new Dictionary<string, object> { ["Name"] = new DmfCounted { Text = "  alice  " } };

        var poco = mapper.Map<DmfName>(dict);

        Assert.Equal("alice", poco.Name);
        Assert.Equal(1, evaluations);
    }

    [Fact]
    public void DictToPoco_ChainedTransformers_ApplyInOrderWithSingleEvaluation()
    {
        var evaluations = 0;
        var mapper = new MapperConfiguration(c =>
        {
            c.CreateMap<DmfCounted, string>().ConvertUsing(source =>
            {
                evaluations++;
                return source.Text;
            });
            c.ValueTransformers.Add<string>(s => s == null ? null! : s.Trim());
            c.ValueTransformers.Add<string>(s => s == null ? null! : s.ToUpperInvariant() + s.Length);
        }).CreateMapper();
        var dict = new Dictionary<string, object> { ["Name"] = new DmfCounted { Text = "  alice  " } };

        var poco = mapper.Map<DmfName>(dict);

        Assert.Equal("ALICE5", poco.Name);
        Assert.Equal(1, evaluations);
    }
}
