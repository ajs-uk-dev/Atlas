using Atlas.Internal;

namespace Atlas.Projections.Internal;

/// <summary>The diagnostic for a pair that needs a registered map and has none.</summary>
internal static class MissingMapDiagnostic
{
    public const string Member = "(no map registered)";

    public static ProjectionDiagnostic For(TypePair pair) => new(
        pair.Source, pair.Destination, Member,
        $"No map registered for {pair.Source.Name} -> {pair.Destination.Name}.");
}
