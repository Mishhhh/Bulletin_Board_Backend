using DataAccess.DBContext;
using DataAccess.Models;
using DataAccess.Repositories.Abstraction;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Security.Claims;

namespace Bulletin_Board.Tests;

internal sealed record RecordedCall(string Query, object? Param, CommandType CommandType);

internal sealed record RecordedDbCommand(string CommandText, Dictionary<string, object?> Parameters);

internal sealed class FakeDatabaseContext : IDatabaseContext
{
    private readonly Func<string, object?, CommandType, object> _queryHandler;
    private readonly Func<string, object?, CommandType, int>? _executeHandler;

    public List<RecordedCall> QueryCalls { get; } = new();
    public List<RecordedCall> ExecuteCalls { get; } = new();
    public int TransactionCallCount { get; private set; }
    public List<RecordedDbCommand> TransactionCommands { get; } = new();
    public bool LastTransactionCommitted { get; private set; }
    public bool LastTransactionRolledBack { get; private set; }
    public int? FailOnTransactionCommandNumber { get; set; }

    public FakeDatabaseContext(
        Func<string, object?, CommandType, object>? queryHandler = null,
        Func<string, object?, CommandType, int>? executeHandler = null)
    {
        _queryHandler = queryHandler ?? ((_, _, _) => Array.Empty<object>());
        _executeHandler = executeHandler;
    }

    public Task<IEnumerable<T>> ExecuteCommand<T>(
        string query,
        object? param = null,
        CommandType commandType = CommandType.Text,
        CancellationToken cancellationToken = default)
    {
        QueryCalls.Add(new RecordedCall(query, param, commandType));
        object raw = _queryHandler(query, param, commandType);
        if (raw is IEnumerable<T> typed)
        {
            return Task.FromResult(typed);
        }

        return Task.FromResult<IEnumerable<T>>(Array.Empty<T>());
    }

    public Task<int> ExecuteAsync(
        string query,
        object? param = null,
        CommandType commandType = CommandType.Text,
        CancellationToken cancellationToken = default)
    {
        ExecuteCalls.Add(new RecordedCall(query, param, commandType));
        int affected = _executeHandler?.Invoke(query, param, commandType) ?? 1;
        return Task.FromResult(affected);
    }

    public async Task ExecuteInTransactionAsync(
        Func<IDbConnection, IDbTransaction, Task> action,
        CancellationToken cancellationToken = default)
    {
        TransactionCallCount++;
        LastTransactionCommitted = false;
        LastTransactionRolledBack = false;

        using var conn = new FakeDbConnection(this);
        using var tx = new FakeDbTransaction(conn, this);
        try
        {
            await action(conn, tx);
            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    internal void MarkCommitted() => LastTransactionCommitted = true;
    internal void MarkRolledBack() => LastTransactionRolledBack = true;
}

internal sealed class FakeDbConnection : DbConnection
{
    private readonly FakeDatabaseContext _owner;
    private ConnectionState _state = ConnectionState.Open;

    public FakeDbConnection(FakeDatabaseContext owner) => _owner = owner;

    [AllowNull]
    public override string ConnectionString { get; set; } = "Fake";
    public override string Database => "Fake";
    public override string DataSource => "Fake";
    public override string ServerVersion => "1.0";
    public override ConnectionState State => _state;
    public override void ChangeDatabase(string databaseName) { }
    public override void Close() => _state = ConnectionState.Closed;
    public override void Open() => _state = ConnectionState.Open;
    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) =>
        new FakeDbTransaction(this, _owner);
    protected override DbCommand CreateDbCommand() => new FakeDbCommand(this, _owner);
}

internal sealed class FakeDbTransaction : DbTransaction
{
    private readonly FakeDbConnection _connection;
    private readonly FakeDatabaseContext _owner;

    public FakeDbTransaction(FakeDbConnection connection, FakeDatabaseContext owner)
    {
        _connection = connection;
        _owner = owner;
    }

    public override IsolationLevel IsolationLevel => IsolationLevel.ReadCommitted;
    protected override DbConnection DbConnection => _connection;
    public override void Commit() => _owner.MarkCommitted();
    public override void Rollback() => _owner.MarkRolledBack();
}

internal sealed class FakeDbCommand : DbCommand
{
    private readonly FakeDatabaseContext _owner;
    private readonly FakeDbParameterCollection _parameters = new();

    public FakeDbCommand(DbConnection connection, FakeDatabaseContext owner)
    {
        DbConnection = connection;
        _owner = owner;
    }

    [AllowNull]
    public override string CommandText { get; set; } = string.Empty;
    public override int CommandTimeout { get; set; } = 30;
    public override CommandType CommandType { get; set; } = CommandType.Text;
    public override bool DesignTimeVisible { get; set; }
    public override UpdateRowSource UpdatedRowSource { get; set; }
    protected override DbConnection? DbConnection { get; set; }
    protected override DbParameterCollection DbParameterCollection => _parameters;
    protected override DbTransaction? DbTransaction { get; set; }
    public override void Cancel() { }
    public override void Prepare() { }
    protected override DbParameter CreateDbParameter() => new FakeDbParameter();

    public override int ExecuteNonQuery()
    {
        var captured = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (FakeDbParameter p in _parameters)
        {
            captured[p.ParameterName] = p.Value;
        }

        _owner.TransactionCommands.Add(new RecordedDbCommand(CommandText, captured));
        if (_owner.FailOnTransactionCommandNumber.HasValue &&
            _owner.TransactionCommands.Count == _owner.FailOnTransactionCommandNumber.Value)
        {
            throw new InvalidOperationException("Simulated inner transaction failure.");
        }

        return 1;
    }

    public override object? ExecuteScalar() => ExecuteNonQuery();

    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) =>
        throw new NotSupportedException();
}

internal sealed class FakeDbParameter : DbParameter
{
    public override DbType DbType { get; set; }
    public override ParameterDirection Direction { get; set; } = ParameterDirection.Input;
    public override bool IsNullable { get; set; } = true;
    [AllowNull]
    public override string ParameterName { get; set; } = string.Empty;
    public override int Size { get; set; }
    [AllowNull]
    public override string SourceColumn { get; set; } = string.Empty;
    public override bool SourceColumnNullMapping { get; set; }
    public override object? Value { get; set; }
    public override void ResetDbType() { }
}

internal sealed class FakeDbParameterCollection : DbParameterCollection
{
    private readonly List<DbParameter> _items = new();
    public override int Count => _items.Count;
    public override object SyncRoot => ((ICollection)_items).SyncRoot;
    public override int Add(object value) { _items.Add((DbParameter)value); return _items.Count - 1; }
    public override void AddRange(Array values) { foreach (var v in values) Add(v!); }
    public override void Clear() => _items.Clear();
    public override bool Contains(object value) => _items.Contains((DbParameter)value);
    public override bool Contains(string value) => IndexOf(value) >= 0;
    public override void CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);
    public override IEnumerator GetEnumerator() => _items.GetEnumerator();
    public override int IndexOf(object value) => _items.IndexOf((DbParameter)value);
    public override int IndexOf(string parameterName) => _items.FindIndex(p => string.Equals(p.ParameterName, parameterName, StringComparison.OrdinalIgnoreCase));
    public override void Insert(int index, object value) => _items.Insert(index, (DbParameter)value);
    public override void Remove(object value) => _items.Remove((DbParameter)value);
    public override void RemoveAt(int index) => _items.RemoveAt(index);
    public override void RemoveAt(string parameterName) { int i = IndexOf(parameterName); if (i >= 0) _items.RemoveAt(i); }
    protected override DbParameter GetParameter(int index) => _items[index];
    protected override DbParameter GetParameter(string parameterName) => _items[IndexOf(parameterName)];
    protected override void SetParameter(int index, DbParameter value) => _items[index] = value;
    protected override void SetParameter(string parameterName, DbParameter value) { int i = IndexOf(parameterName); if (i >= 0) _items[i] = value; }
}

internal sealed class FakeUserRepository : IUserRepository
{
    public List<Users> UsersStore { get; } = new();
    public Users? LastRegistered { get; private set; }
    public Users? LastUpdated { get; private set; }
    public int LastDeletedId { get; private set; }
    public int DeleteReturnValue { get; set; } = 1;
    public int GetUserByIdCallCount { get; private set; }
    public int GetUserByEmailCallCount { get; private set; }

    public Task<List<Users>> GetAllUser() => Task.FromResult(UsersStore.ToList());
    public Task<List<Users>> GetUserEmails() => Task.FromResult(UsersStore.ToList());
    public Task<Users?> GetUserByEmail(string email)
    {
        GetUserByEmailCallCount++;
        return Task.FromResult(UsersStore.FirstOrDefault(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase)));
    }
    public Task<Users?> GetUserById(int uid)
    {
        GetUserByIdCallCount++;
        return Task.FromResult(UsersStore.FirstOrDefault(u => u.UID == uid));
    }
    public Task Register(Users users)
    {
        LastRegistered = users;
        users.UID = UsersStore.Count == 0 ? 1 : UsersStore.Max(u => u.UID) + 1;
        UsersStore.Add(users);
        return Task.CompletedTask;
    }
    public Task UpdateUser(Users user)
    {
        LastUpdated = user;
        int idx = UsersStore.FindIndex(u => u.UID == user.UID);
        if (idx >= 0) UsersStore[idx] = user;
        return Task.CompletedTask;
    }
    public Task<int> DeleteUser(int id)
    {
        LastDeletedId = id;
        return Task.FromResult(DeleteReturnValue);
    }
    public Task<int> GetPass(Login login) => Task.FromResult(0);
    public Task<List<UserName>> GetUserName() =>
        Task.FromResult(UsersStore.Select(u => new UserName { UID = u.UID, Name = u.Name }).ToList());
}

internal sealed class FakePostRepository : IPostRepository
{
    public Dictionary<int, Posts> PostsStore { get; } = new();
    public HashSet<(int PID, int UID)> LikesStore { get; } = new();
    public int LastLikePid { get; private set; }
    public int LastLikeUid { get; private set; }
    public int LastRemovedLikePid { get; private set; }
    public int LastRemovedLikeUid { get; private set; }
    public int LastDeletedPid { get; private set; }
    public int IncrementViewsCallCount { get; private set; }
    public int LastIncrementedPid { get; private set; }
    public bool? LastSearchIncludeUnapproved { get; private set; }
    public int LastApprovalPid { get; private set; }
    public int LastApprovalValue { get; private set; }
    public Posts[]? LastUpdatedPosts { get; private set; }
    public int DeleteReturnValue { get; set; } = 1;
    public int IncrementViewsReturnValue { get; set; } = 1;
    public int SetApprovalReturnValue { get; set; } = 1;

    public Task<int> AddPosts(Posts posts)
    {
        int id = PostsStore.Count == 0 ? 1 : PostsStore.Keys.Max() + 1;
        posts.PID = id;
        PostsStore[id] = posts;
        return Task.FromResult(id);
    }
    public Task<int> DeletePosts(int PID)
    {
        LastDeletedPid = PID;
        return Task.FromResult(DeleteReturnValue);
    }
    public Task<List<Posts>> GetAllPosts(int limit, int page) => Task.FromResult(PostsStore.Values.ToList());
    public Task<List<Posts>> GetCategories() => Task.FromResult(PostsStore.Values.ToList());
    public Task<Posts?> GetPost(int PID) => Task.FromResult(PostsStore.TryGetValue(PID, out var p) ? p : null);
    public Task<List<Posts>> GetPostByCategory(string category) =>
        Task.FromResult(PostsStore.Values.Where(p => p.Category == category).ToList());
    public Task UpdateLikes(int PID, int UID)
    {
        LastLikePid = PID;
        LastLikeUid = UID;
        LikesStore.Add((PID, UID));
        return Task.CompletedTask;
    }
    public Task<int> RemoveLike(int PID, int UID)
    {
        LastRemovedLikePid = PID;
        LastRemovedLikeUid = UID;
        return Task.FromResult(LikesStore.Remove((PID, UID)) ? 1 : 0);
    }
    public Task<PostLikeSummary> GetLikeSummary(int PID, int? currentUserId)
    {
        int count = LikesStore.Count(x => x.PID == PID);
        bool hasLiked = currentUserId.HasValue && LikesStore.Contains((PID, currentUserId.Value));
        return Task.FromResult(new PostLikeSummary { PID = PID, LikeCount = count, HasLiked = hasLiked });
    }
    public Task<int> IncrementPostViews(int PID)
    {
        IncrementViewsCallCount++;
        LastIncrementedPid = PID;
        return Task.FromResult(IncrementViewsReturnValue);
    }
    public Task<PagedResult<Posts>> SearchPosts(
        string? query,
        string? category,
        string? sort,
        int limit,
        int page,
        bool includeUnapproved = false)
    {
        LastSearchIncludeUnapproved = includeUnapproved;
        var filtered = PostsStore.Values
            .Where(p => includeUnapproved || p.IsApproved == 1)
            .ToList();
        return Task.FromResult(new PagedResult<Posts>
        {
            Items = filtered,
            TotalCount = filtered.Count,
            Page = page,
            Limit = limit,
            TotalPages = filtered.Count == 0 ? 0 : (int)Math.Ceiling(filtered.Count / (double)limit)
        });
    }
    public Task<int> SetPostApproval(int PID, int isApproved)
    {
        LastApprovalPid = PID;
        LastApprovalValue = isApproved;
        if (SetApprovalReturnValue > 0 && PostsStore.TryGetValue(PID, out var p))
        {
            p.IsApproved = isApproved;
        }
        return Task.FromResult(SetApprovalReturnValue);
    }
    public Task UpdatePost(Posts[] post)
    {
        LastUpdatedPosts = post;
        return Task.CompletedTask;
    }
}

internal sealed class FakeCommentRepository : ICommentRepository
{
    public Dictionary<int, Comments> CommentsStore { get; } = new();
    public int LastDeletedCid { get; private set; }
    public int LastDeletedPid { get; private set; }
    public int LastDeletedUid { get; private set; }
    public int DeleteReturnValue { get; set; } = 1;
    public Comments[]? LastAdded { get; private set; }
    public Comments[]? LastUpdated { get; private set; }

    public Task AddComment(Comments[] comment) { LastAdded = comment; return Task.CompletedTask; }
    public Task<int> DeleteComment(int CID, int PID, int UID)
    {
        LastDeletedCid = CID;
        LastDeletedPid = PID;
        LastDeletedUid = UID;
        return Task.FromResult(DeleteReturnValue);
    }
    public Task<List<Comments>> GetAllComments() => Task.FromResult(CommentsStore.Values.ToList());
    public Task<List<Comments>> GetComment(int PID) => Task.FromResult(CommentsStore.Values.Where(c => c.PID == PID).ToList());
    public Task<Comments?> GetCommentById(int cid) => Task.FromResult(CommentsStore.TryGetValue(cid, out var c) ? c : null);
    public Task UpdateComment(Comments[] comment) { LastUpdated = comment; return Task.CompletedTask; }
}

internal sealed class FakeCategoryRepository : ICategoryRepository
{
    public Dictionary<int, Category> Store { get; } = new();
    public int LastCreatedId { get; private set; }

    public Task<List<Category>> GetCategories(bool includeInactive = false) =>
        Task.FromResult(Store.Values.Where(c => includeInactive || c.IsActive).OrderBy(c => c.Name).ToList());

    public Task<Category?> GetCategoryById(int categoryId) =>
        Task.FromResult(Store.TryGetValue(categoryId, out var c) ? c : null);

    public Task<int> CreateCategory(string name, string? description)
    {
        int id = Store.Count == 0 ? 1 : Store.Keys.Max() + 1;
        LastCreatedId = id;
        Store[id] = new Category { CategoryId = id, Name = name, Description = description, IsActive = true, CreatedAt = DateTime.UtcNow };
        return Task.FromResult(id);
    }

    public Task<int> UpdateCategory(int categoryId, string name, string? description, bool isActive)
    {
        if (!Store.TryGetValue(categoryId, out var existing))
        {
            return Task.FromResult(0);
        }

        existing.Name = name;
        existing.Description = description;
        existing.IsActive = isActive;
        return Task.FromResult(1);
    }

    public Task<int> DeleteCategory(int categoryId) =>
        Task.FromResult(Store.Remove(categoryId) ? 1 : 0);
}

internal sealed class FakeHostEnvironment : IHostEnvironment
{
    public string EnvironmentName { get; set; } = Environments.Production;
    public string ApplicationName { get; set; } = "Bulletin_Board.Tests";
    public string ContentRootPath { get; set; } = Directory.GetCurrentDirectory();
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}

internal static class TestHelpers
{
    public static IConfiguration BuildConfig(string? connectionString)
    {
        var dict = new Dictionary<string, string?>();
        if (connectionString is not null)
        {
            dict["ConnectionStrings:DefaultConnection"] = connectionString;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(dict).Build();
    }

    public static ClaimsPrincipal CreatePrincipal(
        int uid,
        string name = "Alice",
        string email = "alice@example.com",
        string role = "Member")
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, uid.ToString()),
            new Claim(ClaimTypes.Name, name),
            new Claim(ClaimTypes.Email, email),
            new Claim(ClaimTypes.Role, role)
        };
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"));
    }

    public static T AttachUser<T>(T controller, ClaimsPrincipal principal) where T : ControllerBase
    {
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = principal }
        };
        return controller;
    }

    public static object? GetProp(object? obj, string name)
    {
        if (obj is null)
        {
            return null;
        }

        PropertyInfo? prop = obj.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
        return prop?.GetValue(obj);
    }

    public static bool IsAnonymousParamWithProp(object? param, string name)
    {
        if (param is null || param is int || param is string || param.GetType().IsPrimitive)
        {
            return false;
        }

        return param.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase) is not null;
    }
}
