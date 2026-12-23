/* ============================================================
   Run this after ngo_procurement_alter_31_activity_snapshots.sql (alter_32 is not needed for it).
   A new database created with the current ERB6_01_full_database.sql already includes this change: do not run this script there.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Two changes, both for REPORTING ONLY: they never change accounts, budget amounts or documents.
   They only ADD columns (NULL or with defaults), one table and rules. No existing row is changed or deleted.

   1. Progress entered on a tracker line (ActivityTracking gets):
       ProgressPercent          the % done typed on a line without a target (0 to 100).
       EnteredAchievedQuantity  the quantity achieved so far, typed on a line with a target (BudgetLines.UnitQuantity > 0).
       ProgressEnteredById/At   who typed it and when.
       ProgressReviewed         1 when the follower's supervisor or a project manager confirmed it (0 = "not reviewed").
       ProgressReviewedById/At  who confirmed it and when.
      The achieved quantity of the reviewed progress reports (AchievedQuantity) stays as it is; the app shows the newer of the two.

   2. Voice notes on activity issues (at most two minutes each). IssueAttachments gets:
       Kind            'File' (as before) or 'Voice'; every existing row is a File.
       MimeType        the audio type the phone recorded (audio/webm, audio/ogg or audio/mp4); NULL for older files.
       DurationSeconds the length of a voice note (1 to 125 seconds).
       SizeBytes       the size of the stored file.
       CommentId       the comment a voice note belongs to (NULL for files and for a voice note on the issue itself).
      A voice note must have a type and a duration (CK_IssueAttachments_Voice).
      IssueVoiceListens: who has listened to a voice note (past half of it), once per person and note.

   Relations (foreign keys) added: 5 (progress entered by, progress reviewed by, issue file comment, voice listen file, voice listen user).
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'dbo.IssueAttachments', N'U') IS NULL OR OBJECT_ID(N'dbo.ActivityIssueComments', N'U') IS NULL
   OR COL_LENGTH(N'dbo.ActivityTracking', N'AtRisk') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_29 and alter_30 (and alter_31) first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

-- ------------------------------------------------------------ 1. progress entered on a line
BEGIN TRAN;
IF COL_LENGTH(N'dbo.ActivityTracking', N'ProgressPercent') IS NULL
    ALTER TABLE dbo.ActivityTracking ADD ProgressPercent DECIMAL(5,2) NULL;
IF COL_LENGTH(N'dbo.ActivityTracking', N'EnteredAchievedQuantity') IS NULL
    ALTER TABLE dbo.ActivityTracking ADD EnteredAchievedQuantity DECIMAL(18,2) NULL;
IF COL_LENGTH(N'dbo.ActivityTracking', N'ProgressEnteredById') IS NULL
    ALTER TABLE dbo.ActivityTracking ADD ProgressEnteredById INT NULL;
IF COL_LENGTH(N'dbo.ActivityTracking', N'ProgressEnteredAt') IS NULL
    ALTER TABLE dbo.ActivityTracking ADD ProgressEnteredAt DATETIME2(0) NULL;
IF COL_LENGTH(N'dbo.ActivityTracking', N'ProgressReviewed') IS NULL
    ALTER TABLE dbo.ActivityTracking ADD ProgressReviewed BIT NOT NULL CONSTRAINT DF_ActivityTracking_ProgressReviewed DEFAULT 0 WITH VALUES;
IF COL_LENGTH(N'dbo.ActivityTracking', N'ProgressReviewedById') IS NULL
    ALTER TABLE dbo.ActivityTracking ADD ProgressReviewedById INT NULL;
IF COL_LENGTH(N'dbo.ActivityTracking', N'ProgressReviewedAt') IS NULL
    ALTER TABLE dbo.ActivityTracking ADD ProgressReviewedAt DATETIME2(0) NULL;
COMMIT;
GO

BEGIN TRAN;
IF OBJECT_ID(N'dbo.CK_ActivityTracking_ProgressPercent', N'C') IS NULL
    ALTER TABLE dbo.ActivityTracking ADD CONSTRAINT CK_ActivityTracking_ProgressPercent CHECK (ProgressPercent IS NULL OR ProgressPercent BETWEEN 0 AND 100);
IF OBJECT_ID(N'dbo.CK_ActivityTracking_EnteredQuantity', N'C') IS NULL
    ALTER TABLE dbo.ActivityTracking ADD CONSTRAINT CK_ActivityTracking_EnteredQuantity CHECK (EnteredAchievedQuantity IS NULL OR EnteredAchievedQuantity >= 0);
IF OBJECT_ID(N'dbo.FK_ActivityTracking_ProgressUser', N'F') IS NULL
    ALTER TABLE dbo.ActivityTracking ADD CONSTRAINT FK_ActivityTracking_ProgressUser FOREIGN KEY (ProgressEnteredById) REFERENCES dbo.Users (UserId);
IF OBJECT_ID(N'dbo.FK_ActivityTracking_ReviewUser', N'F') IS NULL
    ALTER TABLE dbo.ActivityTracking ADD CONSTRAINT FK_ActivityTracking_ReviewUser FOREIGN KEY (ProgressReviewedById) REFERENCES dbo.Users (UserId);
COMMIT;
GO

-- ------------------------------------------------------------ 2. voice notes: new columns of IssueAttachments
BEGIN TRAN;
IF COL_LENGTH(N'dbo.IssueAttachments', N'Kind') IS NULL
    ALTER TABLE dbo.IssueAttachments ADD Kind VARCHAR(5) NOT NULL CONSTRAINT DF_IssueAttachments_Kind DEFAULT 'File' WITH VALUES;
IF COL_LENGTH(N'dbo.IssueAttachments', N'MimeType') IS NULL
    ALTER TABLE dbo.IssueAttachments ADD MimeType VARCHAR(60) NULL;
IF COL_LENGTH(N'dbo.IssueAttachments', N'DurationSeconds') IS NULL
    ALTER TABLE dbo.IssueAttachments ADD DurationSeconds SMALLINT NULL;
IF COL_LENGTH(N'dbo.IssueAttachments', N'SizeBytes') IS NULL
    ALTER TABLE dbo.IssueAttachments ADD SizeBytes INT NULL;
IF COL_LENGTH(N'dbo.IssueAttachments', N'CommentId') IS NULL
    ALTER TABLE dbo.IssueAttachments ADD CommentId INT NULL;
COMMIT;
GO

-- the rules of the new columns (a separate batch: the columns must exist when it is compiled)
BEGIN TRAN;
IF OBJECT_ID(N'dbo.CK_IssueAttachments_Kind', N'C') IS NULL
    ALTER TABLE dbo.IssueAttachments ADD CONSTRAINT CK_IssueAttachments_Kind CHECK (Kind IN ('File', 'Voice'));
IF OBJECT_ID(N'dbo.CK_IssueAttachments_Duration', N'C') IS NULL
    ALTER TABLE dbo.IssueAttachments ADD CONSTRAINT CK_IssueAttachments_Duration CHECK (DurationSeconds IS NULL OR DurationSeconds BETWEEN 1 AND 125);
IF OBJECT_ID(N'dbo.CK_IssueAttachments_Voice', N'C') IS NULL
    ALTER TABLE dbo.IssueAttachments ADD CONSTRAINT CK_IssueAttachments_Voice
        CHECK (Kind = 'File' OR (MimeType IN ('audio/webm', 'audio/ogg', 'audio/mp4') AND DurationSeconds IS NOT NULL));
-- no cascade: an issue already deletes its comments and its files (two cascade paths are not allowed)
IF OBJECT_ID(N'dbo.FK_IssueAttachments_Comment', N'F') IS NULL
    ALTER TABLE dbo.IssueAttachments ADD CONSTRAINT FK_IssueAttachments_Comment FOREIGN KEY (CommentId) REFERENCES dbo.ActivityIssueComments (CommentId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_IssueAttachments_Comment')
    CREATE INDEX IX_IssueAttachments_Comment ON dbo.IssueAttachments (CommentId) WHERE CommentId IS NOT NULL;
COMMIT;
GO

-- who listened to a voice note
IF OBJECT_ID(N'dbo.IssueVoiceListens', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.IssueVoiceListens (
        ListenId      INT IDENTITY(1,1) CONSTRAINT PK_IssueVoiceListens PRIMARY KEY,
        AttachmentId  INT NOT NULL CONSTRAINT FK_IssueVoiceListens_Attachment FOREIGN KEY REFERENCES dbo.IssueAttachments (AttachmentId) ON DELETE CASCADE,
        UserId        INT NOT NULL CONSTRAINT FK_IssueVoiceListens_User FOREIGN KEY REFERENCES dbo.Users (UserId),
        ListenedAt    DATETIME2(0) NOT NULL CONSTRAINT DF_IssueVoiceListens_At DEFAULT SYSDATETIME(),
        CONSTRAINT UQ_IssueVoiceListens UNIQUE (AttachmentId, UserId)
    );
END
GO

-- quick check: expect 7, 2, 2, 5, 3, 1, 1
SELECT
    (SELECT COUNT(*) FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.ActivityTracking')
        AND name IN (N'ProgressPercent', N'EnteredAchievedQuantity', N'ProgressEnteredById', N'ProgressEnteredAt',
                     N'ProgressReviewed', N'ProgressReviewedById', N'ProgressReviewedAt')) AS ProgressColumns,
    (SELECT COUNT(*) FROM sys.check_constraints WHERE name IN (N'CK_ActivityTracking_ProgressPercent', N'CK_ActivityTracking_EnteredQuantity')) AS ProgressRules,
    (SELECT COUNT(*) FROM sys.foreign_keys WHERE name IN (N'FK_ActivityTracking_ProgressUser', N'FK_ActivityTracking_ReviewUser')) AS ProgressLinks,
    (SELECT COUNT(*) FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.IssueAttachments')
        AND name IN (N'Kind', N'MimeType', N'DurationSeconds', N'SizeBytes', N'CommentId')) AS VoiceColumns,
    (SELECT COUNT(*) FROM sys.check_constraints WHERE name IN (N'CK_IssueAttachments_Kind', N'CK_IssueAttachments_Duration', N'CK_IssueAttachments_Voice')) AS VoiceRules,
    (SELECT COUNT(*) FROM sys.foreign_keys WHERE name = N'FK_IssueAttachments_Comment') AS CommentLink,
    CASE WHEN OBJECT_ID(N'dbo.IssueVoiceListens', N'U') IS NULL THEN 0 ELSE 1 END AS ListensTable;
GO
SET NOEXEC OFF;
GO
