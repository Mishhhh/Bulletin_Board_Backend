using System.Data;

namespace DataAccess.DBContext
{
    public interface IDatabaseContext
    {
        Task<IEnumerable<T>> ExecuteCommand<T>(
            string query,
            object? param = null,
            CommandType commandType = CommandType.Text,
            CancellationToken cancellationToken = default);

        Task<int> ExecuteAsync(
            string query,
            object? param = null,
            CommandType commandType = CommandType.Text,
            CancellationToken cancellationToken = default);

        Task ExecuteInTransactionAsync(
            Func<IDbConnection, IDbTransaction, Task> action,
            CancellationToken cancellationToken = default);
    }
}
