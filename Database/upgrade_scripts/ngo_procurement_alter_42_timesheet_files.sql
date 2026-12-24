/* ============================================================
   Run this after ngo_procurement_alter_38_hr_page_access.sql (and after alter_39, alter_40 and alter_41 when they are used).

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Timesheets:
     - TsTimesheetFiles: the papers the supervisor attaches to a timesheet, as many as needed. Each has a type: signed timesheet, leave
       request, sick leave or other. The month and the employee are those of the timesheet. A deleted file keeps its row, with who
       deleted it and when.
     - TsLeaveEntries: the approved leave of the month as it was when the timesheet was submitted, so a signed sheet does not change
       when a leave is approved or cancelled later. While a sheet is open the page reads the leave requests themselves (HrVacations).
     - A timesheet is Locked while it has a signed timesheet. A check on one table cannot look into another one, so CK_Ts_Locked is
       removed and the application keeps the rule. The column TsTimesheets.SignedFilePath stays, but is not used any more.
   Signed copies added before are taken over as "signed timesheet". Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
SET NOCOUNT ON;
GO

IF OBJECT_ID(N'dbo.TsTimesheets', N'U') IS NULL OR OBJECT_ID(N'dbo.HrVacations', N'U') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_37_hr_module.sql first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

-- ------------------------------------------------------------ The attached papers
IF OBJECT_ID(N'dbo.TsTimesheetFiles', N'U') IS NULL
    CREATE TABLE dbo.TsTimesheetFiles (
        FileId       INT IDENTITY(1,1) CONSTRAINT PK_TsTimesheetFiles PRIMARY KEY,
        TimesheetId  INT NOT NULL CONSTRAINT FK_TsFile_Timesheet FOREIGN KEY REFERENCES dbo.TsTimesheets (TimesheetId),
        FileType     VARCHAR(20) NOT NULL,
        FileName     NVARCHAR(260) NOT NULL,
        FilePath     NVARCHAR(500) NOT NULL,
        SizeBytes    BIGINT NOT NULL CONSTRAINT DF_TsFile_Size DEFAULT 0,
        UploadedById INT NULL CONSTRAINT FK_TsFile_UploadedBy FOREIGN KEY REFERENCES dbo.Users (UserId),   -- NULL only for copies added before this script
        UploadedAt   DATETIME2 NOT NULL CONSTRAINT DF_TsFile_At DEFAULT SYSDATETIME(),
        DeletedById  INT NULL CONSTRAINT FK_TsFile_DeletedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        DeletedAt    DATETIME2 NULL,
        CONSTRAINT CK_TsFile_Type CHECK (FileType IN ('SignedTimesheet', 'LeaveRequest', 'SickLeave', 'Other')),
        CONSTRAINT CK_TsFile_Deleted CHECK ((DeletedAt IS NULL AND DeletedById IS NULL) OR (DeletedAt IS NOT NULL AND DeletedById IS NOT NULL))
    );
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_TsFile_Timesheet')
    CREATE INDEX IX_TsFile_Timesheet ON dbo.TsTimesheetFiles (TimesheetId, FileType);
GO

INSERT INTO dbo.TsTimesheetFiles (TimesheetId, FileType, FileName, FilePath, UploadedAt)
SELECT t.TimesheetId, 'SignedTimesheet', N'Signed timesheet' + RIGHT(t.SignedFilePath, CHARINDEX(N'.', REVERSE(t.SignedFilePath))), t.SignedFilePath,
       ISNULL(t.UpdatedAt, SYSDATETIME())
FROM dbo.TsTimesheets t
WHERE t.SignedFilePath IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM dbo.TsTimesheetFiles f WHERE f.FilePath = t.SignedFilePath);
GO

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_Ts_Locked' AND parent_object_id = OBJECT_ID(N'dbo.TsTimesheets'))
    ALTER TABLE dbo.TsTimesheets DROP CONSTRAINT CK_Ts_Locked;
GO

-- ------------------------------------------------------------ The leave of a submitted timesheet
IF OBJECT_ID(N'dbo.TsLeaveEntries', N'U') IS NULL
BEGIN
    BEGIN TRANSACTION;
    CREATE TABLE dbo.TsLeaveEntries (
        LeaveEntryId INT IDENTITY(1,1) CONSTRAINT PK_TsLeaveEntries PRIMARY KEY,
        TimesheetId  INT NOT NULL CONSTRAINT FK_TsLeave_Timesheet FOREIGN KEY REFERENCES dbo.TsTimesheets (TimesheetId) ON DELETE CASCADE,
        LeaveType    VARCHAR(20) NOT NULL,
        EntryDate    DATE NOT NULL,
        Hours        DECIMAL(5,2) NOT NULL,
        CONSTRAINT UQ_TsLeave_Day UNIQUE (TimesheetId, EntryDate),
        CONSTRAINT CK_TsLeave_Type CHECK (LeaveType IN ('Annual', 'Sick', 'Unpaid', 'Emergency', 'Maternity', 'Other')),
        CONSTRAINT CK_TsLeave_Hours CHECK (Hours >= 0 AND Hours <= 24)
    );

    -- the sheets already submitted get the leave that is approved now: a normal working day each (standard hours / working days)
    WITH n AS (SELECT TOP (31) ROW_NUMBER() OVER (ORDER BY (SELECT 1)) - 1 AS i FROM sys.all_objects),
    d AS (
        SELECT t.TimesheetId, t.UserId, x.D,
               CASE WHEN ',' + REPLACE(s.WeekendDays, ' ', '') + ',' LIKE '%,' +
                    CASE DATEDIFF(DAY, '19000107', x.D) % 7 WHEN 0 THEN 'Sunday' WHEN 1 THEN 'Monday' WHEN 2 THEN 'Tuesday' WHEN 3 THEN 'Wednesday'
                         WHEN 4 THEN 'Thursday' WHEN 5 THEN 'Friday' ELSE 'Saturday' END + ',%' THEN 0 ELSE 1 END AS Works,
               s.StandardMonthlyHours
        FROM dbo.TsTimesheets t
        CROSS JOIN dbo.HrSettings s
        CROSS JOIN n
        CROSS APPLY (SELECT DATEADD(DAY, n.i, DATEFROMPARTS(t.[Year], t.[Month], 1)) AS D) x
        WHERE t.Status IN ('Submitted', 'Approved', 'Locked') AND MONTH(x.D) = t.[Month]
    ),
    w AS (SELECT d.*, SUM(d.Works) OVER (PARTITION BY d.TimesheetId) AS WorkingDays FROM d)
    INSERT INTO dbo.TsLeaveEntries (TimesheetId, LeaveType, EntryDate, Hours)
    SELECT w.TimesheetId, MIN(v.LeaveType), w.D, MIN(ROUND(w.StandardMonthlyHours / w.WorkingDays, 2))
    FROM w
    JOIN dbo.HrVacations v ON v.UserId = w.UserId AND v.Status = 'Approved' AND w.D BETWEEN v.StartDate AND v.EndDate
    WHERE w.Works = 1
    GROUP BY w.TimesheetId, w.D;
    COMMIT;
END
GO

SELECT (SELECT COUNT(*) FROM dbo.TsTimesheetFiles) AS TimesheetFiles,
       (SELECT COUNT(*) FROM dbo.TsLeaveEntries) AS LeaveEntries,
       (SELECT COUNT(*) FROM sys.check_constraints WHERE name = N'CK_Ts_Locked') AS OldLockRule_MustBe0;
GO
SET NOEXEC OFF;
GO
