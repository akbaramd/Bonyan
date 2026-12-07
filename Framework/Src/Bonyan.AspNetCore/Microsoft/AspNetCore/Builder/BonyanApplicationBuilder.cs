using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;

namespace Microsoft.AspNetCore.Builder
{
    /// <summary>
    /// Builds a modular ASP.NET Core application with Bonyan modularity.
    /// </summary>
    public class BonyanApplicationBuilder : IBonyanApplicationBuilder
    {
        private readonly IWebBonModularityApplication _modularApp;
        private readonly WebApplicationBuilder _builder;
        private int _buildStarted;

        /// <summary>
        /// Provides access to logging services.
        /// </summary>
        public ILoggingBuilder Logging => _builder.Logging;

        /// <summary>
        /// Provides access to dependency injection services.
        /// </summary>
        public IServiceCollection Services => _builder.Services;

        /// <summary>
        /// Provides access to the host configuration.
        /// </summary>
        public IHostBuilder Host => _builder.Host;

        /// <summary>
        /// Gets or sets the service information.
        /// </summary>
        public BonyanServiceInfo? ServiceInfo { get; set; }

        /// <summary>
        /// Provides access to configuration settings.
        /// </summary>
        public IConfigurationManager Configuration => _builder.Configuration;

        /// <summary>
        /// Provides access to environment-specific settings.
        /// </summary>
        public IHostEnvironment Environment => _builder.Environment;

        /// <summary>
        /// Initializes a new instance of the <see cref="BonyanApplicationBuilder"/> class.
        /// </summary>
        /// <param name="modularApp">The modular application interface for module management.</param>
        /// <param name="builder">The underlying WebApplicationBuilder instance.</param>
        public BonyanApplicationBuilder(IWebBonModularityApplication modularApp, WebApplicationBuilder builder)
        {
            _modularApp = modularApp ?? throw new ArgumentNullException(nameof(modularApp));
            _builder = builder ?? throw new ArgumentNullException(nameof(builder));
        }

        /// <summary>
        /// Builds and initializes the modular ASP.NET Core application.
        /// </summary>
        /// <param name="applicationContext">Optional action to configure the application context.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Returns a fully built and initialized WebApplication instance.</returns>
        public async Task<WebApplication> BuildAsync(
            Action<BonWebApplicationContext>? applicationContext = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Interlocked.Exchange(ref _buildStarted, 1) != 0)
                throw new InvalidOperationException("The modular web application builder can only build once.");

            WebApplication? application = null;
            try
            {
                application = _builder.Build();
                await _modularApp.InitializeModulesAsync(application.Services, cancellationToken);
                await _modularApp.InitializeApplicationAsync(application, applicationContext, cancellationToken);
            }
            catch (Exception failure)
            {
                if (_modularApp is IBonModuleShutdown shutdown)
                {
                    try { await shutdown.ShutdownModulesAsync(CancellationToken.None); }
                    catch (Exception cleanup) { failure.Data["Bonyan.ModuleShutdownError"] = cleanup; }
                }

                if (application is not null)
                {
                    try { await application.DisposeAsync(); }
                    catch (Exception cleanup) { failure.Data["Bonyan.HostDisposalError"] = cleanup; }
                }

                // Also covers host-build failure before a provider could take ownership.
                if (_modularApp is IAsyncDisposable resources)
                {
                    try { await resources.DisposeAsync(); }
                    catch (Exception cleanup) { failure.Data["Bonyan.ModuleDisposalError"] = cleanup; }
                }
                throw;
            }

            return application;
        }
    }
}
