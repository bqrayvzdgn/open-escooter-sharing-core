using Microsoft.EntityFrameworkCore;
using EScooterSharing.BuildingBlocks.Infrastructure.Persistence;
using EScooterSharing.Modules.Billing.Domain;

namespace EScooterSharing.Modules.Billing.Infrastructure;

internal sealed class BillingDbContext(DbContextOptions<BillingDbContext> options) : ModuleDbContext(options)
{
    public override string Schema => "billing";

    public DbSet<PricingPlan> PricingPlans => Set<PricingPlan>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<PaymentMethod> PaymentMethods => Set<PaymentMethod>();

    public DbSet<Payment> Payments => Set<Payment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BillingDbContext).Assembly, t => t.Namespace == typeof(BillingDbContext).Namespace);
    }
}
