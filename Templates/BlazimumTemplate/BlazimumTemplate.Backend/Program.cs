using BlazimumTemplate.Backend;

// 1. Create the Modular Builder with explicit configuration [1, 9]
IBonyanApplicationBuilder builder = BonyanWebApplication.CreateModularBuilder<BlazimumTemplateBackendModule>(
    "BlazimumTemplate",
    "Blazimum Template Backend",
    options =>
    {
        // 2. Configure core infrastructure modules [2, 7]
        // For example, adding AutoMapper support for DTO transformations
        // options.AddAutoMapper(validate: true);

        // Add other cross-cutting concerns here (e.g., Swagger, Serilog) [10]
    },
    args);

// 3. Build the application asynchronously [11]
WebApplication application = await builder.BuildAsync();

// 4. Run the application [3]
await application.RunAsync();
