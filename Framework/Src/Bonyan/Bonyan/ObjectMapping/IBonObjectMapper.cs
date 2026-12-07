namespace Bonyan.ObjectMapping;

/// <summary>Maps objects without exposing a particular mapping engine.</summary>
public interface IBonObjectMapper
{
    TDestination Map<TDestination>(object source);
    TDestination Map<TSource, TDestination>(TSource source);
    TDestination Map<TSource, TDestination>(TSource source, TDestination destination);
}
