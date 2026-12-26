namespace EScooterSharing.Modules.Fleet.Domain;

/// <summary>Whether the operator offers the vehicle at all (03 §3.1). Only Fleet changes it.</summary>
internal enum ServiceStatus
{
    InService,
    Depot,
    Maintenance,
    OutOfService,
}
