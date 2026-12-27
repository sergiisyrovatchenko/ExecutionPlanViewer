SET NOCOUNT ON
SET TRAN ISOLATION LEVEL READ UNCOMMITTED

DECLARE @DatabaseNames NVARCHAR(MAX) --= N'DB1,DB2,DB3'
      , @StartDate     DATETIME      = DATEADD(DAY, -7, GETUTCDATE())
      , @EndDate       DATETIME      = DATEADD(DAY, 1, GETUTCDATE())

DROP TABLE IF EXISTS #tblStats

CREATE TABLE #tblStats
(
      [db_name]           NVARCHAR(256)
    , [query_id]          BIGINT        NULL
    , [first_exec_time]   DATETIME      NOT NULL
    , [total_duration_ms] BIGINT
)

INSERT INTO #tblStats
(
      [db_name]
    , [query_id]
    , [first_exec_time]
    , [total_duration_ms]
)
SELECT [db_name]           = DB_NAME()
     , [query_id]          = p.[query_id]
     , [first_exec_time]   = MIN(s.[first_exec_time])
     , [total_duration_ms] = SUM(s.[total_duration_ms])
FROM (
    SELECT [plan_id]           = s.[plan_id]
         , [first_exec_time]   = CAST(MIN(s.[first_execution_time]) AS DATETIME)
         , [errors]            = SUM(CASE WHEN s.[execution_type] IN (3, 4) THEN s.[count_executions] ELSE 0 END)
         , [total_duration_ms] = SUM(CAST(s.[count_executions] * (s.[avg_duration] / 1000) AS BIGINT))
    FROM sys.query_store_runtime_stats AS s WITH (NOLOCK)
    WHERE s.[runtime_stats_interval_id] BETWEEN @min_interval_id AND @max_interval_id
        AND s.[plan_id] IN (
                SELECT DISTINCT s.[plan_id]
                FROM sys.query_store_runtime_stats AS s WITH (NOLOCK)
                WHERE s.[runtime_stats_interval_id] BETWEEN @min_interval_id AND @max_interval_id
                    AND s.[count_executions] > 0
            )
    GROUP BY s.[plan_id]
) AS s
JOIN sys.query_store_plan AS p WITH (NOLOCK, FORCESEEK) ON p.[plan_id] = s.[plan_id]
GROUP BY p.[query_id]

SELECT TOP (1000) [db_name]  = s.[db_name]
                , [query_id] = q.[query_id]
                , [RN]       = ROW_NUMBER() OVER (PARTITION BY p.[query_id] ORDER BY ISNULL(p.[last_execution_time], p.[last_compile_start_time]) DESC)
                , [errors]   = NULLIF(s.[errors], 0)
FROM #tblStats      AS s
JOIN #tblQueries    AS q ON q.[query_id] = s.[query_id]
                        AND q.[db_name] = s.[db_name]
LEFT JOIN #tblWaits AS w ON w.[query_id] = s.[query_id]
                        AND w.[db_name] = s.[db_name]
WHERE [state] = 0
    AND ISNULL(HAS_DBACCESS([name]), 0) = 1
    AND (
            ISNULL(@DatabaseNames, '') = ''
        OR
            [name] IN (SELECT TRIM(ss.[value]) FROM STRING_SPLIT(@DatabaseNames, ',') AS ss)
    )
ORDER BY s.[total_cpu_time_ms] DESC
OPTION (RECOMPILE)
