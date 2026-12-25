using DataAccess.DBContext;
using DataAccess.Models;
using DataAccess.Repositories.Abstraction;
using System.Data;

namespace DataAccess.Reposiories
{
    public class UserRepository : IUserRepository
    {
        private readonly IDatabaseContext _dbContext;

        public UserRepository(IDatabaseContext databaseContext)
        {
            _dbContext = databaseContext;
        }

        public async Task<int> DeleteUser(int UID)
        {
            return await _dbContext.ExecuteAsync(
                "dbo.DeleteUser",
                new { UID },
                CommandType.StoredProcedure).ConfigureAwait(false);
        }

        public async Task<List<Users>> GetAllUser()
        {
            var result = await _dbContext.ExecuteCommand<Users>(
                "dbo.GetUser",
                null,
                CommandType.StoredProcedure).ConfigureAwait(false);
            return result.ToList();
        }

        public async Task<int> GetPass(Login login)
        {
            var result = await _dbContext.ExecuteCommand<int>(
                "dbo.GetPassword",
                new { login.Email, login.Password },
                CommandType.StoredProcedure).ConfigureAwait(false);
            return result.FirstOrDefault();
        }

        public async Task<Users?> GetUserByEmail(string email)
        {
            const string sql = "SELECT UID, Name, Email, Password, PhoneNo, IsActive, Role FROM Users WHERE Email = @Email";
            var result = await _dbContext.ExecuteCommand<Users>(sql, new { Email = email }).ConfigureAwait(false);
            return result.FirstOrDefault();
        }

        public async Task<Users?> GetUserById(int uid)
        {
            const string sql = "SELECT UID, Name, Email, Password, PhoneNo, IsActive, Role FROM Users WHERE UID = @UID";
            var result = await _dbContext.ExecuteCommand<Users>(sql, new { UID = uid }).ConfigureAwait(false);
            return result.FirstOrDefault();
        }

        public async Task<List<Users>> GetUserEmails()
        {
            var result = await _dbContext.ExecuteCommand<Users>(
                "dbo.GetUserEmails",
                null,
                CommandType.StoredProcedure).ConfigureAwait(false);
            return result.ToList();
        }

        public async Task<List<UserName>> GetUserName()
        {
            const string sql = "SELECT UID, Name FROM Users";
            var result = await _dbContext.ExecuteCommand<UserName>(sql).ConfigureAwait(false);
            return result.ToList();
        }

        public async Task Register(Users users)
        {
            const string sql = "INSERT INTO Users (Name, Email, Password, PhoneNo, IsActive, Role) VALUES (@Name, @Email, @Password, @PhoneNo, @IsActive, @Role)";
            await _dbContext.ExecuteAsync(
                sql,
                new { users.Name, users.Email, users.Password, users.PhoneNo, users.IsActive, users.Role }).ConfigureAwait(false);
        }

        public async Task UpdateUser(Users user)
        {
            const string sql = "UPDATE dbo.Users SET Name = @Name, Email = @Email, Password = @Password, PhoneNo = @PhoneNo, IsActive = @IsActive WHERE UID = @UID";
            await _dbContext.ExecuteAsync(
                sql,
                new { user.UID, user.Name, user.Email, user.Password, user.PhoneNo, user.IsActive }).ConfigureAwait(false);
        }
    }
}