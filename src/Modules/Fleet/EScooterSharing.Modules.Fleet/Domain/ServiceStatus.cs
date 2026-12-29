namespace EScooterSharing.Modules.Fleet.Domain;

/// <summary>Operatörün aracı hizmete sunup sunmadığı (03 §3.1). Yalnızca Fleet değiştirir.</summary>
internal enum ServiceStatus
{
    InService,
    Depot,
    Maintenance,
    OutOfService,
}
