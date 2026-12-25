using Dapper;
using DataAccess.DBContext;
using DataAccess.Models;
using DataAccess.Repositories.Abstraction;

namespace DataAccess.Repositories
{
    public class CommentRepository : ICommentRepository
    {
        private readonly IDatabaseContext _dbContext;

        public CommentRepository(IDatabaseContext databaseContext)
        {
            _dbContext = databaseContext;
        }

        public async Task AddComment(Comments[] comment)
        {
            if (comment is null)
            {
                throw new ArgumentNullException(nameof(comment));
            }

            if (comment.Length == 0)
            {
                return;
            }

            const string sql = "INSERT INTO Comments (CommentDetails, UID, TimeStamp, PID) VALUES (@CommentDetails, @UID, SYSUTCDATETIME(), @PID)";
            await _dbContext.ExecuteInTransactionAsync(async (connection, transaction) =>
            {
                foreach (var item in comment)
                {
                    await connection.ExecuteAsync(
                        sql,
                        new { item.CommentDetails, item.UID, item.PID },
                        transaction).ConfigureAwait(false);
                }
            }).ConfigureAwait(false);
        }

        public async Task<int> DeleteComment(int CID, int PID, int UID)
        {
            const string sql = "DELETE FROM Comments WHERE PID = @PID AND CID = @CID AND UID = @UID";
            return await _dbContext.ExecuteAsync(sql, new { PID, CID, UID }).ConfigureAwait(false);
        }

        public async Task<List<Comments>> GetAllComments()
        {
            const string sql = "SELECT CID, PID, UID, CommentDetails, TimeStamp FROM Comments";
            var result = await _dbContext.ExecuteCommand<Comments>(sql).ConfigureAwait(false);
            return result.ToList();
        }

        public async Task<List<Comments>> GetComment(int PID)
        {
            const string sql = "SELECT CID, PID, UID, CommentDetails, TimeStamp FROM Comments WHERE PID = @PID";
            var result = await _dbContext.ExecuteCommand<Comments>(sql, new { PID }).ConfigureAwait(false);
            return result.ToList();
        }

        public async Task<Comments?> GetCommentById(int cid)
        {
            const string sql = "SELECT CID, PID, UID, CommentDetails, TimeStamp FROM Comments WHERE CID = @CID";
            var result = await _dbContext.ExecuteCommand<Comments>(sql, new { CID = cid }).ConfigureAwait(false);
            return result.FirstOrDefault();
        }

        public async Task UpdateComment(Comments[] comment)
        {
            if (comment is null)
            {
                throw new ArgumentNullException(nameof(comment));
            }

            if (comment.Length == 0)
            {
                return;
            }

            const string sql = "UPDATE Comments SET CommentDetails = @CommentDetails WHERE UID = @UID AND PID = @PID AND CID = @CID";
            await _dbContext.ExecuteInTransactionAsync(async (connection, transaction) =>
            {
                foreach (var item in comment)
                {
                    await connection.ExecuteAsync(
                        sql,
                        new { item.CommentDetails, item.UID, item.PID, item.CID },
                        transaction).ConfigureAwait(false);
                }
            }).ConfigureAwait(false);
        }
    }
}
