using System.Reflection;
using EScooterSharing.Modules.Alpha;
using EScooterSharing.Modules.Beta;
using EScooterSharing.Modules.Beta.Contracts;

namespace EScooterSharing.ArchitectureTests;

/// <summary>
/// Proves the rules are not toothless: the fixture module Alpha breaks each rule on purpose and must be
/// reported; Beta follows the rules and must pass (tests/ArchitectureFixtures).
/// </summary>
[Trait("Category", "Unit")]
public sealed class RuleSelfTests
{
    private static readonly Assembly Alpha = typeof(AlphaModule).Assembly;
    private static readonly Assembly Beta = typeof(BetaModule).Assembly;
    private static readonly Assembly BetaContracts = typeof(BetaThingHappened).Assembly;

    [Fact]
    public void ModuleReferences_WhenReferencingAnotherModuleImplementation_ReportsViolation()
    {
        var violations = ArchitectureRules.ModuleReferencesOnlyBuildingBlocksAndContracts(Alpha);

        violations.ShouldHaveSingleItem().ShouldContain("EScooterSharing.Modules.Beta");
    }

    [Fact]
    public void ModuleReferences_WhenOnlyContractsAndBuildingBlocks_ReportsNothing()
    {
        ArchitectureRules.ModuleReferencesOnlyBuildingBlocksAndContracts(Beta).ShouldBeEmpty();
    }

    [Fact]
    public void PublicTypes_WhenModuleLeaksPublicType_ReportsViolation()
    {
        var violations = ArchitectureRules.OnlyRegistrationClassIsPublic(Alpha);

        violations.ShouldHaveSingleItem().ShouldContain(nameof(AlphaLeakedService));
    }

    [Fact]
    public void PublicTypes_WhenOnlyRegistrationClassIsPublic_ReportsNothing()
    {
        ArchitectureRules.OnlyRegistrationClassIsPublic(Beta).ShouldBeEmpty();
    }

    [Fact]
    public void NoDirectPublish_WhenHandlerUsesPublishEndpoint_ReportsViolation()
    {
        var violations = ArchitectureRules.NoDirectPublish(Alpha);

        violations.ShouldHaveSingleItem().ShouldContain("AlphaHandler");
    }

    [Fact]
    public void NoDirectPublish_WhenModuleDoesNotPublish_ReportsNothing()
    {
        ArchitectureRules.NoDirectPublish(Beta).ShouldBeEmpty();
    }

    [Fact]
    public void ForeignTransaction_WhenModuleIsNotAllowedToJoin_ReportsViolation()
    {
        var violations = ArchitectureRules.JoinsForeignTransactionsOnlyIfAllowed(Alpha, new HashSet<string>(StringComparer.Ordinal));

        violations.ShouldHaveSingleItem().ShouldContain("AlphaTransactionJoiner");
    }

    [Fact]
    public void ForeignTransaction_WhenModuleIsAllowedOrDoesNotJoin_ReportsNothing()
    {
        ArchitectureRules.JoinsForeignTransactionsOnlyIfAllowed(Alpha, new HashSet<string>(StringComparer.Ordinal) { "Alpha" }).ShouldBeEmpty();
        ArchitectureRules.JoinsForeignTransactionsOnlyIfAllowed(Beta, new HashSet<string>(StringComparer.Ordinal)).ShouldBeEmpty();
    }

    [Fact]
    public void TransactionalContract_WhenDeclaredOutsideTheAllowedContracts_ReportsViolation()
    {
        var violations = ArchitectureRules.TransactionalContractsOnlyIfAllowed(BetaContracts, "EScooterSharing.Modules.Fleet.Contracts");

        violations.ShouldHaveSingleItem().ShouldContain(nameof(IBetaAllocationApi));
    }

    [Fact]
    public void TransactionalContract_WhenCalledByAModuleOutsideTheAllowList_ReportsViolation()
    {
        var violations = ArchitectureRules.CallsTransactionalContractsOnlyIfAllowed(
            Alpha, [BetaContracts], new HashSet<string>(StringComparer.Ordinal));

        violations.ShouldHaveSingleItem().ShouldContain("AlphaAllocator");
    }

    [Fact]
    public void TransactionalContract_WhenCalledByAnAllowedModule_ReportsNothing() =>
        ArchitectureRules.CallsTransactionalContractsOnlyIfAllowed(Alpha, [BetaContracts], new HashSet<string>(StringComparer.Ordinal) { "Alpha" })
            .ShouldBeEmpty();

    [Fact]
    public void ContractsReferences_WhenOnlyBuildingBlocksContracts_ReportsNothing()
    {
        ArchitectureRules.ContractsReferenceOnlyContracts(BetaContracts).ShouldBeEmpty();
    }

    [Fact]
    public void ContractsReferences_WhenReferencingImplementation_ReportsViolation()
    {
        // Alpha references Beta's implementation; as a contracts project that would be forbidden.
        ArchitectureRules.ContractsReferenceOnlyContracts(Alpha).ShouldContain(v => v.Contains("EScooterSharing.Modules.Beta", StringComparison.Ordinal));
    }

    [Fact]
    public void ServiceReferences_WhenReferencingAModule_ReportsViolation()
    {
        // Alpha references the Beta module; for the Telemetry service any monolith reference is forbidden.
        var violations = ArchitectureRules.ServiceReferencesOnlyBuildingBlocksAndOwnContracts(Alpha, "EScooterSharing.Modules.Alpha.Contracts");

        violations.ShouldContain(v => v.Contains("EScooterSharing.Modules.Beta", StringComparison.Ordinal));
    }

    [Fact]
    public void ServiceReferences_WhenReferencingAnotherModulesContracts_ReportsViolation()
    {
        // Beta references only BuildingBlocks and Beta.Contracts: fine for a module, but a service may not use them.
        var violations = ArchitectureRules.ServiceReferencesOnlyBuildingBlocksAndOwnContracts(Beta, "EScooterSharing.Telemetry.Contracts");

        violations.ShouldHaveSingleItem().ShouldContain("EScooterSharing.Modules.Beta.Contracts");
    }

    [Fact]
    public void ReferencesOnly_WhenReferencingAnythingOutsideTheAllowList_ReportsViolation()
    {
        // Allow only Beta's own contracts: its BuildingBlocks references must then be reported.
        var violations = ArchitectureRules.ReferencesOnly(Beta, new HashSet<string>(StringComparer.Ordinal) { "EScooterSharing.Modules.Beta.Contracts" });

        violations.ShouldNotBeEmpty();
        violations.ShouldAllBe(v => v.Contains("EScooterSharing.BuildingBlocks.", StringComparison.Ordinal));
    }

    [Fact]
    public void ReferencesOnly_WhenEveryReferenceIsAllowed_ReportsNothing() =>
        ArchitectureRules.ReferencesOnly(BetaContracts, new HashSet<string>(StringComparer.Ordinal) { "EScooterSharing.BuildingBlocks.Contracts" })
            .ShouldBeEmpty();

    [Fact]
    public void InfrastructureDependencies_WhenAssemblyUsesEfAndMassTransit_ReportsViolation()
    {
        var infrastructure = typeof(BuildingBlocks.Infrastructure.Persistence.ModuleDbContext).Assembly;

        ArchitectureRules.HasNoInfrastructureDependencies(infrastructure).ShouldNotBeEmpty();
    }
}
