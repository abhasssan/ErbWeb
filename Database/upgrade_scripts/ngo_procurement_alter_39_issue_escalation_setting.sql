/* ============================================================
   Run this after ngo_procurement_alter_30_activity_issues.sql (on today's databases: after alter_38).
   A new database created with the current ERB6_01_full_database.sql already includes this change: do not run this script there.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Issue escalation on/off, for the whole company (activity issues, alter_30).
   New one-row table ActivityIssueSettings with EscalationOn, OFF (0) by default. Main office turns it on and off on the
   Activity reporting settings page (administrators).
     - OFF: no Escalate button and no automatic escalation. An overdue issue stays with the person who holds it, shows red and
       comes first in the lists; the holder (and the owner) get an Inbox reminder at most once a day per issue; the project
       managers of the project see the overdue issues on the Activity dashboard and can give an issue to another team member.
     - ON: escalation works as before (by hand, and automatically one level up when an issue is past its due date).
   No existing issue is changed: escalated issues stay with whoever holds them now.

   Relations (foreign keys) added: 1 (ActivityIssueSettings.UpdatedById -> Users).
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
SET NOCOUNT ON;
GO

IF OBJECT_ID(N'dbo.ActivityIssues', N'U') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_30_activity_issues.sql first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

IF OBJECT_ID(N'dbo.ActivityIssueSettings', N'U') IS NULL
    CREATE TABLE dbo.ActivityIssueSettings (
        SettingId    TINYINT NOT NULL CONSTRAINT PK_ActivityIssueSettings PRIMARY KEY
                     CONSTRAINT CK_ActivityIssueSettings_One CHECK (SettingId = 1),
        EscalationOn BIT NOT NULL CONSTRAINT DF_ActivityIssueSettings_Escalation DEFAULT 0,
        UpdatedById  INT NULL CONSTRAINT FK_ActivityIssueSettings_UpdatedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        UpdatedAt    DATETIME2(0) NULL
    );
GO

IF NOT EXISTS (SELECT 1 FROM dbo.ActivityIssueSettings)
    INSERT INTO dbo.ActivityIssueSettings (SettingId, EscalationOn) VALUES (1, 0);
GO

SET NOEXEC OFF;
GO

-- Quick check: one row; EscalationOn 0 on a new install
SELECT (SELECT COUNT(*) FROM dbo.ActivityIssueSettings) AS SettingRows,
       (SELECT TOP (1) EscalationOn FROM dbo.ActivityIssueSettings) AS EscalationOn,
       (SELECT COUNT(*) FROM sys.foreign_keys WHERE name = N'FK_ActivityIssueSettings_UpdatedBy') AS NewForeignKey;
GO
