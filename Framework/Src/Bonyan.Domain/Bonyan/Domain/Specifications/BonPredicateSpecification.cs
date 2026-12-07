using System.Linq.Expressions;
using Bonyan.Domain.Specification.Abstractions;

namespace Bonyan.Domain.Specifications;

/// <summary>
/// A reusable domain predicate that can be evaluated in memory or translated by a query provider.
/// Composition retains expression trees rather than invoking compiled delegates.
/// </summary>
public sealed class BonPredicateSpecification<TEntity> : BonSpecification<TEntity> where TEntity : class
{
    private readonly Lazy<Func<TEntity, bool>> _compiled;

    public BonPredicateSpecification(Expression<Func<TEntity, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        Predicate = predicate;
        _compiled = new(predicate.Compile);
    }

    public Expression<Func<TEntity, bool>> Predicate { get; }

    public override void Handle(IBonSpecificationContext<TEntity> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.AddCriteria(Predicate);
    }

    public bool IsSatisfiedBy(TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return _compiled.Value(entity);
    }

    public BonPredicateSpecification<TEntity> And(BonPredicateSpecification<TEntity> other)
        => Combine(other, Expression.AndAlso);

    public BonPredicateSpecification<TEntity> Or(BonPredicateSpecification<TEntity> other)
        => Combine(other, Expression.OrElse);

    public BonPredicateSpecification<TEntity> Not()
        => new(Expression.Lambda<Func<TEntity, bool>>(Expression.Not(Predicate.Body), Predicate.Parameters));

    private BonPredicateSpecification<TEntity> Combine(
        BonPredicateSpecification<TEntity> other, Func<Expression, Expression, BinaryExpression> combine)
    {
        ArgumentNullException.ThrowIfNull(other);
        var parameter = Predicate.Parameters[0];
        var right = new ReplaceParameter(other.Predicate.Parameters[0], parameter).Visit(other.Predicate.Body)!;
        return new(Expression.Lambda<Func<TEntity, bool>>(combine(Predicate.Body, right), parameter));
    }

    private sealed class ReplaceParameter(ParameterExpression original, ParameterExpression replacement) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
            => node == original ? replacement : base.VisitParameter(node);
    }
}
