using System.Collections.Frozen;

namespace EScooterSharing.Modules.Fleet.Domain;

/// <summary>
/// ARCHITECTURE.md §5'teki MDS geçiş tablosunun veri hâli: (şu anki durum, event) → sonraki durum. Tek bir tabloda
/// tutmak, diyagramla kodun satır satır karşılaştırılabilmesini ve testlerin tabloda <em>olmayan</em> her çifti
/// tek tek gezebilmesini sağlar.
/// </summary>
/// <remarks>
/// <see cref="VehicleEventType.CommsLost"/> ve <see cref="VehicleEventType.CommsRestored"/> tabloda yok:
/// hedefleri araca bağlı (bağlantı kopmadan önceki durum), bu yüzden onları <see cref="Vehicle"/>
/// kendisi işler.
/// </remarks>
internal static class VehicleStateMachine
{
    public static readonly FrozenDictionary<(VehicleState From, VehicleEventType Event), VehicleState> Transitions =
        new Dictionary<(VehicleState, VehicleEventType), VehicleState>
        {
            [(VehicleState.Unknown, VehicleEventType.Located)] = VehicleState.Available,
            [(VehicleState.Unknown, VehicleEventType.ProviderDropOff)] = VehicleState.Available,
            [(VehicleState.Removed, VehicleEventType.ProviderDropOff)] = VehicleState.Available,

            [(VehicleState.Available, VehicleEventType.ReservationStart)] = VehicleState.Reserved,
            [(VehicleState.Reserved, VehicleEventType.ReservationCancel)] = VehicleState.Available,
            [(VehicleState.Reserved, VehicleEventType.TripStart)] = VehicleState.OnTrip,
            [(VehicleState.OnTrip, VehicleEventType.TripEnd)] = VehicleState.Available,

            [(VehicleState.Available, VehicleEventType.BatteryLow)] = VehicleState.NonOperational,
            [(VehicleState.Available, VehicleEventType.Maintenance)] = VehicleState.NonOperational,
            [(VehicleState.Available, VehicleEventType.OffHours)] = VehicleState.NonOperational,
            [(VehicleState.NonOperational, VehicleEventType.BatteryCharged)] = VehicleState.Available,
            [(VehicleState.NonOperational, VehicleEventType.OnHours)] = VehicleState.Available,

            [(VehicleState.Available, VehicleEventType.MaintenancePickUp)] = VehicleState.Removed,
            [(VehicleState.Available, VehicleEventType.RebalancePickUp)] = VehicleState.Removed,
            [(VehicleState.NonOperational, VehicleEventType.MaintenancePickUp)] = VehicleState.Removed,
        }.ToFrozenDictionary();

    /// <summary>Bağlantı kopunca <c>non_contactable</c> durumuna geçen (bağlantı gelince geri dönülen) durumlar.</summary>
    public static readonly FrozenSet<VehicleState> CommsLossStates =
        new[] { VehicleState.Available, VehicleState.Reserved, VehicleState.NonOperational }.ToFrozenSet();
}
