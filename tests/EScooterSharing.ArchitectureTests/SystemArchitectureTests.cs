using System.Reflection;

namespace EScooterSharing.ArchitectureTests;

/// <summary>Runs every rule against the real system. A violation in any module fails CI.</summary>
[Trait("Category", "Unit")]
public sealed class SystemArchitectureTests
{
    [Fact]
    public void Discovery_FromApiHost_FindsBuildingBlocks()
    {
        // Guards against the other tests passing vacuously because nothing was discovered.
        var names = SystemAssemblies.Everything.Select(a => a.GetName().Name).ToList();

        names.ShouldContain("EScooterSharing.Api");
        names.ShouldContain("EScooterSharing.BuildingBlocks.Contracts");
        names.ShouldContain("EScooterSharing.BuildingBlocks.Domain");
        names.ShouldContain("EScooterSharing.BuildingBlocks.Infrastructure");
    }

    [Fact]
    public void Modules_References_OnlyBuildingBlocksAndContracts() =>
        AssertNoViolations(SystemAssemblies.ModuleImplementations, ArchitectureRules.ModuleReferencesOnlyBuildingBlocksAndContracts);

    [Fact]
    public void ModuleContracts_References_OnlyOtherContracts() =>
        AssertNoViolations(SystemAssemblies.ModuleContracts, ArchitectureRules.ContractsReferenceOnlyContracts);

    [Fact]
    public void Modules_PublicTypes_OnlyRegistrationClass() =>
        AssertNoViolations(SystemAssemblies.ModuleImplementations, ArchitectureRules.OnlyRegistrationClassIsPublic);

    [Fact]
    public void Modules_Publishing_OnlyThroughOutbox() =>
        AssertNoViolations(SystemAssemblies.ModuleImplementations, ArchitectureRules.NoDirectPublish);

    // ADR-006. Fleet owns the allocation commands; Rentals calls them, and field operations will join that set
    // when the module exists (step 12).
    private static readonly HashSet<string> AllocationOwners = new(StringComparer.Ordinal) { "Fleet" };
    private static readonly HashSet<string> AllocationCallers = new(StringComparer.Ordinal) { "Fleet", "Rentals" };
    private const string AllocationContracts = "EScooterSharing.Modules.Fleet.Contracts";

    [Fact]
    public void Modules_JoiningAnotherTransaction_OnlyFleet() =>
        AssertNoViolations(
            SystemAssemblies.ModuleImplementations,
            module => ArchitectureRules.JoinsForeignTransactionsOnlyIfAllowed(module, AllocationOwners));

    [Fact]
    public void ModuleContracts_WritingInTheCallersTransaction_OnlyFleet() =>
        AssertNoViolations(
            SystemAssemblies.ModuleContracts,
            contracts => ArchitectureRules.TransactionalContractsOnlyIfAllowed(contracts, AllocationContracts));

    [Fact]
    public void Modules_CallingTransactionalContracts_OnlyRentals() =>
        AssertNoViolations(
            SystemAssemblies.ModuleImplementations,
            module => ArchitectureRules.CallsTransactionalContractsOnlyIfAllowed(module, SystemAssemblies.ModuleContracts, AllocationCallers));

    [Fact]
    public void Monolith_Dependencies_HaveNoMqtt() =>
        AssertNoViolations(SystemAssemblies.Everything, ArchitectureRules.NoMqtt);

    [Fact]
    public void TelemetryService_References_OnlyBuildingBlocksAndOwnContracts() =>
        ArchitectureRules.ServiceReferencesOnlyBuildingBlocksAndOwnContracts(SystemAssemblies.TelemetryService, SystemAssemblies.TelemetryContractsName)
            .ShouldBeEmpty();

    [Fact]
    public void Simulator_References_OnlyTheDeviceContract() =>
        ArchitectureRules.ReferencesOnly(
                SystemAssemblies.Simulator,
                new HashSet<string>(StringComparer.Ordinal) { SystemAssemblies.TelemetryContractsName, SystemAssemblies.BuildingBlocksContractsName })
            .ShouldBeEmpty();

    [Fact]
    public void FlowViewer_References_OnlyContracts() =>
        ArchitectureRules.ReferencesOnly(
                SystemAssemblies.FlowViewer,
                SystemAssemblies.ModuleContracts.Select(a => a.GetName().Name!)
                    .Append(SystemAssemblies.TelemetryContractsName)
                    .Append(SystemAssemblies.BuildingBlocksContractsName)
                    .ToHashSet(StringComparer.Ordinal))
            .ShouldBeEmpty();

    [Fact]
    public void TelemetryContracts_References_OnlyOtherContracts() =>
        ArchitectureRules.ContractsReferenceOnlyContracts(SystemAssemblies.TelemetryContracts).ShouldBeEmpty();

    [Fact]
    public void TelemetryContracts_Dependencies_HaveNoInfrastructure() =>
        ArchitectureRules.HasNoInfrastructureDependencies(SystemAssemblies.TelemetryContracts).ShouldBeEmpty();

    [Fact]
    public void BuildingBlocks_References_HaveNoModulesOrHost() =>
        AssertNoViolations(SystemAssemblies.BuildingBlocks, ArchitectureRules.BuildingBlockIsIndependent);

    [Fact]
    public void DomainAndContractsBuildingBlocks_References_HaveNoInfrastructure() =>
        AssertNoViolations(
            SystemAssemblies.BuildingBlocks.Where(a => !a.GetName().Name!.EndsWith(".Infrastructure", StringComparison.Ordinal)),
            ArchitectureRules.HasNoInfrastructureDependencies);

    private static void AssertNoViolations(IEnumerable<Assembly> assemblies, Func<Assembly, IReadOnlyList<string>> rule)
    {
        var violations = assemblies.SelectMany(rule).ToList();
        violations.ShouldBeEmpty(string.Join(Environment.NewLine, violations));
    }
}
