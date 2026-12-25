# Bulletin Board Database Setup (Phase 2 & Phase 3)

Idempotent SQL Server / LocalDB scripts reconstructed from the `DataAccess` layer. No production credentials or hardcoded password hashes are stored in these scripts.

## Scripts & Migration Order

| Order | File | Purpose |
|---|---|---|
| 1 | `001_schema.sql` | Phase 2 baseline: creates `dbo.Users`, `dbo.Posts`, `dbo.Comments`, and `dbo.Likes` with primary keys, foreign keys, unique constraints, and indexes. |
| 2 | `002_stored_procedures.sql` | Phase 2 baseline: creates/updates all 10 baseline stored procedures (`dbo.AddPost`, `dbo.DeletePost`, `dbo.GetPosts`, `dbo.GetCategories`, `dbo.GetPost`, `dbo.DeleteUser`, `dbo.GetUser`, `dbo.GetPassword`, `dbo.GetUserEmails`, `dbo.UpdateUser`). |
| 3 | `004_phase3_community_features.sql` | Phase 3 additive migration: adds `Users.Role` (`Member`/`Admin`), migrates `Users.PhoneNo` from `INT` to `NVARCHAR(20)`, creates & seeds `dbo.Categories`, adds/backfills `Posts.CategoryId`, adds `dbo.IncrementPostViews`, and updates `GetUser`/`GetUserEmails`/`GetPosts`/`GetPost`. |
| 4 *(optional, after registering a user)* | `003_seed_dev.sql` | Adds sample community bulletin board posts, comments, and likes **after** you register at least one dev user via `POST /api/User`. |

## LocalDB Setup Steps

1. Start LocalDB (run outside restricted sandboxes):
   ```powershell
   sqllocaldb start MSSQLLocalDB
   ```

2. Create the database (idempotent):
   ```powershell
   sqlcmd -S "(localdb)\MSSQLLocalDB" -E -Q "IF DB_ID(N'Bulletin_Board') IS NULL CREATE DATABASE [Bulletin_Board];"
   ```

3. Apply baseline schema, baseline stored procedures, and Phase 3 migration:
   ```powershell
   sqlcmd -S "(localdb)\MSSQLLocalDB" -E -d Bulletin_Board -i database/001_schema.sql
   sqlcmd -S "(localdb)\MSSQLLocalDB" -E -d Bulletin_Board -i database/002_stored_procedures.sql
   sqlcmd -S "(localdb)\MSSQLLocalDB" -E -d Bulletin_Board -i database/004_phase3_community_features.sql
   ```

4. Configure local secrets and connection string:
   - `Bulletin_Board/appsettings.Development.json` uses:
     ```text
     Server=(localdb)\MSSQLLocalDB;Database=Bulletin_Board;Integrated Security=True;TrustServerCertificate=True;
     ```
   - Set a local JWT signing key (at least 32 UTF-8 bytes) using User Secrets — never commit signing keys:
     ```powershell
     dotnet user-secrets --project Bulletin_Board set "Auth:SigningKey" "<generate-a-random-32+-char-key>"
     ```

5. Start the API, register a real local user via `POST /api/User` (so passwords are stored as salted PBKDF2-SHA256 hashes with role `'Member'`), and then apply optional dev seed data:
   ```powershell
   sqlcmd -S "(localdb)\MSSQLLocalDB" -E -d Bulletin_Board -i database/003_seed_dev.sql
   ```

6. Promote the first local Admin user (required for admin-only category management, post approval, and user directory endpoints):
   ```powershell
   sqlcmd -S "(localdb)\MSSQLLocalDB" -E -d Bulletin_Board -Q "UPDATE dbo.Users SET Role = N'Admin' WHERE Email = N'your-dev-email@example.com';"
   ```
   After promotion, re-authenticate via `POST /api/User/Login` so the issued JWT contains the updated `Admin` role claim.

## Notes

- **Phase 3 runtime & driver upgrade**: `DataAccess` now targets `net10.0` and uses `Microsoft.Data.SqlClient` (replacing deprecated/vulnerable `System.Data.SqlClient 4.8.5` / `NU1903`). Keep `TrustServerCertificate=True` (or configure a trusted TLS cert) in local development connection strings because `Microsoft.Data.SqlClient` defaults to `Encrypt=True`.
- **`Users.PhoneNo` column type**: Migrated from `INT` to `NVARCHAR(20)` in `004_phase3_community_features.sql` (preserving existing numeric values).
- **`dbo.GetPassword`**: Kept as a non-authenticating stub returning `0` for backward compatibility; authentication verifies PBKDF2-SHA256 hashes in the application layer via `IUserRepository.GetUserByEmail`.
- **`Likes` counts**: `dbo.GetPosts`, `dbo.GetPost`, `PostRepository.GetPostByCategory`, and `PostRepository.SearchPosts` compute live `Likes` counts from `dbo.Likes` (`PK_Likes (UID, PID)`). `Posts.Likes` remains on the table for backward compatibility.
- **Role safety**: `UserRepository.UpdateUser` uses parameterized SQL that intentionally excludes `Role` so profile updates cannot escalate privileges.
