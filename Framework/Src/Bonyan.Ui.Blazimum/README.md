# Bonyan Blazimum administration shell

`Bonyan.Ui.Blazimum` provides the shared administration layout and recursively rendered sidebar.
`Bonyan.Ui.Blazimum.Contracts` contains the navigation contracts so feature modules do not depend
on the shell implementation.

## Module navigation

Each loaded module can implement `IBlazimumMenuContributor`. Contributors are discovered
automatically and execute by ascending `Priority`. Stable group and item names allow multiple
modules to extend the same branch without duplicating it.

    public sealed class SampleMenuContributor : IBlazimumMenuContributor
    {
        public int Priority => 100;

        public ValueTask ConfigureMenuAsync(BlazimumMenuConfigurationContext context)
        {
            var group = context.GetOrAddGroup("Sample", "Sample module", 100);
            var parent = group.AddItem(new BlazimumMenuItem(
                "Sample.Management",
                "Management",
                icon: "bi bi-box",
                order: 10));

            parent.AddItem(new BlazimumMenuItem(
                "Sample.Management.Records",
                "Records",
                "/admin/sample/records",
                "bi bi-list",
                10)
            {
                RequiredPolicy = "Sample.Records.Read"
            });

            return ValueTask.CompletedTask;
        }
    }

The shell can work through automatic discovery alone. Registering it explicitly enables host-level
branding and final menu customization:

    services.AddBlazimumAdmin(options =>
    {
        options.ProductName = "Organization Admin";
        options.OrganizationName = "Contoso";
        options.ProductInitials = "OA";
    });

Use `BlazimumAdminLayout` directly on an administration page or place `BlazimumAdminShell`
inside a host-owned layout when additional header content is needed.
