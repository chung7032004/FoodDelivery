using FoodDelivery.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore.Storage;

namespace FoodDelivery.Repositories.Implements;

public sealed class UnitOfWork : IUnitOfWork
{
    private readonly FoodContext _context;

    public UnitOfWork(FoodContext context)
    {
        _context = context;
    }

    public bool HasActiveTransaction => _context.Database.CurrentTransaction is not null;

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        _context.SaveChangesAsync(cancellationToken);

    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(
        CancellationToken cancellationToken = default) =>
        new UnitOfWorkTransaction(await _context.Database.BeginTransactionAsync(cancellationToken));

    public async Task<IUnitOfWorkTransaction?> BeginTransactionIfNotExistsAsync(
        CancellationToken cancellationToken = default)
    {
        if (HasActiveTransaction)
            return null;

        return await BeginTransactionAsync(cancellationToken);
    }

    private sealed class UnitOfWorkTransaction : IUnitOfWorkTransaction
    {
        private readonly IDbContextTransaction _transaction;

        public UnitOfWorkTransaction(IDbContextTransaction transaction)
        {
            _transaction = transaction;
        }

        public Task CommitAsync(CancellationToken cancellationToken = default) =>
            _transaction.CommitAsync(cancellationToken);

        public Task RollbackAsync(CancellationToken cancellationToken = default) =>
            _transaction.RollbackAsync(cancellationToken);

        public ValueTask DisposeAsync() => _transaction.DisposeAsync();
    }
}
