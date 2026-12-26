using EScooterSharing.BuildingBlocks.Domain;

namespace EScooterSharing.Modules.Rentals.Domain;

/// <summary>Every business error the module can return; the code ends up in the response's <c>type</c> field.</summary>
internal static class RentalErrors
{
    public static readonly Error IdempotencyKeyRequired = Error.Validation(
        "rentals.idempotency_key_required", $"The Idempotency-Key header is required (1-{IdempotencyKey.MaxKeyLength} characters).");

    public static readonly Error IdempotencyKeyReused = Error.BusinessRule(
        "rentals.idempotency_key_reused", "This Idempotency-Key was already used for a different request.");

    public static readonly Error VehicleNotFound = Error.NotFound(
        "rentals.vehicle_not_found", "There is no such vehicle.");

    public static readonly Error VehicleNotAvailable = Error.Conflict(
        "rentals.vehicle_not_available", "The vehicle cannot be rented right now.");

    public static readonly Error VehicleAlreadyRented = Error.Conflict(
        "rentals.vehicle_already_rented", "Someone else rented this vehicle a moment ago.");

    public static readonly Error UserHasOpenRental = Error.Conflict(
        "rentals.user_has_open_rental", "You already have a rental in progress.");

    public static readonly Error RideStartNotAllowed = Error.BusinessRule(
        "rentals.ride_start_not_allowed", "Rides may not start where the vehicle is parked.");

    public static readonly Error RideEndNotAllowed = Error.BusinessRule(
        "rentals.ride_end_not_allowed", "Rides may not end here. Park inside the allowed area and try again.");

    public static readonly Error PricingUnavailable = Error.BusinessRule(
        "rentals.pricing_unavailable", "There is no price for this vehicle type.");

    public static readonly Error PaymentMethodRequired = Error.BusinessRule(
        "rentals.payment_method_required", "Add a card before renting.");

    public static readonly Error DebtOutstanding = Error.BusinessRule(
        "rentals.debt_outstanding", "An earlier ride is not paid for yet.");

    public static readonly Error RentalNotFound = Error.NotFound(
        "rentals.rental_not_found", "There is no such rental.");

    public static readonly Error UnknownCommand = Error.NotFound(
        "rentals.unknown_command", "This rental did not send that command.");

    public static readonly Error InvalidTransition = Error.Conflict(
        "rentals.invalid_transition", "The rental cannot do that in its current status.");
}
