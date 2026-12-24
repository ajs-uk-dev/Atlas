using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Atlas;
using Atlas.Internal;
using Atlas.Projections.Internal;

namespace Atlas.Projections.Tests;

public class TranslationPlanCacheWeakKeyTests
{
    private static readonly Expression<Func<TpcDto, bool>> _stableLambda = d => d.Id > 1;

    [Fact]
    public void CacheEntry_DoesNotKeepItsLambdaOrCapturedVariableAlive()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<TpcSrc, TpcDto>());
        var cache = TranslationPlanCacheRegistry.For(cfg);

        var (lambdaRef, capturedRef) = CacheTransientLambda(cfg, cache);
        ForceCollection();

        Assert.False(lambdaRef.IsAlive);
        Assert.False(capturedRef.IsAlive);
    }

    [Fact]
    public void ReusedLambdaInstance_StillHitsTheCache()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<TpcSrc, TpcDto>());
        var cache = TranslationPlanCacheRegistry.For(cfg);
        var pair = new TypePair(typeof(TpcSrc), typeof(TpcDto));
        var factoryCalls = 0;
        LambdaExpression Factory()
        {
            factoryCalls++;
            return ExpressionTranslator.Translate(cfg.Internal_Registry, pair, _stableLambda);
        }

        var first = cache.GetOrTranslate(pair, _stableLambda, Factory);
        ForceCollection();
        var second = cache.GetOrTranslate(pair, _stableLambda, Factory);

        Assert.Same(first, second);
        Assert.Equal(1, factoryCalls);
    }

    [Fact]
    public void SameLambdaForDifferentPairs_TranslatesPerPair()
    {
        var cfg = new MapperConfiguration(c =>
        {
            c.CreateMap<TpcSrc, TpcDto>();
            c.CreateMap<TpcOtherSrc, TpcDto>();
        });
        var cache = TranslationPlanCacheRegistry.For(cfg);
        var pairA = new TypePair(typeof(TpcSrc), typeof(TpcDto));
        var pairB = new TypePair(typeof(TpcOtherSrc), typeof(TpcDto));
        var factoryCalls = 0;

        var a = cache.GetOrTranslate(pairA, _stableLambda, () =>
        {
            factoryCalls++;
            return ExpressionTranslator.Translate(cfg.Internal_Registry, pairA, _stableLambda);
        });
        var b = cache.GetOrTranslate(pairB, _stableLambda, () =>
        {
            factoryCalls++;
            return ExpressionTranslator.Translate(cfg.Internal_Registry, pairB, _stableLambda);
        });

        Assert.NotSame(a, b);
        Assert.Equal(2, factoryCalls);
    }

    [Fact]
    public void ManyInlineLambdas_AreCollectable_AndStillTranslateCorrectly()
    {
        var cfg = new MapperConfiguration(c => c.CreateMap<TpcSrc, TpcDto>());
        var source = new[] { new TpcSrc { Id = 100 } }.AsQueryable();

        var weakRefs = new List<WeakReference>();
        for (var i = 0; i < 50; i++)
            weakRefs.Add(RunInlineQuery(cfg, source, i));
        ForceCollection();

        Assert.All(weakRefs, w => Assert.False(w.IsAlive));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Lambda, WeakReference Captured) CacheTransientLambda(
        MapperConfiguration cfg, TranslationPlanCache cache)
    {
        var pair = new TypePair(typeof(TpcSrc), typeof(TpcDto));
        var captured = new TpcCapture { Threshold = 5 };
        Expression<Func<TpcDto, bool>> lambda = d => d.Id > captured.Threshold;
        cache.GetOrTranslate(pair, lambda,
            () => ExpressionTranslator.Translate(cfg.Internal_Registry, pair, lambda));
        return (new WeakReference(lambda), new WeakReference(captured));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference RunInlineQuery(MapperConfiguration cfg, IQueryable<TpcSrc> source, int threshold)
    {
        var captured = new TpcCapture { Threshold = threshold };
        var count = source.UseAsDataSource(cfg).For<TpcDto>().Count(d => d.Id > captured.Threshold);
        Assert.Equal(1, count);
        return new WeakReference(captured);
    }

    private static void ForceCollection()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }
}

public class TpcCapture { public int Threshold { get; set; } }
public class TpcSrc { public int Id { get; set; } }
public class TpcOtherSrc { public int Id { get; set; } }
public class TpcDto { public int Id { get; set; } }
