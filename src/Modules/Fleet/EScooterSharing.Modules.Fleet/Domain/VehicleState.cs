namespace EScooterSharing.Modules.Fleet.Domain;

/// <summary>
/// MDS 2.0 araç durumları (ARCHITECTURE.md §5). MDS'in yazımıyla, snake_case string olarak saklanır ve
/// serileştirilir (<c>non_operational</c>). <see cref="Unknown"/> MDS'in değil, bizimdir: yeni kaydedilmiş bir
/// aracın, cihaz rapor vermeden önceki durumu. Geçişler <see cref="VehicleStateMachine"/> içinde.
/// </summary>
internal enum VehicleState
{
    Unknown,
    Available,
    Reserved,
    OnTrip,
    NonOperational,
    NonContactable,
    Removed,
}
