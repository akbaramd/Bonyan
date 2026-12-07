using Bonyan.Modularity;
using Bonyan.AutoMapper;
using Bonyan.Domain;
using Bonyan.Domain.Mediator;
using Bonyan.Modularity.Abstractions;
using Bonyan.UnitOfWork;
using Bonyan.Validation;

namespace Bonyan.Application;

/// <summary>Provides the default application-service integrations.</summary>
public class BonApplicationModule : BonModule
{
    public BonApplicationModule() => DependOn(typeof(BonAutoMapperModule), typeof(BonUnitOfWorkModule),
        typeof(BonDomainModule), typeof(BonDomainMediatorModule), typeof(BonValidationModule));
}