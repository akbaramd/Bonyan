using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Bonyan.Modularity;

internal static class ModuleEnvironment
{
    internal static string Resolve(IHostEnvironment? host, IConfiguration? configuration)
        => host?.EnvironmentName
           ?? configuration?["DOTNET_ENVIRONMENT"]
           ?? configuration?["Environment"]
           ?? Environments.Production;
}