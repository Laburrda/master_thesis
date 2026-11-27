using Microsoft.EntityFrameworkCore.Storage;
using Shop.Application.Abstractions;

namespace Shop.Infrastructure.Persistence
{
    internal class UnitOfWork : IUnitOfWork, IAsyncDisposable
    {
        private readonly ShopDbContext _dbContext;
        private IDbContextTransaction? _transaction;

        public UnitOfWork(ShopDbContext dbContext) => _dbContext = dbContext;

        public async Task BeginAsync(CancellationToken ct) => _transaction = await _dbContext.Database.BeginTransactionAsync(ct);

        public async Task CommitAsync(CancellationToken ct)
        {
            if (_transaction == null)
                throw new InvalidOperationException("Commit without Begin");
            
            await _transaction.CommitAsync(ct);
        }

        public async ValueTask DisposeAsync()
        {
            if (_transaction != null)
                await _transaction.DisposeAsync();
        }

    }
}
