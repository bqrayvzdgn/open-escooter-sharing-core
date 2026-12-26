using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Domain;

namespace EScooterSharing.Modules.Fleet.Tests.Domain;

[Trait("Category", "Unit")]
public sealed class RentabilityTests
{
    private const int MinBatteryPct = 20;

    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly GeoPoint Kadikoy = new(40.9903, 29.0290);

    [Theory]
    [InlineData(MinBatteryPct, true)]
    [InlineData(MinBatteryPct - 1, false)]
    public void IsRentable_DependsOnTheBatteryThreshold(int batteryPct, bool expected)
    {
        var vehicle = Located(batteryPct, isLocked: true);

        Rentability.IsRentable(VehicleReadiness.Of(vehicle), isAllocated: false, MinBatteryPct).ShouldBe(expected);
    }

    [Fact]
    public void IsRentable_WhenNoDeviceHasReportedTheLock_CountsAsLocked()
    {
        var vehicle = Located(80, isLocked: null);

        Rentability.IsRentable(VehicleReadiness.Of(vehicle), isAllocated: false, MinBatteryPct).ShouldBeTrue();
    }

    [Fact]
    public void IsRentable_WhenDeviceReportsUnlocked_IsFalse()
    {
        var vehicle = Located(80, isLocked: false);

        Rentability.IsRentable(VehicleReadiness.Of(vehicle), isAllocated: false, MinBatteryPct).ShouldBeFalse();
    }

    [Fact]
    public void IsRentable_WhenAllocated_IsFalse()
    {
        var vehicle = Located(80, isLocked: true);

        Rentability.IsRentable(VehicleReadiness.Of(vehicle), isAllocated: true, MinBatteryPct).ShouldBeFalse();
    }

    [Theory]
    [InlineData(nameof(ServiceStatus.Depot))]
    [InlineData(nameof(ServiceStatus.Maintenance))]
    [InlineData(nameof(ServiceStatus.OutOfService))]
    public void IsRentable_WhenNotInService_IsFalse(string status)
    {
        var vehicle = Located(80, isLocked: true);
        vehicle.ChangeServiceStatus(Enum.Parse<ServiceStatus>(status));

        Rentability.IsRentable(VehicleReadiness.Of(vehicle), isAllocated: false, MinBatteryPct).ShouldBeFalse();
    }

    [Fact]
    public void IsRentable_WhenLocationIsUnknown_IsFalse()
    {
        var vehicle = Vehicle.Register("KDK-0001", VehicleTypeId.New(), Now).Value;

        Rentability.IsRentable(VehicleReadiness.Of(vehicle), isAllocated: false, MinBatteryPct).ShouldBeFalse();
    }

    private static Vehicle Located(int batteryPct, bool? isLocked)
    {
        var vehicle = Vehicle.Register("KDK-0001", VehicleTypeId.New(), Now).Value;
        var fix = isLocked is { } locked ? new DeviceFix(1, 1, locked, 5) : null;
        vehicle.ReportLocation(Kadikoy, batteryPct, Now, "test", fix).IsSuccess.ShouldBeTrue();
        return vehicle;
    }
}
