using EScooterSharing.BuildingBlocks.Domain;
using EScooterSharing.Modules.Fleet.Contracts;

namespace EScooterSharing.Modules.Fleet.Domain;

/// <summary>GBFS <c>form_factor</c>; kapsamda yalnızca ayakta kullanılan scooter'lar var.</summary>
internal enum VehicleFormFactor
{
    ScooterStanding,
}

/// <summary>GBFS <c>propulsion_type</c>; kapsamda yalnızca elektrikli var.</summary>
internal enum VehiclePropulsion
{
    Electric,
}

/// <summary>
/// GBFS <c>vehicle_types.json</c> kaydına göre modellenen bir araç türü. Bölge kuralları ve fiyat planları tip
/// bazında uygulanır; "scooter'lar parkta süremez" demeyi mümkün kılan şey tiptir.
/// </summary>
internal sealed class VehicleType : AggregateRoot<VehicleTypeId>
{
    /// <summary>Aynı zamanda veritabanı sütununun genişliği.</summary>
    public const int MaxCodeLength = 32;

    private VehicleType(VehicleTypeId id, string code, VehicleFormFactor formFactor, VehiclePropulsion propulsion, int maxRangeM)
        : base(id)
    {
        Code = code;
        FormFactor = formFactor;
        Propulsion = propulsion;
        MaxRangeM = maxRangeM;
    }

    public string Code { get; private set; }

    public VehicleFormFactor FormFactor { get; private set; }

    public VehiclePropulsion Propulsion { get; private set; }

    /// <summary>Tam şarjlı bir aracın gidebileceği mesafe (GBFS <c>max_range_meters</c>).</summary>
    public int MaxRangeM { get; private set; }

    public static string NormalizeCode(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return code.Trim().ToLowerInvariant();
    }

    public static Result<VehicleType> Create(string code, VehicleFormFactor formFactor, VehiclePropulsion propulsion, int maxRangeM)
    {
        var normalizedCode = NormalizeCode(code ?? string.Empty);
        if (!IsValidCode(normalizedCode))
        {
            return FleetErrors.InvalidVehicleTypeCode;
        }

        if (maxRangeM <= 0)
        {
            return FleetErrors.InvalidMaxRange;
        }

        return new VehicleType(VehicleTypeId.New(), normalizedCode, formFactor, propulsion, maxRangeM);
    }

    private static bool IsValidCode(string code) =>
        code.Length is > 0 and <= MaxCodeLength
        && code.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '_' or '-');
}
