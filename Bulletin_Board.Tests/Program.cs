using Bulletin_Board.Auth;
using Bulletin_Board.Controllers;
using Bulletin_Board.Middleware;
using Bulletin_Board.Tests;
using Bussiness_Layer;
using Bussiness_Layer.DTOs;
using Bussiness_Layer.Security;
using DataAccess.DBContext;
using DataAccess.Models;
using DataAccess.Reposiories;
using DataAccess.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Data;
using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

var tests = new List<(string Name, Func<Task> Body)>();

void Test(string name, Func<Task> body) => tests.Add((name, body));
void TestSync(string name, Action body) => tests.Add((name, () => { body(); return Task.CompletedTask; }));

void Assert(bool condition, string message)
{
    if (!condition)
    {
        throw new Exception($"Assertion failed: {message}");
    }
}

void AssertEqual<T>(T expected, T actual, string message)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new Exception($"Assertion failed: {message}. Expected='{expected}', Actual='{actual}'.");
    }
}

async Task AssertThrowsAsync<TEx>(Func<Task> action, string message) where TEx : Exception
{
    try
    {
        await action();
    }
    catch (TEx)
    {
        return;
    }
    catch (Exception ex)
    {
        throw new Exception($"Assertion failed: {message}. Expected {typeof(TEx).Name}, got {ex.GetType().Name}: {ex.Message}");
    }

    throw new Exception($"Assertion failed: {message}. Expected {typeof(TEx).Name}, but no exception was thrown.");
}

void AssertThrows<TEx>(Action action, string message) where TEx : Exception
{
    try
    {
        action();
    }
    catch (TEx)
    {
        return;
    }
    catch (Exception ex)
    {
        throw new Exception($"Assertion failed: {message}. Expected {typeof(TEx).Name}, got {ex.GetType().Name}: {ex.Message}");
    }

    throw new Exception($"Assertion failed: {message}. Expected {typeof(TEx).Name}, but no exception was thrown.");
}

// =========================================================================
// 1. SQL parameterization regression
// =========================================================================
Test("1.1 PostRepository.GetPostByCategory parameterizes SQLi input", async () =>
{
    const string payload = "x' OR '1'='1";
    var db = new FakeDatabaseContext();
    var repo = new PostRepository(db);

    await repo.GetPostByCategory(payload);

    AssertEqual(1, db.QueryCalls.Count, "Expected one query call");
    var call = db.QueryCalls[0];
    Assert(call.Query.Contains("@Category", StringComparison.Ordinal), "SQL must contain @Category");
    Assert(!call.Query.Contains(payload, StringComparison.Ordinal), "SQL must not interpolate user input");
    Assert(TestHelpers.IsAnonymousParamWithProp(call.Param, "Category"), "Param must be an object with Category property");
    AssertEqual(payload, (string?)TestHelpers.GetProp(call.Param, "Category"), "Category param value mismatch");
});

Test("1.2 CommentRepository.DeleteComment uses @-params and object param", async () =>
{
    var db = new FakeDatabaseContext();
    var repo = new CommentRepository(db);

    int rows = await repo.DeleteComment(5, 10, 2);

    AssertEqual(1, rows, "Expected affected row count");
    var call = db.ExecuteCalls[0];
    Assert(call.Query.Contains("@PID") && call.Query.Contains("@CID") && call.Query.Contains("@UID"), "SQL must use @PID, @CID, @UID");
    Assert(TestHelpers.IsAnonymousParamWithProp(call.Param, "PID"), "Param must be an object");
    AssertEqual(5, (int?)TestHelpers.GetProp(call.Param, "CID"), "CID mismatch");
    AssertEqual(10, (int?)TestHelpers.GetProp(call.Param, "PID"), "PID mismatch");
    AssertEqual(2, (int?)TestHelpers.GetProp(call.Param, "UID"), "UID mismatch");
});

Test("1.3 CommentRepository.GetComment uses @PID and object param", async () =>
{
    var db = new FakeDatabaseContext();
    var repo = new CommentRepository(db);

    await repo.GetComment(42);

    var call = db.QueryCalls[0];
    Assert(call.Query.Contains("@PID"), "SQL must use @PID");
    Assert(TestHelpers.IsAnonymousParamWithProp(call.Param, "PID"), "Param must be an object");
    AssertEqual(42, (int?)TestHelpers.GetProp(call.Param, "PID"), "PID mismatch");
});

Test("1.4 PostRepository.DeletePosts uses StoredProcedure and object param", async () =>
{
    var db = new FakeDatabaseContext();
    var repo = new PostRepository(db);

    await repo.DeletePosts(17);

    var call = db.ExecuteCalls[0];
    AssertEqual("dbo.DeletePost", call.Query, "SP name mismatch");
    AssertEqual(CommandType.StoredProcedure, call.CommandType, "Expected StoredProcedure");
    Assert(TestHelpers.IsAnonymousParamWithProp(call.Param, "PID"), "Param must be an object");
    AssertEqual(17, (int?)TestHelpers.GetProp(call.Param, "PID"), "PID mismatch");
});

Test("1.5 PostRepository.GetPost uses StoredProcedure and object param", async () =>
{
    var db = new FakeDatabaseContext();
    var repo = new PostRepository(db);

    await repo.GetPost(23);

    var call = db.QueryCalls[0];
    AssertEqual("dbo.GetPost", call.Query, "SP name mismatch");
    AssertEqual(CommandType.StoredProcedure, call.CommandType, "Expected StoredProcedure");
    Assert(TestHelpers.IsAnonymousParamWithProp(call.Param, "PID"), "Param must be an object");
    AssertEqual(23, (int?)TestHelpers.GetProp(call.Param, "PID"), "PID mismatch");
});

Test("1.6 UserRepository.DeleteUser uses StoredProcedure and object param", async () =>
{
    var db = new FakeDatabaseContext();
    var repo = new UserRepository(db);

    await repo.DeleteUser(9);

    var call = db.ExecuteCalls[0];
    AssertEqual("dbo.DeleteUser", call.Query, "SP name mismatch");
    AssertEqual(CommandType.StoredProcedure, call.CommandType, "Expected StoredProcedure");
    Assert(TestHelpers.IsAnonymousParamWithProp(call.Param, "UID"), "Param must be an object");
    AssertEqual(9, (int?)TestHelpers.GetProp(call.Param, "UID"), "UID mismatch");
});

// =========================================================================
// 2. Pagination validation
// =========================================================================
Test("2.1 PostRepository.GetAllPosts rejects invalid limit/page", async () =>
{
    var db = new FakeDatabaseContext();
    var repo = new PostRepository(db);

    await AssertThrowsAsync<ArgumentOutOfRangeException>(() => repo.GetAllPosts(0, 1), "limit=0");
    await AssertThrowsAsync<ArgumentOutOfRangeException>(() => repo.GetAllPosts(-5, 1), "limit=-5");
    await AssertThrowsAsync<ArgumentOutOfRangeException>(() => repo.GetAllPosts(101, 1), "limit=101");
    await AssertThrowsAsync<ArgumentOutOfRangeException>(() => repo.GetAllPosts(10, 0), "page=0");
    await AssertThrowsAsync<ArgumentOutOfRangeException>(() => repo.GetAllPosts(10, -2), "page=-2");
    AssertEqual(0, db.QueryCalls.Count, "Invalid calls must not hit DB");
});

Test("2.2 PostRepository.GetAllPosts computes offset=(page-1)*limit", async () =>
{
    var db = new FakeDatabaseContext();
    var repo = new PostRepository(db);

    await repo.GetAllPosts(10, 1);
    await repo.GetAllPosts(10, 3);
    await repo.GetAllPosts(100, 2);

    AssertEqual(0, (int?)TestHelpers.GetProp(db.QueryCalls[0].Param, "offset"), "page 1 offset");
    AssertEqual(20, (int?)TestHelpers.GetProp(db.QueryCalls[1].Param, "offset"), "page 3 offset");
    AssertEqual(100, (int?)TestHelpers.GetProp(db.QueryCalls[2].Param, "offset"), "limit 100 page 2 offset");
    AssertEqual(CommandType.StoredProcedure, db.QueryCalls[0].CommandType, "Expected StoredProcedure");
});

// =========================================================================
// 3. Missing entity / casts
// =========================================================================
Test("3.1 PostRepository.GetPost returns null when empty", async () =>
{
    var db = new FakeDatabaseContext((_, _, _) => Array.Empty<Posts>());
    var repo = new PostRepository(db);

    Posts? result = await repo.GetPost(999);
    Assert(result is null, "Expected null when no rows returned");
});

Test("3.2 UserRepository.GetAllUser and GetUserEmails handle non-List IEnumerable", async () =>
{
    Users[] arrayResult = new[]
    {
        new Users { UID = 1, Name = "Alice", Email = "a@example.com", IsActive = 1, Role = "Member" }
    };
    var db = new FakeDatabaseContext((_, _, _) => arrayResult);
    var repo = new UserRepository(db);

    List<Users> all = await repo.GetAllUser();
    List<Users> emails = await repo.GetUserEmails();

    AssertEqual(1, all.Count, "GetAllUser count");
    AssertEqual(1, emails.Count, "GetUserEmails count");
});

// =========================================================================
// 4. Transaction usage & rollback
// =========================================================================
Test("4.1 CommentRepository.AddComment uses single transaction and commits", async () =>
{
    var db = new FakeDatabaseContext();
    var repo = new CommentRepository(db);

    await repo.AddComment(new[]
    {
        new Comments { CommentDetails = "First", PID = 1, UID = 2 },
        new Comments { CommentDetails = "Second", PID = 1, UID = 2 }
    });

    AssertEqual(1, db.TransactionCallCount, "Expected single transaction");
    AssertEqual(2, db.TransactionCommands.Count, "Expected 2 commands inside transaction");
    Assert(db.LastTransactionCommitted && !db.LastTransactionRolledBack, "Transaction should commit");
});

Test("4.2 CommentRepository.AddComment rolls back on inner failure", async () =>
{
    var db = new FakeDatabaseContext { FailOnTransactionCommandNumber = 2 };
    var repo = new CommentRepository(db);

    await AssertThrowsAsync<InvalidOperationException>(() => repo.AddComment(new[]
    {
        new Comments { CommentDetails = "First", PID = 1, UID = 2 },
        new Comments { CommentDetails = "Boom", PID = 1, UID = 2 }
    }), "Expected failure to propagate");

    AssertEqual(1, db.TransactionCallCount, "Expected single transaction");
    Assert(db.LastTransactionRolledBack && !db.LastTransactionCommitted, "Transaction should roll back");
});

Test("4.3 CommentRepository.UpdateComment uses single transaction and rolls back on failure", async () =>
{
    var db = new FakeDatabaseContext();
    var repo = new CommentRepository(db);

    await repo.UpdateComment(Array.Empty<Comments>());
    AssertEqual(0, db.TransactionCallCount, "Empty array should skip transaction");

    await repo.UpdateComment(new[]
    {
        new Comments { CID = 1, PID = 2, UID = 3, CommentDetails = "A" },
        new Comments { CID = 2, PID = 2, UID = 3, CommentDetails = "B" }
    });
    AssertEqual(1, db.TransactionCallCount, "Expected single transaction");
    AssertEqual(2, db.TransactionCommands.Count, "Expected 2 UPDATE commands");
    Assert(db.LastTransactionCommitted, "Expected commit");

    db.FailOnTransactionCommandNumber = 3;
    await AssertThrowsAsync<InvalidOperationException>(() => repo.UpdateComment(new[]
    {
        new Comments { CID = 3, PID = 2, UID = 3, CommentDetails = "C" }
    }), "Expected rollback on failure");
    Assert(db.LastTransactionRolledBack && !db.LastTransactionCommitted, "Expected rollback");
});

Test("4.4 PostRepository.UpdatePost uses single transaction and rolls back on failure", async () =>
{
    var db = new FakeDatabaseContext();
    var repo = new PostRepository(db);

    await repo.UpdatePost(Array.Empty<Posts>());
    AssertEqual(0, db.TransactionCallCount, "Empty array should skip transaction");

    await repo.UpdatePost(new[]
    {
        new Posts { PID = 1, UID = 5, PostTitle = "T1", PostDetails = "D1", Category = "News" },
        new Posts { PID = 2, UID = 5, PostTitle = "T2", PostDetails = "D2", Category = "News" }
    });
    AssertEqual(1, db.TransactionCallCount, "Expected single transaction");
    AssertEqual(2, db.TransactionCommands.Count, "Expected 2 UPDATE commands");
    Assert(db.LastTransactionCommitted, "Expected commit");

    db.FailOnTransactionCommandNumber = 3;
    await AssertThrowsAsync<InvalidOperationException>(() => repo.UpdatePost(new[]
    {
        new Posts { PID = 3, UID = 5, PostTitle = "T3", PostDetails = "D3", Category = "News" }
    }), "Expected rollback on failure");
    Assert(db.LastTransactionRolledBack && !db.LastTransactionCommitted, "Expected rollback");
});

// =========================================================================
// 5. DatabaseContext lifecycle
// =========================================================================
Test("5.1 DatabaseContext throws lazily when DefaultConnection missing/empty", async () =>
{
    var missingCtx = new DatabaseContext(TestHelpers.BuildConfig(null));
    var emptyCtx = new DatabaseContext(TestHelpers.BuildConfig("   "));

    await AssertThrowsAsync<InvalidOperationException>(() => missingCtx.ExecuteCommand<int>("SELECT 1"), "missing ExecuteCommand");
    await AssertThrowsAsync<InvalidOperationException>(() => missingCtx.ExecuteAsync("SELECT 1"), "missing ExecuteAsync");
    await AssertThrowsAsync<InvalidOperationException>(() => missingCtx.ExecuteInTransactionAsync((_, _) => Task.CompletedTask), "missing ExecuteInTransactionAsync");
    await AssertThrowsAsync<InvalidOperationException>(() => emptyCtx.ExecuteCommand<int>("SELECT 1"), "whitespace ExecuteCommand");
});

TestSync("5.2 DatabaseContext holds no undisposed SqlConnection/IDbConnection field", () =>
{
    var fields = typeof(DatabaseContext).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    foreach (var f in fields)
    {
        Assert(!typeof(IDbConnection).IsAssignableFrom(f.FieldType), $"Must not hold IDbConnection field '{f.Name}'");
        Assert(f.FieldType != typeof(SqlConnection), $"Must not hold SqlConnection field '{f.Name}'");
    }
});

// =========================================================================
// 6. Password hashing (Pbkdf2PasswordHasher)
// =========================================================================
TestSync("6.1 Pbkdf2PasswordHasher random salt & verify", () =>
{
    var hasher = new Pbkdf2PasswordHasher();
    string h1 = hasher.HashPassword("StrongP@ss123");
    string h2 = hasher.HashPassword("StrongP@ss123");

    Assert(h1.StartsWith("pbkdf2-sha256$100000$", StringComparison.Ordinal), "Expected pbkdf2-sha256$100000$ prefix");
    Assert(h1 != h2, "Random salts must produce distinct hashes");
    Assert(hasher.VerifyPassword("StrongP@ss123", h1), "Verify must succeed for correct password");
    Assert(hasher.VerifyPassword("StrongP@ss123", h2), "Verify must succeed for second hash");
    Assert(!hasher.VerifyPassword("WrongPassword", h1), "Verify must fail for wrong password");
    Assert(!hasher.VerifyPassword("", h1), "Verify must fail for empty password");
    Assert(!hasher.VerifyPassword("StrongP@ss123", ""), "Verify must fail for empty hash");
    Assert(!hasher.VerifyPassword("StrongP@ss123", "not-a-valid-hash"), "Verify must fail for malformed hash");
    Assert(!hasher.VerifyPassword("StrongP@ss123", "sha1$1000$AA==$BB=="), "Verify must fail for wrong algorithm");
    Assert(!hasher.VerifyPassword("StrongP@ss123", "pbkdf2-sha256$0$AA==$BB=="), "Verify must fail for non-positive iterations");
    Assert(!hasher.VerifyPassword("StrongP@ss123", "pbkdf2-sha256$100000$%%%$%%%"), "Verify must fail for invalid base64");
    AssertThrows<ArgumentException>(() => hasher.HashPassword("   "), "Empty password must throw");
});

// =========================================================================
// 7. JWT token service (JwtTokenService)
// =========================================================================
const string ValidKey = "0123456789abcdef0123456789abcdef_EXTRA"; // > 32 UTF-8 bytes

TestSync("7.1 JwtTokenService rejects missing or short key", () =>
{
    AssertThrows<InvalidOperationException>(() => new JwtTokenService(Options.Create(new AuthOptions { SigningKey = "" })), "Empty key");
    AssertThrows<InvalidOperationException>(() => new JwtTokenService(Options.Create(new AuthOptions { SigningKey = "short-key-under-32-bytes" })), "Short key");
    AssertThrows<InvalidOperationException>(() => new JwtTokenService(Options.Create(new AuthOptions { SigningKey = ValidKey, TokenLifetimeMinutes = 0 })), "Zero lifetime");
});

TestSync("7.2 JwtTokenService issues and validates HS256 JWT with Role", () =>
{
    var opts = Options.Create(new AuthOptions
    {
        Issuer = "BulletinBoard",
        Audience = "BulletinBoardClient",
        SigningKey = ValidKey,
        TokenLifetimeMinutes = 60
    });
    var svc = new JwtTokenService(opts);

    TokenResult token = svc.CreateToken(42, "Alice", "alice@example.com", "Admin");
    string[] parts = token.Token.Split('.');
    AssertEqual(3, parts.Length, "JWT must have 3 dot-separated parts");

    ClaimsPrincipal? principal = svc.ValidateToken(token.Token);
    if (principal is null)
    {
        throw new Exception("Assertion failed: Valid token must validate");
    }

    AssertEqual("42", principal.FindFirstValue(ClaimTypes.NameIdentifier), "sub/NameIdentifier mismatch");
    AssertEqual("Alice", principal.FindFirstValue(ClaimTypes.Name), "name claim mismatch");
    AssertEqual("alice@example.com", principal.FindFirstValue(ClaimTypes.Email), "email claim mismatch");
    AssertEqual("Admin", principal.FindFirstValue(ClaimTypes.Role), "role claim mismatch");
    Assert(principal.IsAdmin(), "IsAdmin should return true for Admin role");
});

TestSync("7.3 JwtTokenService rejects tampered, wrong iss/aud, and expired tokens", () =>
{
    var opts = new AuthOptions
    {
        Issuer = "BulletinBoard",
        Audience = "BulletinBoardClient",
        SigningKey = ValidKey,
        TokenLifetimeMinutes = 60
    };
    var svc = new JwtTokenService(Options.Create(opts));
    TokenResult valid = svc.CreateToken(7, "Bob", "bob@example.com");
    string[] parts = valid.Token.Split('.');

    string tamperedSig = $"{parts[0]}.{parts[1]}.{(parts[2][0] == 'a' ? 'b' : 'a')}{parts[2][1..]}";
    Assert(svc.ValidateToken(tamperedSig) is null, "Tampered signature must fail");

    string fakePayload = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { sub = "999", iss = opts.Issuer, aud = opts.Audience, exp = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds() }));
    Assert(svc.ValidateToken($"{parts[0]}.{fakePayload}.{parts[2]}") is null, "Tampered payload must fail");

    var wrongIss = new JwtTokenService(Options.Create(new AuthOptions { Issuer = "Other", Audience = opts.Audience, SigningKey = ValidKey }));
    Assert(wrongIss.ValidateToken(valid.Token) is null, "Wrong issuer must fail");

    var wrongAud = new JwtTokenService(Options.Create(new AuthOptions { Issuer = opts.Issuer, Audience = "Other", SigningKey = ValidKey }));
    Assert(wrongAud.ValidateToken(valid.Token) is null, "Wrong audience must fail");

    string expHeader = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { alg = "HS256", typ = "JWT" }));
    string expPayload = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { sub = "7", iss = opts.Issuer, aud = opts.Audience, exp = DateTimeOffset.UtcNow.AddMinutes(-5).ToUnixTimeSeconds() }));
    using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(ValidKey));
    string expSig = Base64Url(hmac.ComputeHash(Encoding.ASCII.GetBytes($"{expHeader}.{expPayload}")));
    Assert(svc.ValidateToken($"{expHeader}.{expPayload}.{expSig}") is null, "Expired token must fail");
});

// =========================================================================
// 8. Security & DTO boundaries on managers / controllers / middleware
// =========================================================================
Test("8.1 UserController.GetUser and GetUserByEmailId omit Password", async () =>
{
    var repo = new FakeUserRepository();
    repo.UsersStore.Add(new Users { UID = 1, Name = "Alice", Email = "a@example.com", Password = "hashed-secret", PhoneNo = "0123", IsActive = 1, Role = "Member" });
    var mgr = new UserManager(repo, new Pbkdf2PasswordHasher());
    var jwt = new JwtTokenService(Options.Create(new AuthOptions { SigningKey = ValidKey }));
    var controller = new UserController(mgr, jwt);

    var r1 = await controller.GetUser();
    var r2 = await controller.GetUserByEmailId();

    Assert(r1.Result is OkObjectResult ok1 && ok1.Value is List<UserResponseDto> list1 && list1.Count == 1, "GetUser should return Ok<List<UserResponseDto>>");
    Assert(r2.Result is OkObjectResult ok2 && ok2.Value is List<UserResponseDto> list2 && list2.Count == 1, "GetUserByEmailId should return Ok<List<UserResponseDto>>");
    Assert(typeof(UserResponseDto).GetProperty("Password", BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase) is null, "UserResponseDto must not expose Password");
});

Test("8.2 UserManager.RegisterUser forces IsActive=1, Role=Member, hashes password, rejects duplicates", async () =>
{
    var repo = new FakeUserRepository();
    var hasher = new Pbkdf2PasswordHasher();
    var mgr = new UserManager(repo, hasher);
    var jwt = new JwtTokenService(Options.Create(new AuthOptions { SigningKey = ValidKey }));
    var controller = new UserController(mgr, jwt);

    var reg = new RegisterUserRequestDto { Name = "Alice", Email = "alice@example.com", Password = "MyPassword1!", PhoneNo = "+1-555-0100" };
    bool created = await mgr.RegisterUser(reg);
    Assert(created, "First register should succeed");
    Assert(repo.LastRegistered is not null, "Expected repository Register call");
    AssertEqual(1, repo.LastRegistered!.IsActive, "IsActive must be forced to 1");
    AssertEqual("Member", repo.LastRegistered.Role, "Role must be forced to Member");
    Assert(repo.LastRegistered.Password != "MyPassword1!", "Password must not be stored plaintext");
    Assert(hasher.VerifyPassword("MyPassword1!", repo.LastRegistered.Password), "Stored hash must verify");

    var dupResult = await controller.RegisterUser(reg);
    Assert(dupResult is ConflictObjectResult, "Duplicate email must return 409 Conflict");
});

Test("8.3 UserController.Authentication returns 200+JWT with Role on valid, 401 on invalid/inactive", async () =>
{
    var repo = new FakeUserRepository();
    var hasher = new Pbkdf2PasswordHasher();
    repo.UsersStore.Add(new Users { UID = 10, Name = "Alice", Email = "a@example.com", Password = hasher.HashPassword("GoodPass!"), IsActive = 1, Role = "Admin" });
    repo.UsersStore.Add(new Users { UID = 11, Name = "Inactive", Email = "inactive@example.com", Password = hasher.HashPassword("GoodPass!"), IsActive = 0, Role = "Member" });
    var mgr = new UserManager(repo, hasher);
    var jwt = new JwtTokenService(Options.Create(new AuthOptions { SigningKey = ValidKey }));
    var controller = new UserController(mgr, jwt);

    var okResp = await controller.Authentication(new Login { Email = "a@example.com", Password = "GoodPass!" });
    Assert(okResp.Result is OkObjectResult ok && ok.Value is LoginResponseDto dto && dto.Role == "Admin" && jwt.ValidateToken(dto.Token)?.FindFirstValue(ClaimTypes.Role) == "Admin", "Valid login must return 200 + valid JWT with Role");

    var wrongPw = await controller.Authentication(new Login { Email = "a@example.com", Password = "Bad" });
    Assert(wrongPw.Result is UnauthorizedResult, "Wrong password must return 401");

    var unknown = await controller.Authentication(new Login { Email = "nobody@example.com", Password = "GoodPass!" });
    Assert(unknown.Result is UnauthorizedResult, "Unknown email must return 401");

    var inactive = await controller.Authentication(new Login { Email = "inactive@example.com", Password = "GoodPass!" });
    Assert(inactive.Result is UnauthorizedResult, "Inactive user must return 401");
});

Test("8.4 PostController.GetPost returns 404 when missing, 200 when approved", async () =>
{
    var repo = new FakePostRepository();
    repo.PostsStore[1] = new Posts { PID = 1, UID = 5, PostTitle = "Hello", IsApproved = 1, PostViews = 3 };
    var controller = TestHelpers.AttachUser(new PostController(new PostManager(repo)), new ClaimsPrincipal());

    Assert((await controller.GetPost(999)).Result is NotFoundResult, "Missing post must return 404");
    var found = await controller.GetPost(1);
    Assert(found.Result is OkObjectResult ok && ok.Value is Posts p && p.PostViews == 4, "Existing approved post must return 200 with incremented view count");
});

Test("8.5 PostController.DeletePost enforces 404/403/200", async () =>
{
    var repo = new FakePostRepository();
    repo.PostsStore[1] = new Posts { PID = 1, UID = 5, PostTitle = "Owned", IsApproved = 1 };
    var controller = TestHelpers.AttachUser(new PostController(new PostManager(repo)), TestHelpers.CreatePrincipal(42));

    Assert(await controller.DeletePost(999) is NotFoundResult, "Missing post must return 404");
    Assert(await controller.DeletePost(1) is ForbidResult, "Non-owner must return 403");

    TestHelpers.AttachUser(controller, TestHelpers.CreatePrincipal(5));
    Assert(await controller.DeletePost(1) is OkResult, "Owner must return 200");
});

Test("8.6 PostController.UpdateLikes ignores client-supplied UID and uses claim UID", async () =>
{
    var repo = new FakePostRepository();
    var controller = TestHelpers.AttachUser(new PostController(new PostManager(repo)), TestHelpers.CreatePrincipal(42));

    var result = await controller.UpdateLikes(PID: 12, UID: 999);
    Assert(result is OkResult, "Expected 200 Ok");
    AssertEqual(12, repo.LastLikePid, "PID mismatch");
    AssertEqual(42, repo.LastLikeUid, "Must use claim UID 42, ignoring client UID 999");
});

Test("8.7 CommentController.DeleteComments / UserController.DeleteUsers / UpdateUser enforce claim UID", async () =>
{
    var cRepo = new FakeCommentRepository();
    var cController = TestHelpers.AttachUser(new CommentController(new CommentManager(cRepo)), TestHelpers.CreatePrincipal(42));
    Assert(await cController.DeleteComments(1, 2, UID: 99) is ForbidResult, "Comment delete mismatch must return 403");
    Assert(await cController.DeleteComments(1, 2, UID: 0) is OkResult, "Comment delete with claim UID should return 200");
    AssertEqual(42, cRepo.LastDeletedUid, "Comment delete must pass claim UID 42");
    cRepo.DeleteReturnValue = 0;
    Assert(await cController.DeleteComments(1, 2, UID: 42) is NotFoundResult, "Comment delete 0 rows must return 404");

    var uRepo = new FakeUserRepository();
    var hasher = new Pbkdf2PasswordHasher();
    string originalHash = hasher.HashPassword("KeepMe!");
    uRepo.UsersStore.Add(new Users { UID = 42, Name = "Alice", Email = "alice@example.com", Password = originalHash, PhoneNo = "0111", IsActive = 1, Role = "Admin" });
    var jwt = new JwtTokenService(Options.Create(new AuthOptions { SigningKey = ValidKey }));
    var uController = TestHelpers.AttachUser(new UserController(new UserManager(uRepo, hasher), jwt), TestHelpers.CreatePrincipal(42));

    Assert(await uController.DeleteUsers(99) is ForbidResult, "User delete mismatch must return 403");
    uRepo.DeleteReturnValue = 0;
    Assert(await uController.DeleteUsers(42) is NotFoundResult, "User delete 0 rows must return 404");
    uRepo.DeleteReturnValue = 1;
    Assert(await uController.DeleteUsers(42) is OkResult, "User delete own UID should return 200");

    Assert(await uController.UpdateUser(new UpdateUserRequestDto { UID = 99, Name = "Hacker", Email = "alice@example.com" }) is ForbidResult, "User update mismatch must return 403");
    Assert(await uController.UpdateUser(new UpdateUserRequestDto { UID = 42, Name = "Alice2", Email = "alice@example.com", Password = null, PhoneNo = "0222" }) is OkResult, "Own profile update should return 200");
    AssertEqual(originalHash, uRepo.LastUpdated?.Password, "Omitting password must preserve existing hash");
    AssertEqual("Admin", uRepo.LastUpdated?.Role, "UpdateUser must preserve existing Role");
});

Test("8.8 GlobalExceptionMiddleware maps 400/403/500 RFC 7807 without leaking stack trace in Prod", async () =>
{
    var env = new FakeHostEnvironment { EnvironmentName = Environments.Production };

    async Task<(int Status, string? ContentType, string Body)> Run(Exception ex)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Method = "GET";
        ctx.Request.Path = "/api/test";
        using var ms = new MemoryStream();
        ctx.Response.Body = ms;

        var mw = new GlobalExceptionMiddleware(_ => throw ex, NullLogger<GlobalExceptionMiddleware>.Instance, env);
        await mw.InvokeAsync(ctx);
        ms.Position = 0;
        using var reader = new StreamReader(ms);
        return (ctx.Response.StatusCode, ctx.Response.ContentType, await reader.ReadToEndAsync());
    }

    var r400 = await Run(new ArgumentOutOfRangeException("limit", "bad limit"));
    AssertEqual(400, r400.Status, "ArgumentOutOfRangeException -> 400");
    AssertEqual("application/problem+json", r400.ContentType, "400 content type");

    var r403 = await Run(new UnauthorizedAccessException("nope"));
    AssertEqual(403, r403.Status, "UnauthorizedAccessException -> 403");
    AssertEqual("application/problem+json", r403.ContentType, "403 content type");

    var r500 = await Run(new InvalidOperationException("SECRET_INTERNAL_STACK_DETAIL"));
    AssertEqual(500, r500.Status, "Generic Exception -> 500");
    AssertEqual("application/problem+json", r500.ContentType, "500 content type");
    Assert(!r500.Body.Contains("SECRET_INTERNAL_STACK_DETAIL", StringComparison.Ordinal), "Prod 500 must not leak exception message/stack trace");
    using var doc = JsonDocument.Parse(r500.Body);
    AssertEqual(500, doc.RootElement.GetProperty("status").GetInt32(), "ProblemDetails status must be 500");
});

// =========================================================================
// 9. Phase 3 polish items (#1 - #5)
// =========================================================================
Test("9.1 [Polish #1] PostRepository.GetPostByCategory computes live Likes and selects CategoryId", async () =>
{
    var db = new FakeDatabaseContext();
    var repo = new PostRepository(db);

    await repo.GetPostByCategory("General");

    string sql = db.QueryCalls[0].Query;
    Assert(sql.Contains("COALESCE(l.LikeCount, 0) AS Likes", StringComparison.OrdinalIgnoreCase), "SQL must compute live LikeCount from Likes");
    Assert(sql.Contains("FROM Likes", StringComparison.OrdinalIgnoreCase), "SQL must aggregate Likes table");
    Assert(sql.Contains("CategoryId", StringComparison.OrdinalIgnoreCase), "SQL must project CategoryId");
});

Test("9.2 [Polish #2] CommentManager.UpdateComment returns 404 missing and 403 wrong owner even with UID=0", async () =>
{
    var repo = new FakeCommentRepository();
    repo.CommentsStore[10] = new Comments { CID = 10, PID = 1, UID = 7, CommentDetails = "Bob's comment" };
    var mgr = new CommentManager(repo);
    var controller = TestHelpers.AttachUser(new CommentController(mgr), TestHelpers.CreatePrincipal(42));

    var missing = await controller.UpdateComments(new[] { new Comments { CID = 999, PID = 1, UID = 0, CommentDetails = "x" } });
    Assert(missing is NotFoundResult, "Missing comment must return 404");

    var wrongOwner = await controller.UpdateComments(new[] { new Comments { CID = 10, PID = 1, UID = 0, CommentDetails = "hijack" } });
    Assert(wrongOwner is ForbidResult, "Wrong owner must return 403 even when caller passes UID=0");

    TestHelpers.AttachUser(controller, TestHelpers.CreatePrincipal(7));
    var ok = await controller.UpdateComments(new[] { new Comments { CID = 10, PID = 1, UID = 0, CommentDetails = "edited" } });
    Assert(ok is OkResult, "Owner must succeed with 200");
    AssertEqual(7, repo.LastUpdated?[0].UID, "Owner UID must be set");
});

Test("9.3 [Polish #3] UserManager.UpdateUsers looks up by GetUserById (survives changed email)", async () =>
{
    var repo = new FakeUserRepository();
    var hasher = new Pbkdf2PasswordHasher();
    string originalHash = hasher.HashPassword("KeepHash!");
    repo.UsersStore.Add(new Users { UID = 42, Name = "Alice", Email = "new-email@example.com", Password = originalHash, PhoneNo = "0123", IsActive = 1, Role = "Admin" });
    var mgr = new UserManager(repo, hasher);

    bool updated = await mgr.UpdateUsers(42, new UpdateUserRequestDto { UID = 42, Name = "Alice New", Email = "newer@example.com", PhoneNo = "+44 1234" });

    Assert(updated, "Update should succeed via GetUserById even though email changed");
    AssertEqual(1, repo.GetUserByIdCallCount, "Must call GetUserById");
    AssertEqual(originalHash, repo.LastUpdated?.Password, "Must preserve password hash when omitted");
    AssertEqual("Admin", repo.LastUpdated?.Role, "Must preserve Role");
    AssertEqual("+44 1234", repo.LastUpdated?.PhoneNo, "Must preserve string PhoneNo");
});

Test("9.4 [Polish #4] PostManager.AddPosts rejects empty/whitespace and >100 char Category", async () =>
{
    var mgr = new PostManager(new FakePostRepository());

    await AssertThrowsAsync<ArgumentException>(() => mgr.AddPosts(new Posts { PostTitle = "T", PostDetails = "D", Category = "   " }), "Whitespace category");
    await AssertThrowsAsync<ArgumentException>(() => mgr.AddPosts(new Posts { PostTitle = "T", PostDetails = "D", Category = new string('x', 101) }), ">100 char category");
    int pid = await mgr.AddPosts(new Posts { PostTitle = "T", PostDetails = "D", Category = " Announcements " });
    Assert(pid > 0, "Valid category should succeed");
});

TestSync("9.5 [Polish #5] JwtTokenService rejects non-canonical or non-positive sub claims", () =>
{
    var opts = new AuthOptions { Issuer = "BulletinBoard", Audience = "BulletinBoardClient", SigningKey = ValidKey, TokenLifetimeMinutes = 60 };
    var svc = new JwtTokenService(Options.Create(opts));
    using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(ValidKey));

    string Sign(string sub)
    {
        string h = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { alg = "HS256", typ = "JWT" }));
        string p = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { sub, iss = opts.Issuer, aud = opts.Audience, role = "Member", exp = DateTimeOffset.UtcNow.AddMinutes(30).ToUnixTimeSeconds() }));
        string s = Base64Url(hmac.ComputeHash(Encoding.ASCII.GetBytes($"{h}.{p}")));
        return $"{h}.{p}.{s}";
    }

    Assert(svc.ValidateToken(Sign("+42")) is null, "Leading '+' must fail");
    Assert(svc.ValidateToken(Sign("-1")) is null, "Negative sub must fail");
    Assert(svc.ValidateToken(Sign("0")) is null, "Zero sub must fail");
    Assert(svc.ValidateToken(Sign(" 42 ")) is null, "Whitespace sub must fail");
    Assert(svc.ValidateToken(Sign("42"))?.FindFirstValue(ClaimTypes.Role) == "Member", "Canonical positive sub must succeed with Role");
});

// =========================================================================
// 10. Phase 3 community bulletin board features
// =========================================================================
TestSync("10.1 Admin [Authorize(Roles = \"Admin\")] attributes verified via reflection", () =>
{
    void ExpectAdmin(Type controllerType, string methodName)
    {
        MethodInfo? method = controllerType.GetMethod(methodName);
        Assert(method is not null, $"{controllerType.Name}.{methodName} must exist");
        var attr = method!.GetCustomAttribute<AuthorizeAttribute>();
        Assert(attr is not null && attr.Roles == "Admin", $"{controllerType.Name}.{methodName} must have [Authorize(Roles = \"Admin\")]");
    }

    ExpectAdmin(typeof(UserController), nameof(UserController.GetUser));
    ExpectAdmin(typeof(UserController), nameof(UserController.GetUserByEmailId));
    ExpectAdmin(typeof(CategoryController), nameof(CategoryController.CreateCategory));
    ExpectAdmin(typeof(CategoryController), nameof(CategoryController.UpdateCategory));
    ExpectAdmin(typeof(CategoryController), nameof(CategoryController.DeleteCategory));
    ExpectAdmin(typeof(PostController), nameof(PostController.SetPostApproval));
});

Test("10.2 PhoneNo string preserves leading zero / '+' and rejects > 20 chars", async () =>
{
    var repo = new FakeUserRepository();
    var mgr = new UserManager(repo, new Pbkdf2PasswordHasher());

    await mgr.RegisterUser(new RegisterUserRequestDto { Name = "Zero", Email = "z@example.com", Password = "Password1!", PhoneNo = "0091-9876543210" });
    AssertEqual("0091-9876543210", repo.LastRegistered?.PhoneNo, "Leading zeros and hyphen must be preserved");

    await AssertThrowsAsync<ArgumentException>(() => mgr.RegisterUser(new RegisterUserRequestDto { Name = "Long", Email = "l@example.com", Password = "Password1!", PhoneNo = new string('9', 21) }), "Register >20 char PhoneNo");
    await AssertThrowsAsync<ArgumentException>(() => mgr.UpdateUsers(1, new UpdateUserRequestDto { Name = "Zero", Email = "z@example.com", PhoneNo = new string('9', 21) }), "Update >20 char PhoneNo");
});

Test("10.3 CategoryController & CategoryManager CRUD and validation", async () =>
{
    var repo = new FakeCategoryRepository();
    var mgr = new CategoryManager(repo);
    var controller = new CategoryController(mgr);

    await AssertThrowsAsync<ArgumentException>(() => mgr.CreateCategory(new CreateCategoryRequestDto { Name = "   " }), "Empty name");
    await AssertThrowsAsync<ArgumentException>(() => mgr.CreateCategory(new CreateCategoryRequestDto { Name = new string('a', 101) }), "Name >100");
    await AssertThrowsAsync<ArgumentException>(() => mgr.CreateCategory(new CreateCategoryRequestDto { Name = "Events", Description = new string('d', 301) }), "Description >300");

    var created = await controller.CreateCategory(new CreateCategoryRequestDto { Name = "Events", Description = "Community events" });
    Assert(created is CreatedAtActionResult, "CreateCategory must return 201 CreatedAtAction");

    repo.Store[2] = new Category { CategoryId = 2, Name = "Hidden", IsActive = false };
    var listRes = await controller.GetCategories();
    Assert(listRes.Result is OkObjectResult okList && okList.Value is List<Category> cats && cats.Count == 1 && cats[0].Name == "Events", "GetCategories must return active only");

    Assert((await controller.GetCategoryById(999)).Result is NotFoundResult, "Missing category -> 404");
    Assert((await controller.GetCategoryById(1)).Result is OkObjectResult, "Existing category -> 200");

    Assert(await controller.UpdateCategory(999, new UpdateCategoryRequestDto { Name = "X" }) is NotFoundResult, "Update missing -> 404");
    Assert(await controller.UpdateCategory(1, new UpdateCategoryRequestDto { Name = "Events Updated", IsActive = true }) is OkResult, "Update existing -> 200");

    Assert(await controller.DeleteCategory(999) is NotFoundResult, "Delete missing -> 404");
    Assert(await controller.DeleteCategory(1) is OkResult, "Delete existing -> 200");
});

Test("10.4 Likes unlike (404/200) and summary (404 missing/unapproved, anon false, liker true)", async () =>
{
    var repo = new FakePostRepository();
    repo.PostsStore[1] = new Posts { PID = 1, UID = 5, PostTitle = "Approved", IsApproved = 1 };
    repo.PostsStore[2] = new Posts { PID = 2, UID = 5, PostTitle = "Pending", IsApproved = 0 };
    var controller = TestHelpers.AttachUser(new PostController(new PostManager(repo)), TestHelpers.CreatePrincipal(42));

    Assert(await controller.RemoveLike(1) is NotFoundResult, "Unlike when not liked -> 404");
    await controller.UpdateLikes(1);
    Assert(await controller.RemoveLike(1) is OkResult, "Unlike when liked -> 200");

    await controller.UpdateLikes(1);
    Assert((await controller.GetLikeSummary(999)).Result is NotFoundResult, "Summary missing -> 404");

    var anonController = TestHelpers.AttachUser(new PostController(new PostManager(repo)), new ClaimsPrincipal());
    Assert((await anonController.GetLikeSummary(2)).Result is NotFoundResult, "Summary unapproved for anon -> 404");

    var anonSummary = await anonController.GetLikeSummary(1);
    Assert(anonSummary.Result is OkObjectResult okAnon && okAnon.Value is PostLikeSummary sAnon && sAnon.LikeCount == 1 && !sAnon.HasLiked, "Anon summary must have HasLiked=false");

    var likerSummary = await controller.GetLikeSummary(1);
    Assert(likerSummary.Result is OkObjectResult okUser && okUser.Value is PostLikeSummary sUser && sUser.LikeCount == 1 && sUser.HasLiked, "Authenticated liker summary must have HasLiked=true");
});

Test("10.5 PostViews increment and IsApproved visibility on GET /PostDetails", async () =>
{
    var repo = new FakePostRepository();
    repo.PostsStore[1] = new Posts { PID = 1, UID = 5, PostTitle = "Pending", IsApproved = 0, PostViews = 10 };
    var mgr = new PostManager(repo);

    var anon = TestHelpers.AttachUser(new PostController(mgr), new ClaimsPrincipal());
    Assert((await anon.GetPost(1)).Result is NotFoundResult, "Anon cannot view unapproved post");
    AssertEqual(0, repo.IncrementViewsCallCount, "Must not increment views when hidden");

    var other = TestHelpers.AttachUser(new PostController(mgr), TestHelpers.CreatePrincipal(99));
    Assert((await other.GetPost(1)).Result is NotFoundResult, "Other member cannot view unapproved post");

    var owner = TestHelpers.AttachUser(new PostController(mgr), TestHelpers.CreatePrincipal(5));
    var ownerRes = await owner.GetPost(1);
    Assert(ownerRes.Result is OkObjectResult okOwner && okOwner.Value is Posts op && op.PostViews == 11, "Owner can view unapproved post and views increment");

    var admin = TestHelpers.AttachUser(new PostController(mgr), TestHelpers.CreatePrincipal(1, "Admin", "admin@example.com", "Admin"));
    var adminRes = await admin.GetPost(1);
    Assert(adminRes.Result is OkObjectResult, "Admin can view unapproved post");
    AssertEqual(2, repo.IncrementViewsCallCount, "Views should increment for authorized viewers");
});

Test("10.6 SearchPosts validates paging, parameterizes filters, allowlists sort, gates includeUnapproved", async () =>
{
    int callIdx = 0;
    var db = new FakeDatabaseContext((_, _, _) =>
    {
        callIdx++;
        if (callIdx % 2 == 1)
        {
            return new[] { 25 };
        }

        return new[] { new Posts { PID = 1, PostTitle = "Hi", IsApproved = 1 } };
    });
    var repo = new PostRepository(db);

    await AssertThrowsAsync<ArgumentOutOfRangeException>(() => repo.SearchPosts(null, null, null, 0, 1), "limit=0");
    await AssertThrowsAsync<ArgumentOutOfRangeException>(() => repo.SearchPosts(null, null, null, 101, 1), "limit=101");
    await AssertThrowsAsync<ArgumentOutOfRangeException>(() => repo.SearchPosts(null, null, null, 10, 0), "page=0");

    const string maliciousSort = "PID; DROP TABLE Posts;--";
    PagedResult<Posts> res = await repo.SearchPosts("hello' OR '1'='1", "General", maliciousSort, 10, 2);
    AssertEqual(25, res.TotalCount, "TotalCount");
    AssertEqual(3, res.TotalPages, "TotalPages ceil(25/10)=3");
    AssertEqual(2, res.Page, "Page");

    string itemsSql = db.QueryCalls[1].Query;
    Assert(!itemsSql.Contains("DROP TABLE", StringComparison.OrdinalIgnoreCase), "Malicious sort must NEVER be interpolated");
    Assert(!itemsSql.Contains("OR '1'='1", StringComparison.OrdinalIgnoreCase), "Malicious query must NEVER be interpolated");
    Assert(itemsSql.Contains("@Query") && itemsSql.Contains("@Category"), "Filters must be parameterized");
    Assert(itemsSql.Contains("ORDER BY p.TimeStamp DESC, p.PID DESC", StringComparison.OrdinalIgnoreCase), "Unknown sort must fall back to newest allowlist");

    var fakeRepo = new FakePostRepository();
    var mgr = new PostManager(fakeRepo);
    var memberCtrl = TestHelpers.AttachUser(new PostController(mgr), TestHelpers.CreatePrincipal(42, role: "Member"));
    await memberCtrl.SearchPosts(includeUnapproved: true);
    AssertEqual(false, fakeRepo.LastSearchIncludeUnapproved, "Member must NOT get includeUnapproved=true");

    var adminCtrl = TestHelpers.AttachUser(new PostController(mgr), TestHelpers.CreatePrincipal(1, role: "Admin"));
    await adminCtrl.SearchPosts(includeUnapproved: true);
    AssertEqual(true, fakeRepo.LastSearchIncludeUnapproved, "Admin may request includeUnapproved=true");
});

Test("10.7 PostController.SetPostApproval returns 404 when missing, 200 when updated", async () =>
{
    var repo = new FakePostRepository { SetApprovalReturnValue = 0 };
    var controller = TestHelpers.AttachUser(new PostController(new PostManager(repo)), TestHelpers.CreatePrincipal(1, role: "Admin"));

    Assert(await controller.SetPostApproval(999, new SetPostApprovalRequestDto { IsApproved = false }) is NotFoundResult, "Missing post -> 404");

    repo.SetApprovalReturnValue = 1;
    repo.PostsStore[1] = new Posts { PID = 1, IsApproved = 1 };
    Assert(await controller.SetPostApproval(1, new SetPostApprovalRequestDto { IsApproved = false }) is OkResult, "Existing post -> 200");
    AssertEqual(0, repo.LastApprovalValue, "false must map to 0");
});

// =========================================================================
// Runner
// =========================================================================
int passed = 0;
int failed = 0;

Console.WriteLine("Result | Test");
Console.WriteLine("-------+-------------------------------------------------------------------------------");
foreach (var (name, body) in tests)
{
    try
    {
        await body();
        passed++;
        Console.WriteLine($"[PASS] | {name}");
    }
    catch (Exception ex)
    {
        failed++;
        Console.WriteLine($"[FAIL] | {name}");
        Console.WriteLine($"       | -> {ex.Message}");
    }
}

Console.WriteLine("-------+-------------------------------------------------------------------------------");
Console.WriteLine($"Summary: {passed} passed, {failed} failed, {tests.Count} total.");
return failed == 0 ? 0 : 1;

static string Base64Url(byte[] bytes) =>
    Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
