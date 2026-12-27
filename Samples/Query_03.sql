/*
    One query per warning, on temporary tables only: any database, SQL Server 2016 SP2 or later
    Run it with the actual plan on; the name of the warning is above its query
*/

SET NOCOUNT ON

DROP TABLE IF EXISTS #big
DROP TABLE IF EXISTS #wide
DROP TABLE IF EXISTS #keys

CREATE TABLE #big
(
      ID   INT         IDENTITY PRIMARY KEY
    , Code VARCHAR(10) NOT NULL
    , Flag INT         NOT NULL
    , INDEX IX_Code NONCLUSTERED (Code, Flag)
)

INSERT INTO #big (Code, Flag)
SELECT TOP (300000) CHAR(65 + ABS(CHECKSUM(NEWID())) % 6)
                  , 1
FROM sys.all_columns       AS a
CROSS JOIN sys.all_columns AS b

CREATE TABLE #wide
(
      ID   INT
    , Name VARCHAR(4000)
)

INSERT INTO #wide (ID, Name)
SELECT TOP (50000) ID
                 , REPLICATE('a', 30)
FROM #big

CREATE TABLE #keys
(
      ID INT NOT NULL
    , INDEX IX_ID UNIQUE CLUSTERED (ID) WITH (IGNORE_DUP_KEY = ON)
)
GO

-- VariableFromManyRows: about 50,000 rows are read, the last one stays
DECLARE @ID INT

SELECT @ID = ID
FROM #big
WHERE Code = 'A'
GO

-- WideRows: memory for VARCHAR(4000), the data is 30 characters long
-- RECOMPILE: otherwise the server corrects the grant itself on the next run
SELECT *
FROM #wide
ORDER BY Name
OPTION (RECOMPILE)
GO

-- NoDuplicates: the parts of the UNION cannot overlap
SELECT Code
     , CONVERT(VARCHAR(10), ID)
FROM #big
WHERE Code = 'A'

UNION

SELECT Code
     , CONVERT(VARCHAR(10), ID)
FROM #big
WHERE Code = 'B'
GO

-- NoDuplicates: ID is unique, DISTINCT has nothing to remove
SELECT DISTINCT Code
              , CONVERT(VARCHAR(10), ID)
FROM #big
GO

-- RowGoal, in the ResidualIO of the scan: there is no such row, so the whole index is read
SELECT TOP (1) ID
FROM #big
WHERE LEN(Code) > 5
GO

-- DeepPaging: 250,000 rows are read to be skipped
SELECT ID
     , Code
FROM #big
ORDER BY ID
OFFSET 250000 ROWS FETCH NEXT 10 ROWS ONLY
GO

-- ParallelNoGain: the scan is parallel, the hashing above the TOP is not
SELECT MAX(HASHBYTES('SHA2_512', REPLICATE(CONVERT(VARCHAR(10), t.ID), 300)))
FROM (
    SELECT TOP (300000) ID
    FROM #big
    WHERE Flag = 1
) AS t
OPTION (USE HINT ('ENABLE_PARALLEL_PLAN_PREFERENCE'))
GO

-- IgnoreDupKey: 1,000 of 300,000 rows are inserted, a few seconds
INSERT INTO #keys (ID)
SELECT ID % 1000
FROM #big
GO

DROP TABLE IF EXISTS #big
DROP TABLE IF EXISTS #wide
DROP TABLE IF EXISTS #keys
