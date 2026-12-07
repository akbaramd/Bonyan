using BonyanTemplate.WebApi;

var builder = BonyanWebApplication.CreateModularBuilder<BonyanTemplateWebApiModule>(
    "BonyanTemplate.WebApi", "Bonyan Template WebApi", args);

var app = await builder.BuildAsync();
await app.RunAsync();
