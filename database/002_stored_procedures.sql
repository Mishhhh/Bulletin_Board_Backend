-- Bulletin Board baseline stored procedures (Phase 2)
-- Idempotent T-SQL using CREATE OR ALTER PROCEDURE.
-- Covers all 10 stored procedures referenced by DataAccess repositories.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

-- 1. dbo.AddPost: inserts a post and returns the newly generated PID.
CREATE OR ALTER PROCEDURE dbo.AddPost
    @PostDetails NVARCHAR(MAX),
    @PostTitle   NVARCHAR(200),
    @UID         INT,
    @Category    NVARCHAR(100),
    @ImageUrl    NVARCHAR(500) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.Posts (UID, PostTitle, PostDetails, Likes, PostViews, Category, TimeStamp, IsApproved, ImageUrl)
    VALUES (@UID, @PostTitle, @PostDetails, 0, 0, @Category, SYSUTCDATETIME(), 1, @ImageUrl);

    SELECT CAST(SCOPE_IDENTITY() AS INT) AS PID;
END;
GO

-- 2. dbo.DeletePost: cascades deletes inside a transaction and returns deleted post count (0 or 1).
CREATE OR ALTER PROCEDURE dbo.DeletePost
    @PID INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRANSACTION;
        DELETE FROM dbo.Likes WHERE PID = @PID;
        DELETE FROM dbo.Comments WHERE PID = @PID;

        SET NOCOUNT OFF;
        DELETE FROM dbo.Posts WHERE PID = @PID;
    COMMIT TRANSACTION;
END;
GO

-- 3. dbo.GetPosts: paged post list with live Likes count computed from dbo.Likes.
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

-- 4. dbo.GetCategories: distinct category names currently used by posts.
CREATE OR ALTER PROCEDURE dbo.GetCategories
AS
BEGIN
    SET NOCOUNT ON;

    SELECT DISTINCT Category
    FROM dbo.Posts
    ORDER BY Category ASC;
END;
GO

-- 5. dbo.GetPost: single post by PID with live Likes count computed from dbo.Likes.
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

-- 6. dbo.DeleteUser: cascades deletes inside a transaction and returns deleted user count (0 or 1).
CREATE OR ALTER PROCEDURE dbo.DeleteUser
    @UID INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRANSACTION;
        DELETE FROM dbo.Likes
        WHERE UID = @UID
           OR PID IN (SELECT PID FROM dbo.Posts WHERE UID = @UID);

        DELETE FROM dbo.Comments
        WHERE UID = @UID
           OR PID IN (SELECT PID FROM dbo.Posts WHERE UID = @UID);

        DELETE FROM dbo.Posts
        WHERE UID = @UID;

        SET NOCOUNT OFF;
        DELETE FROM dbo.Users
        WHERE UID = @UID;
    COMMIT TRANSACTION;
END;
GO

-- 7. dbo.GetUser: returns user records explicitly omitting Password.
CREATE OR ALTER PROCEDURE dbo.GetUser
AS
BEGIN
    SET NOCOUNT ON;

    SELECT UID, Name, Email, PhoneNo, IsActive
    FROM dbo.Users
    ORDER BY UID ASC;
END;
GO

-- 8. dbo.GetPassword: deprecated compatibility stub.
-- Authentication now verifies PBKDF2-SHA256 hashes in the application layer via IUserRepository.GetUserByEmail.
-- Never compares plaintext passwords and never returns Password values.
CREATE OR ALTER PROCEDURE dbo.GetPassword
    @Email    NVARCHAR(256),
    @Password NVARCHAR(512)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT CAST(0 AS INT) AS UID;
END;
GO

-- 9. dbo.GetUserEmails: returns user email directory explicitly omitting Password.
CREATE OR ALTER PROCEDURE dbo.GetUserEmails
AS
BEGIN
    SET NOCOUNT ON;

    SELECT UID, Name, Email, PhoneNo, IsActive
    FROM dbo.Users
    ORDER BY Email ASC;
END;
GO

-- 10. dbo.UpdateUser: updates user profile/password fields and returns affected row count.
CREATE OR ALTER PROCEDURE dbo.UpdateUser
    @UID      INT,
    @Name     NVARCHAR(100),
    @Email    NVARCHAR(256),
    @Password NVARCHAR(512),
    @PhoneNo  INT,
    @IsActive INT
AS
BEGIN
    SET NOCOUNT OFF;

    UPDATE dbo.Users
    SET Name     = @Name,
        Email    = @Email,
        Password = @Password,
        PhoneNo  = @PhoneNo,
        IsActive = @IsActive
    WHERE UID = @UID;
END;
GO
