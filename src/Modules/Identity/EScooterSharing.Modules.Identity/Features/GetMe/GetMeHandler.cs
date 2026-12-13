using Microsoft.EntityFrameworkCore;
using EScooterSharing.BuildingBlocks.Domain;
using EScooterSharing.Modules.Identity.Contracts;
using EScooterSharing.Modules.Identity.Domain;
using EScooterSharing.Modules.Identity.Features.Shared;
using EScooterSharing.Modules.Identity.Infrastructure;

namespace EScooterSharing.Modules.Identity.Features.GetMe;

internal sealed class GetMeHandler(IdentityDbContext db)
{
    public async Task<Result<UserResponse>> HandleAsync(UserId userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
        return user is null ? IdentityErrors.UserNotFound : UserResponse.From(user);
    }
}
