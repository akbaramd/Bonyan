using Bonyan.ObjectMapping;
using AutoMapper;
using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.AutoMapper.Tests;

public sealed class MappingTests
{
    [Fact]
    public async Task ModuleDiscoversProfilesAndMapsObjects()
    {
        await using var application = new BonModularityApplication<MappingModule>(
            new ServiceCollection(), "mapping", "Mapping");
        using var scope = application.ServiceProvider.CreateScope();
        var mapper = scope.ServiceProvider.GetRequiredService<IMapper>();
        var mapped = mapper.Map<Destination>(new Source { Name = "Bonyan" });
        Assert.Equal("Bonyan", mapped.Name);
        Assert.Same(mapper.ConfigurationProvider,
            scope.ServiceProvider.GetRequiredService<IConfigurationProvider>());
        mapper.ConfigurationProvider.AssertConfigurationIsValid();
        var abstraction = scope.ServiceProvider.GetRequiredService<IBonObjectMapper>();
        Assert.Equal("Bonyan", abstraction.Map<Source, Destination>(new Source { Name = "Bonyan" }).Name);
    }

    [Fact]
    public async Task ExplicitConfiguratorRemainsSupported()
    {
        await using var application = new BonModularityApplication<MappingModule>(
            new ServiceCollection(), "configure", "Configure", context =>
            {
                context.Services.Configure<BonAutoMapperOptions>(options =>
                    options.Configurators.Add(configuration =>
                        configuration.MapperConfiguration.CreateMap<ExtraSource, ExtraDestination>()));
            });
        var mapper = application.ServiceProvider.GetRequiredService<IMapper>();
        Assert.Equal(42, mapper.Map<ExtraDestination>(new ExtraSource { Value = 42 }).Value);
    }

    [Fact]
    public async Task ExplicitObjectMapperIsNotOverwrittenByTheDefaultAdapter()
    {
        var services = new ServiceCollection();
        var custom = new CustomMapper();
        services.AddSingleton<IBonObjectMapper>(custom);
        await using var application = new BonModularityApplication<MappingModule>(services, "custom-map", "Custom mapping");
        Assert.Same(custom, application.ServiceProvider.GetRequiredService<IBonObjectMapper>());
    }

    private sealed class CustomMapper : IBonObjectMapper
    {
        public TDestination Map<TDestination>(object source) => throw new NotSupportedException();
        public TDestination Map<TSource, TDestination>(TSource source) => throw new NotSupportedException();
        public TDestination Map<TSource, TDestination>(TSource source, TDestination destination) => throw new NotSupportedException();
    }

    [DependsOn(typeof(BonAutoMapperModule))]
    public sealed class MappingModule : BonModule;
    public sealed class Source { public string Name { get; set; } = ""; }
    public sealed class Destination { public string Name { get; set; } = ""; }
    public sealed class ExtraSource { public int Value { get; set; } }
    public sealed class ExtraDestination { public int Value { get; set; } }

    public sealed class MappingProfile : Profile
    {
        public MappingProfile() => CreateMap<Source, Destination>();
    }
}
