using System.Linq.Expressions;

namespace Atlas.Internal;

/// <summary>
/// Finds which members of its source parameter a <c>MapFrom</c> expression reads.
/// </summary>
internal static class SourceMemberUsage
{
    /// <summary>
    /// Adds the names of the members read directly off the source parameter to
    /// <paramref name="members"/>. Returns true when the expression also uses the source parameter
    /// as a whole (for example passes it to a method), which can read any member.
    /// </summary>
    public static bool Collect(LambdaExpression expression, ISet<string> members)
    {
        var collector = new Collector(expression.Parameters[0], members);
        collector.Visit(expression.Body);
        return collector.UsesWholeParameter;
    }

    private sealed class Collector(ParameterExpression parameter, ISet<string> members) : ExpressionVisitor
    {
        public bool UsesWholeParameter { get; private set; }

        protected override Expression VisitMember(MemberExpression node)
        {
            if (node.Expression != parameter) return base.VisitMember(node);
            members.Add(node.Member.Name);
            return node;
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            if (node == parameter) UsesWholeParameter = true;
            return node;
        }
    }
}
