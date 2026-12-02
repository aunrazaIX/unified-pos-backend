using UnifiedPOS.Domain.Entities;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Application.Interfaces.RepositoryInterface;

// Writes enlist in the current UnitOfWork transaction, including idempotency records.
public interface IStoreImageStorage
{
    Task<ValidatedStoreImage> ValidateAsync(Stream contents, CancellationToken ct);
    void Add(Guid imageId, byte[] contents);
    Task<StoreImageFile?> FindAsync(Guid imageId, CancellationToken ct);
    void Remove(StoreImageFile file);
}
