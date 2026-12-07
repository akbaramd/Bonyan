using AutoMapper;
using Bonyan.ObjectMapping;

namespace Bonyan.AutoMapper;

internal sealed class AutoMapperObjectMapper(IMapper mapper) : IBonObjectMapper
{
    public TDestination Map<TDestination>(object source) => mapper.Map<TDestination>(source);
    public TDestination Map<TSource, TDestination>(TSource source) => mapper.Map<TSource, TDestination>(source);
    public TDestination Map<TSource, TDestination>(TSource source, TDestination destination) => mapper.Map(source, destination);
}
