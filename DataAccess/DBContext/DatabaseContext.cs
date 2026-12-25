using Dapper;
using Microsoft.Extensions.Configuration;
using System.Data;
using Microsoft.Data.SqlClient;

namespace DataAccess.DBContext
{
    public class DatabaseContext : IDatabaseContext
    {
        private readonly IConfiguration _config;

        public DatabaseContext(IConfiguration config)
        {
            _config = config;
        }

        private SqlConnection CreateConnection()
        {
            var connectionString = _config.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured.");
            }

            return new SqlConnection(connectionString);
        }

        public async Task<IEnumerable<T>> ExecuteCommand<T>(
            string query,
            object? param = null,
            CommandType commandType = CommandType.Text,
            CancellationToken cancellationToken = default)
        {
            await using var connection = CreateConnection();
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var command = new CommandDefinition(query, param, commandType: commandType, cancellationToken: cancellationToken);
            return await connection.QueryAsync<T>(command).ConfigureAwait(false);
        }

        public async Task<int> ExecuteAsync(
            string query,
            object? param = null,
            CommandType commandType = CommandType.Text,
            CancellationToken cancellationToken = default)
        {
            await using var connection = CreateConnection();
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var command = new CommandDefinition(query, param, commandType: commandType, cancellationToken: cancellationToken);
            return await connection.ExecuteAsync(command).ConfigureAwait(false);
        }

        public async Task ExecuteInTransactionAsync(
            Func<IDbConnection, IDbTransaction, Task> action,
            CancellationToken cancellationToken = default)
        {
            if (action is null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            await using var connection = CreateConnection();
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                await action(connection, transaction).ConfigureAwait(false);
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                throw;
            }
        }
    }
}
