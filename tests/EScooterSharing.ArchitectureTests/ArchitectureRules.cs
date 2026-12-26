using System.Data.Common;
using System.Reflection;
using NetArchTest.Rules;

namespace EScooterSharing.ArchitectureTests;

/// <summary>
/// The module boundary rules from CLAUDE.md / ARCHITECTURE.md §4. Each rule returns the list of
/// violations (empty = OK) so it can be run both against the real system and against the deliberately
/// broken fixture modules.
/// </summary>
internal static class ArchitectureRules
{
    private const string Root = "EScooterSharing.";
    private const string BuildingBlocks = "EScooterSharing.BuildingBlocks.";
    private const string ContractsSuffix = ".Contracts";
    private const string SharedTransactionExtensionsType =
        "EScooterSharing.BuildingBlocks.Infrastructure.Persistence.SharedTransactionExtensions";

    /// <summary>Broker APIs that would bypass the Outbox (ConsumeContext.Publish is declared on IPublishEndpoint).</summary>
    private static readonly string[] DirectPublishTypes =
    [
        "MassTransit.IPublishEndpoint",
        "MassTransit.ISendEndpointProvider",
        "MassTransit.ISendEndpoint",
        "MassTransit.IBus",
    ];

    /// <summary>A module implementation may reference only BuildingBlocks and <c>.Contracts</c> projects.</summary>
    public static IReadOnlyList<string> ModuleReferencesOnlyBuildingBlocksAndContracts(Assembly module) =>
        EScooterSharingReferences(module)
            .Where(name => !name.StartsWith(BuildingBlocks, StringComparison.Ordinal) && !name.EndsWith(ContractsSuffix, StringComparison.Ordinal))
            .Select(name => $"{module.GetName().Name} references module implementation {name}")
            .ToList();

    /// <summary>
    /// The Telemetry service is a separate deployable: it may reference BuildingBlocks and its own
    /// <c>Telemetry.Contracts</c>, never a monolith project (not even another module's contracts). Events from the
    /// monolith are received through local copies that carry the publisher's message name (K22).
    /// </summary>
    public static IReadOnlyList<string> ServiceReferencesOnlyBuildingBlocksAndOwnContracts(Assembly service, string ownContracts) =>
        EScooterSharingReferences(service)
            .Where(name => !name.StartsWith(BuildingBlocks, StringComparison.Ordinal) && name != ownContracts)
            .Select(name => $"{service.GetName().Name} references monolith project {name}")
            .ToList();

    /// <summary>
    /// The simulator stands in for device firmware, so it may know only the device contract (topics, payloads,
    /// credential derivation): every EScooterSharing reference outside <paramref name="allowed"/> is a violation.
    /// </summary>
    public static IReadOnlyList<string> ReferencesOnly(Assembly assembly, IReadOnlySet<string> allowed) =>
        EScooterSharingReferences(assembly)
            .Where(name => !allowed.Contains(name))
            .Select(name => $"{assembly.GetName().Name} references {name}")
            .ToList();

    /// <summary>A <c>.Contracts</c> project is a leaf: only BuildingBlocks.Contracts and other contracts.</summary>
    public static IReadOnlyList<string> ContractsReferenceOnlyContracts(Assembly contracts) =>
        EScooterSharingReferences(contracts)
            .Where(name => !name.EndsWith(ContractsSuffix, StringComparison.Ordinal))
            .Select(name => $"{contracts.GetName().Name} references {name}")
            .ToList();

    /// <summary>Inside a module everything is internal except the registration class (<c>FleetModule</c>).</summary>
    public static IReadOnlyList<string> OnlyRegistrationClassIsPublic(Assembly module)
    {
        var expected = ModuleName(module) + "Module";
        return module.GetExportedTypes()
            .Where(t => t.Name != expected)
            .Select(t => $"{t.FullName} is public; only {expected} may be")
            .ToList();
    }

    /// <summary>Events leave a module only through the Outbox; no direct Publish/Send.</summary>
    public static IReadOnlyList<string> NoDirectPublish(Assembly module)
    {
        var result = Types.InAssembly(module).ShouldNot().HaveDependencyOnAny(DirectPublishTypes).GetResult();
        return result.IsSuccessful
            ? []
            : result.FailingTypeNames.Select(t => $"{t} publishes/sends directly instead of via the Outbox").ToList();
    }

    /// <summary>
    /// ADR-006: joining another module's transaction is the one exception to "writes go through events". Only the
    /// module that owns the allocation commands may move its <c>DbContext</c> onto a caller's transaction.
    /// </summary>
    public static IReadOnlyList<string> JoinsForeignTransactionsOnlyIfAllowed(Assembly module, IReadOnlySet<string> allowedModules) =>
        allowedModules.Contains(ModuleName(module))
            ? []
            : DependingOn(module, [SharedTransactionExtensionsType], "joins another module's transaction (ADR-006)");

    /// <summary>ADR-006: only the allowed contracts may offer a method that writes in the caller's transaction.</summary>
    public static IReadOnlyList<string> TransactionalContractsOnlyIfAllowed(Assembly contracts, string allowedContracts) =>
        contracts.GetName().Name == allowedContracts
            ? []
            : TransactionalTypes(contracts).Select(t => $"{t.FullName} takes a DbTransaction; only {allowedContracts} may (ADR-006)").ToList();

    /// <summary>ADR-006: only the allowed modules may call a contract that writes in their transaction.</summary>
    public static IReadOnlyList<string> CallsTransactionalContractsOnlyIfAllowed(
        Assembly module, IEnumerable<Assembly> contracts, IReadOnlySet<string> allowedModules)
    {
        var types = contracts.SelectMany(TransactionalTypes).Select(t => t.FullName!).ToArray();
        return allowedModules.Contains(ModuleName(module)) || types.Length == 0
            ? []
            : DependingOn(module, types, "uses a contract that writes in the caller's transaction (ADR-006)");
    }

    /// <summary>The monolith never talks MQTT; device commands go through <c>DeviceCommandRequested</c>.</summary>
    public static IReadOnlyList<string> NoMqtt(Assembly assembly) =>
        assembly.GetReferencedAssemblies()
            .Where(a => a.Name?.StartsWith("MQTTnet", StringComparison.OrdinalIgnoreCase) == true)
            .Select(a => $"{assembly.GetName().Name} references {a.Name}")
            .ToList();

    /// <summary>BuildingBlocks know nothing about modules or the host.</summary>
    public static IReadOnlyList<string> BuildingBlockIsIndependent(Assembly buildingBlock) =>
        EScooterSharingReferences(buildingBlock)
            .Where(name => !name.StartsWith(BuildingBlocks, StringComparison.Ordinal))
            .Select(name => $"{buildingBlock.GetName().Name} references {name}")
            .ToList();

    /// <summary>Domain/Contracts building blocks stay persistence- and transport-free.</summary>
    public static IReadOnlyList<string> HasNoInfrastructureDependencies(Assembly assembly)
    {
        string[] forbidden = ["Microsoft.EntityFrameworkCore", "Npgsql", "MassTransit", "Microsoft.AspNetCore", "StackExchange.Redis", "MQTTnet"];
        return assembly.GetReferencedAssemblies()
            .Where(a => forbidden.Any(f => a.Name?.StartsWith(f, StringComparison.Ordinal) == true))
            .Select(a => $"{assembly.GetName().Name} references {a.Name}")
            .ToList();
    }

    private static IEnumerable<Type> TransactionalTypes(Assembly contracts) =>
        contracts.GetExportedTypes()
            .Where(t => t.GetMethods().Any(m => m.GetParameters().Any(p => typeof(DbTransaction).IsAssignableFrom(p.ParameterType))));

    private static List<string> DependingOn(Assembly module, string[] types, string violation)
    {
        var result = Types.InAssembly(module).ShouldNot().HaveDependencyOnAny(types).GetResult();
        return result.IsSuccessful ? [] : result.FailingTypeNames.Select(t => $"{t} {violation}").ToList();
    }

    /// <summary><c>EScooterSharing.Modules.Fleet</c> → <c>Fleet</c>.</summary>
    public static string ModuleName(Assembly module)
    {
        var name = module.GetName().Name!;
        return name[(name.LastIndexOf('.') + 1)..];
    }

    private static IEnumerable<string> EScooterSharingReferences(Assembly assembly) =>
        assembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(name => name.StartsWith(Root, StringComparison.Ordinal));
}
