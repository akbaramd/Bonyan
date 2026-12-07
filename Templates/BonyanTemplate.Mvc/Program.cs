using BonyanTemplate.Mvc;

var builder = BonyanWebApplication.CreateModularBuilder<BonyanTemplateMvcModule>(
    "BonyanTemplate.Mvc", "Bonyan Template Mvc", args);

var app = await builder.BuildAsync();
await app.RunAsync();
