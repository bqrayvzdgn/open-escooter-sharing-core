using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.BuildingBlocks.Domain;
using EScooterSharing.Modules.Fleet.Contracts;

namespace EScooterSharing.Modules.Fleet.Domain;

internal sealed record VehicleRegisteredDomainEvent(VehicleId VehicleId, VehicleTypeId VehicleTypeId, DateTimeOffset OccurredAt) : IDomainEvent;

internal sealed record VehicleStateChangedDomainEvent(
    VehicleId VehicleId,
    VehicleState From,
    VehicleState To,
    VehicleEventType EventType,
    DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>Cihazın bir konumla birlikte kendisi hakkında söyledikleri.</summary>
/// <param name="Epoch">Açılış sayacı; <paramref name="Seq"/> ile birlikte cihazın raporlarını sıralar.</param>
/// <param name="Seq">Tek bir açılış içindeki mesaj sayacı.</param>
internal sealed record DeviceFix(long Epoch, long Seq, bool IsLocked, double AccuracyM);

/// <summary>
/// Filodaki bir scooter. <see cref="Code"/> aracın üstüne basılı, insanın okuyabildiği etikettir (<c>KDK-0001</c>);
/// diğer modüllerin sakladığı ise <see cref="Entity{TId}.Id"/>'dir.
/// </summary>
internal sealed class Vehicle : AggregateRoot<VehicleId>
{
    /// <summary>Aynı zamanda veritabanı sütununun genişliği.</summary>
    public const int MaxCodeLength = 16;

    // Yalnızca yeni satır eklenir; EF bunları kayıtta ekler. Geçmiş, araçla birlikte asla yüklenmez.
    private readonly List<VehicleStateTransition> _stateHistory = [];

    private Vehicle(VehicleId id, string code, VehicleTypeId vehicleTypeId, VehicleState state, DateTimeOffset registeredAt)
        : base(id)
    {
        Code = code;
        VehicleTypeId = vehicleTypeId;
        State = state;
        RegisteredAt = registeredAt;
    }

    public string Code { get; private set; }

    public VehicleTypeId VehicleTypeId { get; private set; }

    public VehicleState State { get; private set; }

    public ServiceStatus ServiceStatus { get; private set; } = ServiceStatus.InService;

    public DateTimeOffset RegisteredAt { get; private set; }

    /// <summary>Şu anki <see cref="State"/>'e yol açan MDS event'i; ilk geçişe kadar <c>null</c>.</summary>
    public VehicleEventType? LastEventType { get; private set; }

    /// <summary><see cref="VehicleEventType.CommsRestored"/> gelince dönülecek durum; yalnızca <c>non_contactable</c> iken dolu.</summary>
    public VehicleState? StateBeforeCommsLost { get; private set; }

    /// <summary>
    /// <see cref="State"/>'ten ayrı tutulur, çünkü yolculuktaki bir araç bağlantısı kopsa da <c>on_trip</c> kalır
    /// (ARCHITECTURE.md §5): yolculuk sürer, yalnızca bu bayrak <c>false</c> olur.
    /// </summary>
    public bool IsContactable { get; private set; } = true;

    public DateTimeOffset? LastSeenAt { get; private set; }

    /// <summary>Cihazın en son bildirdiği konum; ilk rapora kadar <c>null</c>.</summary>
    public GeoPoint? LastLocation { get; private set; }

    /// <summary>0-100; ilk rapora kadar <c>null</c>.</summary>
    public int? BatteryPct { get; private set; }

    /// <summary>Cihazın son bildirdiği kilit durumu; cihazdan rapor gelene kadar <c>null</c>.</summary>
    public bool? IsLocked { get; private set; }

    /// <summary><see cref="LastLocation"/> için metre cinsinden GPS doğruluk yarıçapı; cihaz söylemediyse <c>null</c>.</summary>
    public double? LastAccuracyM { get; private set; }

    /// <summary>Uygulanan en yeni cihaz raporunun açılış sayacı.</summary>
    public long? LastEpoch { get; private set; }

    /// <summary>Uygulanan en yeni cihaz raporunun mesaj sayacı.</summary>
    public long? LastSeq { get; private set; }

    /// <summary>Yalnızca araç yüklendikten sonra yapılan geçişler; tam geçmiş veritabanında durur.</summary>
    public IReadOnlyCollection<VehicleStateTransition> StateHistory => _stateHistory.AsReadOnly();

    /// <summary>Kodlar büyük/küçük harfe bakılmadan karşılaştırılır, bu yüzden tek bir standart biçimde saklanır.</summary>
    public static string NormalizeCode(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return code.Trim().ToUpperInvariant();
    }

    /// <summary>Yeni araç MDS <c>unknown</c> durumunda başlar: cihaz rapor verene kadar hiçbir şey bilinmez.</summary>
    public static Result<Vehicle> Register(string code, VehicleTypeId vehicleTypeId, DateTimeOffset now)
    {
        var normalizedCode = NormalizeCode(code ?? string.Empty);
        if (!IsValidCode(normalizedCode))
        {
            return FleetErrors.InvalidVehicleCode;
        }

        if (vehicleTypeId.Value == Guid.Empty)
        {
            return FleetErrors.InvalidVehicleType;
        }

        var vehicle = new Vehicle(VehicleId.New(), normalizedCode, vehicleTypeId, VehicleState.Unknown, now);
        vehicle.Raise(new VehicleRegisteredDomainEvent(vehicle.Id, vehicleTypeId, now));
        return vehicle;
    }

    /// <summary>Aracı operatörün sunduğu araçlar arasına alır ya da çıkarır. Bunu saha görevleri (12. adım) kullanacak.</summary>
    public void ChangeServiceStatus(ServiceStatus status) => ServiceStatus = status;

    /// <summary>
    /// Bir MDS event'i uygular. §5'teki durum makinesinde olmayan bir çift
    /// <see cref="FleetErrors.InvalidStateTransition"/> ile reddedilir ve hiçbir şey değişmez.
    /// </summary>
    /// <param name="source">Değişikliği kimin istediği (<c>rentals</c>, <c>telemetry</c> ...); geçmişte saklanır.</param>
    /// <param name="correlationId">Değişikliği sebebine bağlayan ID, ör. kiralama.</param>
    public Result Apply(VehicleEventType eventType, DateTimeOffset at, string source, Guid? correlationId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        if (source.Length > VehicleStateTransition.MaxSourceLength)
        {
            throw new ArgumentException($"The source may be at most {VehicleStateTransition.MaxSourceLength} characters.", nameof(source));
        }

        return eventType switch
        {
            VehicleEventType.CommsLost => LoseComms(at, source, correlationId),
            VehicleEventType.CommsRestored => RestoreComms(at, source, correlationId),
            _ when VehicleStateMachine.Transitions.TryGetValue((State, eventType), out var next) =>
                TransitionTo(next, eventType, at, source, correlationId),
            _ => FleetErrors.InvalidStateTransition,
        };
    }

    /// <summary>
    /// Cihazdan gelen bir konum raporunu kaydeder. Yeni bir aracın ilk raporu MDS <c>located</c> event'idir
    /// (<c>unknown → available</c>); sonraki raporlar yalnızca aracı taşır, durumunu asla değiştirmez.
    /// Telemetry'nin seyreltilmiş <c>VehiclePositionChanged</c> event'i (2.3) ve geliştirme seed'i bunu çağırır.
    /// </summary>
    /// <remarks>
    /// Sonuncudan eski bir rapor yok sayılır: event'ler sırasız gelebilir (Outbox tekrar denemesi, yeniden teslim) ve
    /// eski bir konum yenisinin üzerine yazmamalı. "Eski" olmaya cihazın saati değil <c>(epoch, seq)</c> çifti karar
    /// verir: saat ileri geri sıçrayabilir, açılış sayacı ve açılış içi sayaç yalnızca artar. <paramref name="fix"/>
    /// yoksa (geliştirme seed'i) karşılaştırılacak tek şey zamandır.
    /// </remarks>
    public Result ReportLocation(GeoPoint location, int batteryPct, DateTimeOffset at, string source, DeviceFix? fix = null)
    {
        if (batteryPct is < 0 or > 100)
        {
            return FleetErrors.InvalidBatteryLevel;
        }

        if (IsOutdated(at, fix))
        {
            return Result.Success();
        }

        if (fix is not null)
        {
            IsLocked = fix.IsLocked;
            LastEpoch = fix.Epoch;
            LastSeq = fix.Seq;
        }

        LastAccuracyM = fix?.AccuracyM;
        LastLocation = location;
        BatteryPct = batteryPct;
        LastSeenAt = at;

        return State == VehicleState.Unknown
            ? Apply(VehicleEventType.Located, at, source)
            : Result.Success();
    }

    private bool IsOutdated(DateTimeOffset at, DeviceFix? fix)
    {
        if (fix is null)
        {
            return LastSeenAt is { } lastSeen && at < lastSeen;
        }

        return LastEpoch is { } epoch && LastSeq is { } seq && (fix.Epoch, fix.Seq).CompareTo((epoch, seq)) <= 0;
    }

    private Result LoseComms(DateTimeOffset at, string source, Guid? correlationId)
    {
        // Bağlantı kopunca MDS yolculuğu bitirmez, biz de bitirmeyiz: sürücü hâlâ sürüyor.
        if (State == VehicleState.OnTrip && IsContactable)
        {
            IsContactable = false;
            return Result.Success();
        }

        if (!VehicleStateMachine.CommsLossStates.Contains(State))
        {
            return FleetErrors.InvalidStateTransition;
        }

        StateBeforeCommsLost = State;
        IsContactable = false;
        return TransitionTo(VehicleState.NonContactable, VehicleEventType.CommsLost, at, source, correlationId);
    }

    private Result RestoreComms(DateTimeOffset at, string source, Guid? correlationId)
    {
        if (State == VehicleState.OnTrip && !IsContactable)
        {
            IsContactable = true;
            LastSeenAt = at;
            return Result.Success();
        }

        if (State != VehicleState.NonContactable || StateBeforeCommsLost is not { } previous)
        {
            return FleetErrors.InvalidStateTransition;
        }

        StateBeforeCommsLost = null;
        IsContactable = true;
        LastSeenAt = at;
        return TransitionTo(previous, VehicleEventType.CommsRestored, at, source, correlationId);
    }

    private Result TransitionTo(VehicleState next, VehicleEventType eventType, DateTimeOffset at, string source, Guid? correlationId)
    {
        var previous = State;
        State = next;
        LastEventType = eventType;
        _stateHistory.Add(new VehicleStateTransition(Id, previous, next, eventType, at, source, correlationId));
        Raise(new VehicleStateChangedDomainEvent(Id, previous, next, eventType, at));
        return Result.Success();
    }

    private static bool IsValidCode(string code) =>
        code.Length is > 0 and <= MaxCodeLength
        && code.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '-');
}
