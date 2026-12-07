using Autofac;
using Autofac.Extensions.DependencyInjection;
using Bonyan.Core;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.Autofac;

/// <summary>
/// A factory for creating a <see cref="T:ContainerBuilder" /> and an <see cref="T:System.IServiceProvider" />.
/// </summary>
public class AbpAutofacServiceProviderFactory : IServiceProviderFactory<ContainerBuilder>
{

    private readonly ContainerBuilder _builder;


    public AbpAutofacServiceProviderFactory(ContainerBuilder builder)
    {
        _builder = builder ?? throw new ArgumentNullException(nameof(builder));
    }

    /// <summary>
    /// Creates a container builder from an <see cref="T:Microsoft.Extensions.DependencyInjection.IServiceCollection" />.
    /// </summary>
    /// <param name="services">The collection of services</param>
    /// <returns>A container builder that can be used to create an <see cref="T:System.IServiceProvider" />.</returns>
    public ContainerBuilder CreateBuilder(IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        _builder.Populate(services);

        return _builder;
    }

    public IServiceProvider CreateServiceProvider(ContainerBuilder containerBuilder)
    {
        Check.NotNull(containerBuilder, nameof(containerBuilder));

        return new AutofacServiceProvider(containerBuilder.Build());
    }
}