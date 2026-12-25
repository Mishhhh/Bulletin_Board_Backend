-- Bulletin Board development seed data (Phase 2)
-- Idempotent script for local development ONLY.
--
-- IMPORTANT: No hardcoded passwords or password hashes are included in this script.
-- Register a real local dev user via POST /api/User FIRST (which stores a salted PBKDF2-SHA256 hash),
-- then re-run this script to populate sample community bulletin board posts, comments, and likes.

SET NOCOUNT ON;

DECLARE @SeedUID INT;
SELECT TOP (1) @SeedUID = UID
FROM dbo.Users
ORDER BY UID ASC;

IF @SeedUID IS NULL
BEGIN
    PRINT N'No users found in dbo.Users. Register a user via POST /api/User first, then re-run 003_seed_dev.sql.';
    RETURN;
END;

DECLARE @SamplePosts TABLE
(
    PostTitle   NVARCHAR(200) NOT NULL,
    PostDetails NVARCHAR(MAX) NOT NULL,
    Category    NVARCHAR(100) NOT NULL
);

INSERT INTO @SamplePosts (PostTitle, PostDetails, Category)
VALUES
    (N'Welcome to the Neighborhood Bulletin Board', N'Share local updates, upcoming events, recommendations, and items for neighbors here.', N'Announcements'),
    (N'Weekend Community Park Cleanup', N'Meet at the main entrance this Saturday at 9:00 AM. Gloves and trash bags will be provided.', N'Events'),
    (N'Free Moving Boxes Available', N'About 15 sturdy cardboard boxes available for pickup near Maple Ave this evening.', N'Marketplace'),
    (N'Recommended Local Electrician?', N'Looking for a reliable electrician to inspect an outdoor porch light fixture.', N'Help');

INSERT INTO dbo.Posts (UID, PostTitle, PostDetails, Likes, PostViews, Category, TimeStamp, IsApproved, ImageUrl)
SELECT @SeedUID, sp.PostTitle, sp.PostDetails, 0, 0, sp.Category, SYSUTCDATETIME(), 1, NULL
FROM @SamplePosts AS sp
WHERE NOT EXISTS (
    SELECT 1
    FROM dbo.Posts AS p
    WHERE p.PostTitle = sp.PostTitle AND p.Category = sp.Category
);

DECLARE @WelcomePID INT;
DECLARE @CleanupPID INT;

SELECT TOP (1) @WelcomePID = PID FROM dbo.Posts WHERE PostTitle = N'Welcome to the Neighborhood Bulletin Board' ORDER BY PID ASC;
SELECT TOP (1) @CleanupPID = PID FROM dbo.Posts WHERE PostTitle = N'Weekend Community Park Cleanup' ORDER BY PID ASC;

IF @WelcomePID IS NOT NULL AND NOT EXISTS (
    SELECT 1 FROM dbo.Comments
    WHERE PID = @WelcomePID AND CommentDetails = N'Glad to have a central place for community updates!'
)
BEGIN
    INSERT INTO dbo.Comments (CommentDetails, UID, TimeStamp, PID)
    VALUES (N'Glad to have a central place for community updates!', @SeedUID, SYSUTCDATETIME(), @WelcomePID);
END;

IF @CleanupPID IS NOT NULL AND NOT EXISTS (
    SELECT 1 FROM dbo.Comments
    WHERE PID = @CleanupPID AND CommentDetails = N'Count me in! I can bring extra trash bags.'
)
BEGIN
    INSERT INTO dbo.Comments (CommentDetails, UID, TimeStamp, PID)
    VALUES (N'Count me in! I can bring extra trash bags.', @SeedUID, SYSUTCDATETIME(), @CleanupPID);
END;

IF @WelcomePID IS NOT NULL AND NOT EXISTS (
    SELECT 1 FROM dbo.Likes WHERE UID = @SeedUID AND PID = @WelcomePID
)
BEGIN
    INSERT INTO dbo.Likes (UID, PID)
    VALUES (@SeedUID, @WelcomePID);
END;

IF @CleanupPID IS NOT NULL AND NOT EXISTS (
    SELECT 1 FROM dbo.Likes WHERE UID = @SeedUID AND PID = @CleanupPID
)
BEGIN
    INSERT INTO dbo.Likes (UID, PID)
    VALUES (@SeedUID, @CleanupPID);
END;

PRINT N'Development seed data applied successfully.';
GO
