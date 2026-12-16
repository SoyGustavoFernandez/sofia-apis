-- Least-privilege user for the API: run by hand on the application database (not master), DbUp keeps the admin login.
SET NOCOUNT ON;

-- Paste a password of 16+ characters without ; or quotes, run, and never save or commit it.
DECLARE @password nvarchar(128) = N'';

IF DB_NAME() = N'master'
    THROW 50000, 'Select the application database, not master.', 1;

IF LEN(@password) < 16 OR PATINDEX(N'%[;''"]%', @password) > 0
    THROW 50000, 'Set a password of 16+ characters without ; or quotes.', 1;

DECLARE @sql nvarchar(400) =
    CONCAT(IIF(USER_ID(N'sofia_api') IS NULL, N'CREATE', N'ALTER'), N' USER sofia_api WITH PASSWORD = N''', @password, N'''');
EXEC sys.sp_executesql @sql;

ALTER ROLE db_datareader ADD MEMBER sofia_api;
ALTER ROLE db_datawriter ADD MEMBER sofia_api;
