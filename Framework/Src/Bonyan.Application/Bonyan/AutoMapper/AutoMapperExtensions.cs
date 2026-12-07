using System.Linq.Expressions;
using AutoMapper;
using Bonyan.Domain.ValueObjects;

namespace Bonyan.AutoMapper;

public static class AutoMapperExtensions
{
    public static IMappingExpression<TSource, TDestination> MapBusinessId<TSource, TDestination, TBusinessId, TKey>(
        this IMappingExpression<TSource, TDestination> mappingExpression,
        Expression<Func<TSource, BonBusinessId<TBusinessId, TKey>>> sourceMember,
        Expression<Func<TDestination, TKey>> destinationMember)
        where TBusinessId : BonBusinessId<TBusinessId, TKey>, new()
    {
        var valueProperty = Expression.Property(sourceMember.Body, nameof(BonBusinessId<TBusinessId, TKey>.Value));
        var lambda = Expression.Lambda<Func<TSource, TKey>>(valueProperty, sourceMember.Parameters);
        mappingExpression.ForMember(destinationMember, opt => opt.MapFrom(lambda));

        return mappingExpression;
    }

    public static IMappingExpression<TDestination, TSource> MapBusinessIdReverse<TDestination, TSource, TBusinessId, TKey>(
        this IMappingExpression<TDestination, TSource> mappingExpression,
        Expression<Func<TDestination, TKey>> sourceMember,
        Expression<Func<TSource, BonBusinessId<TBusinessId, TKey>>> destinationMember)
        where TBusinessId : BonBusinessId<TBusinessId, TKey>, new()
    {
        var fromValueMethod = typeof(BonBusinessId<TBusinessId, TKey>).GetMethod(nameof(BonBusinessId<TBusinessId, TKey>.FromValue), [typeof(TKey)]);
        var newBusinessIdExpr = Expression.Call(fromValueMethod!, sourceMember.Body);
        var lambda = Expression.Lambda<Func<TDestination, BonBusinessId<TBusinessId, TKey>>>(newBusinessIdExpr, sourceMember.Parameters);
        mappingExpression.ForMember(destinationMember, opt => opt.MapFrom(lambda));

        return mappingExpression;
    }
}
