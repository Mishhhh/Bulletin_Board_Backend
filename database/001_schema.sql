-- Bulletin Board baseline schema (Phase 2)
-- Idempotent T-SQL script targeting SQL Server / LocalDB.
-- Column order matches repository INSERT statements (which also specify explicit column lists).

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'dbo.Users', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Users
    (
        UID      INT           IDENTITY(1,1) NOT NULL,
        Name     NVARCHAR(100) NOT NULL,
        Email    NVARCHAR(256) NOT NULL,
        -- Stores PBKDF2-SHA256 hash strings (pbkdf2-sha256$<iters>$<saltB64>$<hashB64>), never plaintext.
        Password NVARCHAR(512) NOT NULL,
        -- Kept as INT for Phase 2 compatibility; migrate to NVARCHAR(20) in Phase 3.
        PhoneNo  INT           NOT NULL,
        IsActive INT           NOT NULL CONSTRAINT DF_Users_IsActive DEFAULT (1),
        CONSTRAINT PK_Users PRIMARY KEY CLUSTERED (UID),
        CONSTRAINT UQ_Users_Email UNIQUE (Email)
    );
END;
GO

IF OBJECT_ID(N'dbo.Posts', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Posts
    (
        PID         INT            IDENTITY(1,1) NOT NULL,
        UID         INT            NOT NULL,
        PostTitle   NVARCHAR(200)  NOT NULL,
        PostDetails NVARCHAR(MAX)  NOT NULL,
        Likes       INT            NOT NULL CONSTRAINT DF_Posts_Likes DEFAULT (0),
        PostViews   INT            NOT NULL CONSTRAINT DF_Posts_PostViews DEFAULT (0),
        Category    NVARCHAR(100)  NOT NULL,
        TimeStamp   DATETIME2(7)   NOT NULL CONSTRAINT DF_Posts_TimeStamp DEFAULT (SYSUTCDATETIME()),
        IsApproved  INT            NOT NULL CONSTRAINT DF_Posts_IsApproved DEFAULT (1),
        ImageUrl    NVARCHAR(500)  NULL,
        CONSTRAINT PK_Posts PRIMARY KEY CLUSTERED (PID),
        CONSTRAINT FK_Posts_Users FOREIGN KEY (UID) REFERENCES dbo.Users (UID)
    );
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Posts_Category' AND object_id = OBJECT_ID(N'dbo.Posts'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Posts_Category ON dbo.Posts (Category);
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Posts_UID' AND object_id = OBJECT_ID(N'dbo.Posts'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Posts_UID ON dbo.Posts (UID);
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Posts_TimeStamp' AND object_id = OBJECT_ID(N'dbo.Posts'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Posts_TimeStamp ON dbo.Posts (TimeStamp DESC, PID DESC);
END;
GO

IF OBJECT_ID(N'dbo.Comments', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Comments
    (
        CID            INT           IDENTITY(1,1) NOT NULL,
        CommentDetails NVARCHAR(MAX) NOT NULL,
        UID            INT           NOT NULL,
        TimeStamp      DATETIME2(7)  NOT NULL CONSTRAINT DF_Comments_TimeStamp DEFAULT (SYSUTCDATETIME()),
        PID            INT           NOT NULL,
        CONSTRAINT PK_Comments PRIMARY KEY CLUSTERED (CID),
        CONSTRAINT FK_Comments_Users FOREIGN KEY (UID) REFERENCES dbo.Users (UID),
        CONSTRAINT FK_Comments_Posts FOREIGN KEY (PID) REFERENCES dbo.Posts (PID)
    );
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Comments_PID' AND object_id = OBJECT_ID(N'dbo.Comments'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Comments_PID ON dbo.Comments (PID);
END;
GO

IF OBJECT_ID(N'dbo.Likes', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Likes
    (
        UID INT NOT NULL,
        PID INT NOT NULL,
        CONSTRAINT PK_Likes PRIMARY KEY CLUSTERED (UID, PID),
        CONSTRAINT FK_Likes_Users FOREIGN KEY (UID) REFERENCES dbo.Users (UID),
        CONSTRAINT FK_Likes_Posts FOREIGN KEY (PID) REFERENCES dbo.Posts (PID)
    );
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Likes_PID' AND object_id = OBJECT_ID(N'dbo.Likes'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Likes_PID ON dbo.Likes (PID);
END;
GO
