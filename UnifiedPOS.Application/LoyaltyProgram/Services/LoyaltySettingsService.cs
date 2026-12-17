using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Domain.Loyalty.Settings;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>Loads an organization's program settings: stored values on top of the defaults.</summary>
public sealed class LoyaltySettingsService(IUnitOfWork uow)
{
    public async Task<ProgramSettingsSnapshot> GetAsync(Guid organizationId, CancellationToken ct) =>
        ProgramSettingsSnapshot.FromJsonValues(await uow.LoyaltyProgramRepository.GetSettingValuesAsync(organizationId, ct));
}
