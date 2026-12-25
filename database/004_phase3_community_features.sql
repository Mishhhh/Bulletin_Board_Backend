-- Bulletin Board Phase 3 migration: community features, roles, categories, and PhoneNo string migration
-- Idempotent T-SQL script designed to run cleanly after 001_schema.sql and 002_stored_procedures.sql.
-- Preserves 001-003 untouched as the Phase 2 baseline.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

-- 1. Add Users.Role ('Member' | 'Admin') with default 'Member'.
IF COL_LENGTH(N'dbo.Users', N'Role') IS NULL
BEGIN
    ALTER TABLE dbo.Users
        ADD Role NVARCHAR(20) NOT NULL
            CONSTRAINT DF_Users_Role DEFAULT (N'Member');
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.check_constraints
    WHERE name = N'CK_Users_Role'
      AND parent_object_id = OBJECT_ID(N'dbo.Users')
)
BEGIN
    ALTER TABLE dbo.Users
        ADD CONSTRAINT CK_Users_Role CHECK (Role IN (N'Member', N'Admin'));
END;
GO

-- 2. Migrate Users.PhoneNo from INT to NVARCHAR(20), preserving existing numeric values.
IF EXISTS (
    SELECT 1
    FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_SCHEMA = N'dbo'
      AND TABLE_NAME = N'Users'
      AND COLUMN_NAME = N'PhoneNo'
      AND DATA_TYPE <> N'nvarchar'
)
BEGIN
    ALTER TABLE dbo.Users
        ALTER COLUMN PhoneNo NVARCHAR(20) NOT NULL;
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.default_constraints dc
    INNER JOIN sys.columns c
        ON c.object_id = dc.parent_object_id
       AND c.column_id = dc.parent_column_id
    WHERE dc.parent_object_id = OBJECT_ID(N'dbo.Users')
      AND c.name = N'PhoneNo'
)
BEGIN
    ALTER TABLE dbo.Users
        ADD CONSTRAINT DF_Users_PhoneNo DEFAULT (N'') FOR PhoneNo;
END;
GO

-- 3. Create dbo.Categories table and seed default + existing post categories.
IF OBJECT_ID(N'dbo.Categories', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Categories
    (
        CategoryId  INT            IDENTITY(1,1) NOT NULL,
        Name        NVARCHAR(100)  NOT NULL,
        Description NVARCHAR(300)  NULL,
        IsActive    BIT            NOT NULL CONSTRAINT DF_Categories_IsActive DEFAULT (1),
        CreatedAt   DATETIME2(7)   NOT NULL CONSTRAINT DF_Categories_CreatedAt DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_Categories PRIMARY KEY CLUSTERED (CategoryId),
        CONSTRAINT UQ_Categories_Name UNIQUE (Name)
    );
END;
GO

DECLARE @DefaultCategories TABLE
(
    Name        NVARCHAR(100) NOT NULL,
    Description NVARCHAR(300) NULL
);

INSERT INTO @DefaultCategories (Name, Description)
VALUES
    (N'Announcements', N'Official community updates and notices.'),
    (N'General',       N'Everyday discussions and neighborhood topics.'),
    (N'Events',        N'Upcoming gatherings, meetups, and activities.'),
    (N'Q&A',           N'Questions, recommendations, and peer help.');

INSERT INTO dbo.Categories (Name, Description)
SELECT dc.Name, dc.Description
FROM @DefaultCategories AS dc
WHERE NOT EXISTS (
    SELECT 1
    FROM dbo.Categories AS c
    WHERE c.Name = dc.Name
);

INSERT INTO dbo.Categories (Name, Description)
SELECT DISTINCT LTRIM(RTRIM(p.Category)), NULL
FROM dbo.Posts AS p
WHERE p.Category IS NOT NULL
  AND LTRIM(RTRIM(p.Category)) <> N''
  AND NOT EXISTS (
      SELECT 1
      FROM dbo.Categories AS c
      WHERE c.Name = LTRIM(RTRIM(p.Category))
  );
GO

-- 4. Add nullable Posts.CategoryId FK -> dbo.Categories(CategoryId) and backfill (keep Posts.Category for compatibility).
IF COL_LENGTH(N'dbo.Posts', N'CategoryId') IS NULL
BEGIN
    ALTER TABLE dbo.Posts
        ADD CategoryId INT NULL;
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.foreign_keys
    WHERE name = N'FK_Posts_Categories'
      AND parent_object_id = OBJECT_ID(N'dbo.Posts')
)
BEGIN
    ALTER TABLE dbo.Posts
        ADD CONSTRAINT FK_Posts_Categories
            FOREIGN KEY (CategoryId) REFERENCES dbo.Categories (CategoryId);
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = N'IX_Posts_CategoryId'
      AND object_id = OBJECT_ID(N'dbo.Posts')
)
BEGIN
    CREATE NONCLUSTERED INDEX IX_Posts_CategoryId ON dbo.Posts (CategoryId);
END;
GO

UPDATE p
SET p.CategoryId = c.CategoryId
FROM dbo.Posts AS p
INNER JOIN dbo.Categories AS c
    ON c.Name = LTRIM(RTRIM(p.Category))
WHERE p.CategoryId IS NULL;
GO

-- 5. Add atomic post-view increment stored procedure.
CREATE OR ALTER PROCEDURE dbo.IncrementPostViews
    @PID INT
AS
BEGIN
    SET NOCOUNT OFF;

    UPDATE dbo.Posts
    SET PostViews = PostViews + 1
    WHERE PID = @PID;
END;
GO

-- 6. Update dbo.GetUser and dbo.GetUserEmails to include Role (still omitting Password).
CREATE OR ALTER PROCEDURE dbo.GetUser
AS
BEGIN
    SET NOCOUNT ON;

    SELECT UID, Name, Email, PhoneNo, IsActive, Role
    FROM dbo.Users
    ORDER BY UID ASC;
END;
GO

CREATE OR ALTER PROCEDURE dbo.GetUserEmails
AS
BEGIN
    SET NOCOUNT ON;

    SELECT UID, Name, Email, PhoneNo, IsActive, Role
    FROM dbo.Users
    ORDER BY Email ASC;
END;
GO

-- 7. Update dbo.GetPosts and dbo.GetPost to include CategoryId and live Likes count from dbo.Likes.
CREATE OR ALTER PROCEDURE dbo.GetPosts
    @limit  INT,
    @offset INT
AS
BEGIN
    SET NOCOUNT ON;

    IF @limit < 1 OR @limit > 100
        THROW 50001, 'Parameter @limit must be between 1 and 100.', 1;

    IF @offset < 0
        THROW 50002, 'Parameter @offset must be greater than or equal to 0.', 1;

    SELECT
        p.PID,
        p.UID,
        p.PostTitle,
        p.PostDetails,
        COALESCE(l.LikeCount, 0) AS Likes,
        p.PostViews,
        p.Category,
        p.CategoryId,
        p.TimeStamp,
        p.IsApproved,
        p.ImageUrl
    FROM dbo.Posts AS p
    LEFT JOIN (
        SELECT PID, COUNT(*) AS LikeCount
        FROM dbo.Likes
        GROUP BY PID
    ) AS l ON l.PID = p.PID
    ORDER BY p.TimeStamp DESC, p.PID DESC
    OFFSET @offset ROWS FETCH NEXT @limit ROWS ONLY;
END;
GO

CREATE OR ALTER PROCEDURE dbo.GetPost
    @PID INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        p.PID,
        p.UID,
        p.PostTitle,
        p.PostDetails,
        COALESCE(l.LikeCount, 0) AS Likes,
        p.PostViews,
        p.Category,
        p.CategoryId,
        p.TimeStamp,
        p.IsApproved,
        p.ImageUrl
    FROM dbo.Posts AS p
    LEFT JOIN (
        SELECT PID, COUNT(*) AS LikeCount
        FROM dbo.Likes
        GROUP BY PID
    ) AS l ON l.PID = p.PID
    WHERE p.PID = @PID;
END;
GO
