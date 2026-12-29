namespace EScooterSharing.Modules.Fleet.Domain;

/// <summary>
/// Bir durum değişikliğine yol açan MDS 2.0 <c>event_type</c> değeri: <c>vehicle_state_history</c> içinde "ne"nin
/// yanındaki "neden". Yalnızca ARCHITECTURE.md §5'in kullandığı alt küme; MDS spesifikasyonundaki yazımla
/// snake_case string olarak saklanır (<c>trip_start</c>).
/// </summary>
internal enum VehicleEventType
{
    Located,
    ProviderDropOff,
    ReservationStart,
    ReservationCancel,
    TripStart,
    TripEnd,
    BatteryLow,
    Maintenance,
    OffHours,
    BatteryCharged,
    OnHours,
    MaintenancePickUp,
    RebalancePickUp,
    CommsLost,
    CommsRestored,
}
