using System.Data.Common;

namespace EScooterSharing.Modules.Fleet.Contracts;

/// <summary>
/// Bir aracın kime ait olduğunu söyleyen komutlar (ADR-006). "Modüller birbirini yalnızca event'lerle değiştirir"
/// kuralının tek istisnası: her çağrı, çağıranın <see cref="DbTransaction"/>'ı içinde yazar; böylece tahsis ve onu
/// tutan kayıt (bir kiralama) birlikte commit edilir ya da birlikte geri alınır. Yalnızca mimari testlerde adı geçen modüller çağırabilir.
/// </summary>
public interface IFleetAllocationApi
{
    /// <summary>
    /// Kiralanabilir bir aracı <c>reserved</c> aşamasında <paramref name="owner"/>'a verir. Araç satırı transaction
    /// bitene kadar kilitli kalır, bu yüzden transaction'ı kısa tut.
    /// </summary>
    Task<AllocationResult> AllocateAsync(VehicleId vehicleId, AllocationOwner owner, DbTransaction transaction, CancellationToken cancellationToken);

    /// <summary>
    /// Sahibin tahsisini <c>on_trip</c> durumuna geçirir. Araç bu sahipte değilse false; sahipteyse true döner,
    /// yolculuk zaten başlamış olsa bile.
    /// </summary>
    Task<bool> StartTripAsync(VehicleId vehicleId, AllocationOwner owner, DbTransaction transaction, CancellationToken cancellationToken);

    /// <summary>Sahibin tahsisini bitirir. Sahibin tutmadığı bir şeyi bırakmak hiçbir şeyi değiştirmez.</summary>
    Task ReleaseAsync(VehicleId vehicleId, AllocationOwner owner, DbTransaction transaction, CancellationToken cancellationToken);
}

/// <summary>Bir aracı ne tür bir kaydın tuttuğu. Saha görevleri 12. adımda eklenecek.</summary>
public enum AllocationOwnerKind
{
    Rental,
}

/// <summary>Aracın tahsis edildiği kayıt, örneğin bir kiralama.</summary>
public sealed record AllocationOwner(AllocationOwnerKind Kind, Guid Id)
{
    public static AllocationOwner Rental(Guid rentalId) => new(AllocationOwnerKind.Rental, rentalId);
}

/// <summary><see cref="IFleetAllocationApi.AllocateAsync"/> çağrısının cevabı.</summary>
public enum AllocationResult
{
    Allocated,

    /// <summary>Bu sahip aracı zaten tutuyor: tekrarlanan bir istek, hata değil.</summary>
    AlreadyHeld,

    VehicleNotFound,

    /// <summary>Hizmet dışı, kilidi açık, bataryası düşük ya da konumu bilinmiyor.</summary>
    NotRentable,

    HeldByAnother,
}
