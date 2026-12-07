namespace Bonyan.UnitOfWork;

internal static class EfCoreUnitOfWorkTenantGuard
{
    private const string Key = "Bonyan.EntityFrameworkCore.TenantBinding";
    private sealed record Binding(Guid? TenantId);

    public static void BindOrValidate(IBonUnitOfWork unitOfWork, Guid? tenantId)
    {
        lock (unitOfWork.Items)
        {
            if (!unitOfWork.Items.TryGetValue(Key, out var item))
            {
                unitOfWork.Items.Add(Key, new Binding(tenantId));
                return;
            }

            if (item is Binding binding && binding.TenantId == tenantId) return;
        }

        var failure = new InvalidOperationException("Tenant changed inside an existing unit of work. Open a requires-new scope.");
        unitOfWork.MarkRollbackOnly(failure);
        throw failure;
    }
}
