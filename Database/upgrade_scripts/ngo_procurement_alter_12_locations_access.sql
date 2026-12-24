/* ============================================================
   Run this after ngo_procurement_alter_11_units_frequency.sql.
   A new database created with the current ERB6_01_full_database.sql already includes this change: do not run this script there.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Access by location:
     1) Locations : IsMainOffice
     2) Users     : LocationId (the user's location)
     3) AccessSettings : one row; the location rule starts OFF

   Nothing changes for users until an administrator turns the rule on
   (Administration > Location access). No document is changed by this script.
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'dbo.Units', N'U') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_11_units_frequency.sql first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

IF COL_LENGTH(N'dbo.Locations', N'IsMainOffice') IS NULL
    ALTER TABLE dbo.Locations ADD IsMainOffice BIT NOT NULL CONSTRAINT DF_Locations_IsMainOffice DEFAULT (0);
GO

IF COL_LENGTH(N'dbo.Users', N'LocationId') IS NULL
    ALTER TABLE dbo.Users ADD LocationId INT NULL CONSTRAINT FK_Users_Location FOREIGN KEY REFERENCES dbo.Locations (LocationId);
GO

IF OBJECT_ID(N'dbo.AccessSettings', N'U') IS NULL
    CREATE TABLE dbo.AccessSettings (
        SettingId      TINYINT NOT NULL CONSTRAINT PK_AccessSettings PRIMARY KEY
                       CONSTRAINT CK_AccessSettings_OneRow CHECK (SettingId = 1),
        LocationRuleOn BIT NOT NULL CONSTRAINT DF_AccessSettings_RuleOn DEFAULT (0)
    );
GO

IF NOT EXISTS (SELECT 1 FROM dbo.AccessSettings)
    INSERT INTO dbo.AccessSettings (SettingId, LocationRuleOn) VALUES (1, 0);
GO

SELECT N'Location access is ready. The rule is ' +
       CASE WHEN LocationRuleOn = 1 THEN N'ON.' ELSE N'OFF.' END AS Result
FROM dbo.AccessSettings;
GO

SET NOEXEC OFF;
GO
