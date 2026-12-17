using System.Data;
using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Infrastructure.Databases;
using UnifiedPOS.Infrastructure.Repositories;
using UnifiedPOS.Infrastructure.Storage;

namespace UnifiedPOS.Infrastructure
{
    public class UnitOfWork(POSContext context, LocalStoreImageStorage? fileStorage = null) : IUnitOfWork
    {
        private IStoreImageStorage? _storeImageStorage;
        public IStoreImageStorage StoreImageStorage => _storeImageStorage ??= (IStoreImageStorage?)fileStorage ?? new DatabaseStoreImageStorage(context);

        private IAlphaRepository? _alphaRepository;
        public IAlphaRepository AlphaRepository => _alphaRepository ??= new AlphaRepository(context, fileStorage);

        private IOrganizationRepository? _organizationRepository;
        public IOrganizationRepository OrganizationRepository => _organizationRepository ??= new OrganizationRepository(context);

        private IUserRepository? _userRepository;
        public IUserRepository UserRepository => _userRepository ??= new UserRepository(context);

        private ICatalogRepository? _catalogRepository;
        public ICatalogRepository CatalogRepository => _catalogRepository ??= new CatalogRepository(context);

        private ICustomerRepository? _customerRepository;
        public ICustomerRepository CustomerRepository => _customerRepository ??= new CustomerRepository(context);

        private IRegisterRepository? _registerRepository;
        public IRegisterRepository RegisterRepository => _registerRepository ??= new RegisterRepository(context);

        private ICheckoutRepository? _checkoutRepository;
        public ICheckoutRepository CheckoutRepository => _checkoutRepository ??= new CheckoutRepository(context);

        private ISalesRepository? _salesRepository;
        public ISalesRepository SalesRepository => _salesRepository ??= new SalesRepository(context);

        private IAuditRepository? _auditRepository;
        public IAuditRepository AuditRepository => _auditRepository ??= new AuditRepository(context);

        private IOperationRepository? _operationRepository;
        public IOperationRepository OperationRepository => _operationRepository ??= new OperationRepository(context);

        private IOutboxRepository? _outboxRepository;
        public IOutboxRepository OutboxRepository => _outboxRepository ??= new OutboxRepository(context);

        private IReportRepository? _reportRepository;
        public IReportRepository ReportRepository => _reportRepository ??= new ReportRepository(context);

        private ILoyaltyMemberRepository? _loyaltyMemberRepository;
        public ILoyaltyMemberRepository LoyaltyMemberRepository => _loyaltyMemberRepository ??= new LoyaltyMemberRepository(context);

        private ILoyaltyPointsRepository? _loyaltyPointsRepository;
        public ILoyaltyPointsRepository LoyaltyPointsRepository => _loyaltyPointsRepository ??= new LoyaltyPointsRepository(context);

        private ILoyaltyProgramRepository? _loyaltyProgramRepository;
        public ILoyaltyProgramRepository LoyaltyProgramRepository => _loyaltyProgramRepository ??= new LoyaltyProgramRepository(context);

        private ILoyaltySalesRepository? _loyaltySalesRepository;
        public ILoyaltySalesRepository LoyaltySalesRepository => _loyaltySalesRepository ??= new LoyaltySalesRepository(context);

        private ILoyaltyAdminRepository? _loyaltyAdminRepository;
        public ILoyaltyAdminRepository LoyaltyAdminRepository => _loyaltyAdminRepository ??= new LoyaltyAdminRepository(context);

        public async Task SaveChangesAsync(CancellationToken ct = default) => await context.SaveChangesAsync(ct);
        public async Task<T> ExecuteAsync<T>(Func<Task<T>> action, CancellationToken ct = default)
        {
            var strategy = context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                context.ChangeTracker.Clear();
                await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                T result;
                try
                {
                    result = await action();
                    if (fileStorage != null) await fileStorage.PrepareAsync(ct);
                    await context.SaveChangesAsync(ct);
                    await transaction.CommitAsync(ct);
                }
                catch (Exception failure)
                {
                    try { fileStorage?.Rollback(); }
                    catch (Exception rollbackFailure)
                    {
                        throw new AggregateException("Store image rollback failed.", failure, rollbackFailure);
                    }
                    throw;
                }
                fileStorage?.Commit();
                return result;
            });
        }
    }
}
