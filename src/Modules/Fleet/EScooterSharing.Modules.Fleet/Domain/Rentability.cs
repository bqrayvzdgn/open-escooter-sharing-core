namespace EScooterSharing.Modules.Fleet.Domain;

/// <summary>
/// Bir aracın kiralanabilirliğini belirleyen parçaları. Konumun kendisi dışarıda bırakılır: nerede olduğu önemli
/// değil, bir konumun var olması yeterli.
/// </summary>
internal sealed record VehicleReadiness(ServiceStatus ServiceStatus, bool? IsLocked, int? BatteryPct, bool HasLocation)
{
    public static VehicleReadiness Of(Vehicle vehicle)
    {
        ArgumentNullException.ThrowIfNull(vehicle);
        return new(vehicle.ServiceStatus, vehicle.IsLocked, vehicle.BatteryPct, vehicle.LastLocation is not null);
    }
}

/// <summary>
/// Bir araç sürücüye verilebilir mi (03 §3.1): hizmette, tahsis edilmemiş, kilitli, şarjı yeterli ve konumu
/// biliniyor. Bölge kurallarını sürüş başlarken Rentals kontrol eder. Bağlantı takibi MVP'de yok, bu yüzden
/// her araç çevrimiçi sayılır.
/// </summary>
internal static class Rentability
{
    /// <summary>
    /// Aracın sürücülere gösterilip istenebileceğini söyler. Birinin tuttuğu araç <c>available</c> durumunda değildir
    /// (tahsis komutları durumunu değiştirir), bu yüzden burada tahsis kaydı okumaya gerek yoktur.
    /// </summary>
    public static bool IsOffered(VehicleState state, VehicleReadiness vehicle, int minBatteryPct) =>
        state == VehicleState.Available && IsRentable(vehicle, isAllocated: false, minBatteryPct);

    public static bool IsRentable(VehicleReadiness vehicle, bool isAllocated, int minBatteryPct)
    {
        ArgumentNullException.ThrowIfNull(vehicle);

        // IsLocked, cihaz bildirene kadar null'dur (seed araçları): yalnızca bildirilmiş "kilit açık" engel olur.
        return !isAllocated
            && vehicle.ServiceStatus == ServiceStatus.InService
            && vehicle.IsLocked != false
            && vehicle.BatteryPct >= minBatteryPct
            && vehicle.HasLocation;
    }
}
