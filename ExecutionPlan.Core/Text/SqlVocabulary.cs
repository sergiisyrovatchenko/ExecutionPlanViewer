using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ExecutionPlan.Core.Text
{
    // T-SQL word lists in one place so the tools cannot drift apart: the formatter upper-cases from them, the
    // highlighter colours, the anonymizer leaves them alone. Sets for a tool's own syntax rules stay with it
    internal static class SqlVocabulary
    {
        // Reserved words: upper-cased wherever bare (a bare one cannot be a column or an alias), coloured as keywords
        public static readonly HashSet<string> ReservedWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "SELECT", "FROM", "WHERE", "GROUP", "BY", "HAVING", "ORDER", "UNION", "ALL", "EXCEPT", "INTERSECT", "INSERT", "INTO", "VALUES", "UPDATE", "SET", "DELETE", "MERGE",
            "WITH", "OPTION", "DECLARE", "RETURN", "IF", "ELSE", "BEGIN", "END", "WHILE", "EXEC", "EXECUTE", "USE", "GO", "PRINT", "TRY", "CATCH", "THROW", "RAISERROR", "GOTO", "WAITFOR",
            "CREATE", "DROP", "ALTER", "TABLE", "INDEX", "VIEW", "PROCEDURE", "PROC", "FUNCTION", "TRIGGER", "TRUNCATE", "DEALLOCATE", "FETCH", "CURSOR", "FOR", "EXISTS", "PIVOT", "UNPIVOT",
            "INNER", "LEFT", "RIGHT", "FULL", "CROSS", "OUTER", "JOIN", "APPLY", "ON", "AND", "OR", "NOT", "NULL", "IS", "IN", "BETWEEN", "LIKE", "ESCAPE", "ANY", "SOME",
            "DISTINCT", "TOP", "PERCENT", "AS", "CASE", "WHEN", "THEN", "OVER", "PARTITION", "ASC", "DESC", "OFFSET", "COLLATE", "DEFAULT", "IDENTITY", "CONSTRAINT", "UNIQUE", "PRIMARY", "REFERENCES",
            "CLUSTERED", "NONCLUSTERED", "COMMIT", "ROLLBACK", "TRAN", "TRANSACTION", "SAVE", "OPENJSON", "OPENXML", "OPENQUERY", "OPENROWSET", "TABLESAMPLE", "CONVERT", "CAST", "NULLIF", "COALESCE", "IIF", "TRY_CAST", "TRY_CONVERT", "OUTPUT", "ADD"
        };

        // Type names: upper-cased in a type position, coloured, never renamed. TABLE is reserved too, but the anonymizer protects declared types (DECLARE @t TABLE) from this list alone
        public static readonly HashSet<string> TypeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "VARCHAR", "NVARCHAR", "CHAR", "NCHAR", "INT", "INTEGER", "BIGINT", "SMALLINT", "TINYINT", "BIT", "DATETIME", "DATETIME2", "SMALLDATETIME", "DATETIMEOFFSET", "DATE", "TIME",
            "DECIMAL", "NUMERIC", "FLOAT", "REAL", "MONEY", "SMALLMONEY", "XML", "UNIQUEIDENTIFIER", "VARBINARY", "BINARY", "SQL_VARIANT", "TEXT", "NTEXT", "IMAGE", "HIERARCHYID", "GEOGRAPHY", "GEOMETRY", "SYSNAME", "TABLE"
        };

        // Built-in and @@ functions: upper-cased and coloured before "(" (the @@ ones without it); any other name there is a user function
        public static readonly HashSet<string> Functions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "SUM", "MIN", "MAX", "AVG", "COUNT", "COUNT_BIG", "STDEV", "STDEVP", "VAR", "VARP", "GROUPING", "GROUPING_ID", "CHECKSUM_AGG", "STRING_AGG", "STRING_SPLIT",
            "ROW_NUMBER", "RANK", "DENSE_RANK", "NTILE", "LAG", "LEAD", "FIRST_VALUE", "LAST_VALUE", "PERCENT_RANK", "CUME_DIST", "PERCENTILE_CONT", "PERCENTILE_DISC",
            "CAST", "CONVERT", "TRY_CAST", "TRY_CONVERT", "PARSE", "TRY_PARSE", "COALESCE", "NULLIF", "ISNULL", "IIF", "CHOOSE", "ISNUMERIC", "ISDATE", "ISJSON",
            "DATEADD", "DATEDIFF", "DATEDIFF_BIG", "DATEPART", "DATENAME", "DATEFROMPARTS", "DATETIMEFROMPARTS", "DATETIME2FROMPARTS", "EOMONTH", "GETDATE", "GETUTCDATE", "SYSDATETIME", "SYSUTCDATETIME", "SYSDATETIMEOFFSET",
            "SWITCHOFFSET", "TODATETIMEOFFSET", "DAY", "MONTH", "YEAR", "DATETRUNC",
            "DB_NAME", "DB_ID", "OBJECT_NAME", "OBJECT_ID", "OBJECT_SCHEMA_NAME", "SCHEMA_NAME", "SCHEMA_ID", "QUOTENAME", "PARSENAME", "HAS_DBACCESS", "HAS_PERMS_BY_NAME", "COL_NAME", "INDEX_COL", "TYPE_NAME", "USER_NAME", "SUSER_SNAME", "SUSER_NAME", "ORIGINAL_LOGIN", "APP_NAME", "HOST_NAME", "HOST_ID", "SESSION_USER", "SYSTEM_USER", "CURRENT_USER", "CURRENT_TIMESTAMP", "SERVERPROPERTY", "DATABASEPROPERTYEX", "OBJECTPROPERTY", "OBJECTPROPERTYEX", "COLUMNPROPERTY", "INDEXPROPERTY",
            "CONCAT", "CONCAT_WS", "TRIM", "LTRIM", "RTRIM", "LEN", "DATALENGTH", "SUBSTRING", "LEFT", "RIGHT", "CHARINDEX", "PATINDEX", "REPLACE", "REVERSE", "UPPER", "LOWER", "FORMAT", "STUFF", "REPLICATE", "SPACE", "CHAR", "NCHAR", "ASCII", "UNICODE", "STR", "TRANSLATE", "SOUNDEX", "DIFFERENCE", "FORMATMESSAGE",
            "ABS", "CEILING", "FLOOR", "ROUND", "POWER", "SQRT", "SQUARE", "SIGN", "RAND", "EXP", "LOG", "LOG10", "PI", "NEWID", "NEWSEQUENTIALID", "CHECKSUM", "BINARY_CHECKSUM", "HASHBYTES", "COMPRESS", "DECOMPRESS",
            "JSON_VALUE", "JSON_QUERY", "JSON_MODIFY", "OPENJSON", "JSON_OBJECT", "JSON_ARRAY", "ROWCOUNT_BIG", "ERROR_NUMBER", "ERROR_MESSAGE", "ERROR_LINE", "ERROR_PROCEDURE", "ERROR_SEVERITY", "ERROR_STATE", "XACT_STATE", "SCOPE_IDENTITY", "IDENT_CURRENT",
            "@@IDENTITY", "@@ROWCOUNT", "@@ERROR", "@@TRANCOUNT", "@@SPID", "@@VERSION"
        };

        // Everything coloured as a keyword: reserved words, type names and words that are keywords to SSMS but not syntax for the formatter (BACKUP, DBCC, hints, ...)
        public static readonly HashSet<string> HighlightKeywords = Union(ReservedWords, TypeNames, new[]
        {
            "AUTHORIZATION", "BACKUP", "BREAK", "BROWSE", "BULK", "CASCADE", "CHECK", "CHECKPOINT", "CLOSE", "COLUMN", "COMPUTE", "CONTAINS", "CONTINUE", "CURRENT",
            "DATABASE", "DBCC", "DENY", "DISTRIBUTED", "DOUBLE", "ERRLVL", "EXIT", "EXTERNAL", "FILE", "FILLFACTOR", "FOREIGN", "FREETEXT", "GRANT", "HOLDLOCK",
            "IDENTITY_INSERT", "IDENTITYCOL", "KEY", "KILL", "LINENO", "NATIONAL", "NOCHECK", "OF", "OFF", "OFFSETS", "OPEN", "PLAN", "PRECISION", "PUBLIC",
            "READ", "READTEXT", "RECONFIGURE", "REPLICATION", "RESTORE", "RESTRICT", "REVERT", "REVOKE", "ROWCOUNT", "ROWGUIDCOL", "RULE", "SCHEMA", "SEMANTICKEYPHRASETABLE",
            "SETUSER", "SHUTDOWN", "STATISTICS", "TEXTSIZE", "TO", "TSEQUAL", "UPDATETEXT", "USER", "VARYING", "WITHIN", "WRITETEXT", "NOLOCK", "FORCESEEK", "INCLUDE",
            "ROWS", "RANGE", "PRECEDING", "FOLLOWING", "UNBOUNDED", "FIRST", "NEXT", "ONLY", "FILTER", "REBUILD", "REORGANIZE", "ONLINE", "MAXDOP", "RECOMPILE", "OPTIMIZE", "UNKNOWN", "MAX"
        });

        // Words that qualify a JOIN (INNER, LEFT OUTER, CROSS ...): one clause with it for the formatter and the anchor search
        public static readonly HashSet<string> JoinQualifiers = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "INNER", "LEFT", "RIGHT", "FULL", "CROSS", "OUTER" };

        // Optimizer's own names: a prefix and a number (Expr1004, Bmk1000, IsBaseRow1001). ExprDate and KeyAccount are not
        private static readonly Regex OptimizerName = new Regex(@"^(Expr|Bmk|Uniq|Segment|WindowCount|RowNumber|Chk|Union|Partition|Recr|Key|IsBaseRow|Act|Action|Unnamed)\d{4,}$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static bool IsOptimizerName(string name) => OptimizerName.IsMatch(name);

        // A temporary table by the name the statement gives it: [#orders], not tempdb's padded, numbered per session [#orders_____..._00000000000D]
        public static string TableName(string table) => TempTable.Replace(table ?? "", "$1]");

        private static readonly Regex TempTable = new Regex(@"^(\[#[^\]]*?)_{3,}[0-9A-F]+\]$", RegexOptions.CultureInvariant);

        // An index or statistics name without the ids the server puts in it, another on every run: the object's in
        // [_WA_Sys_<column>_<id>], the constraint's in [PK__#orders___<columns><id>], a table variable's in [PK__#<id>__...]
        public static string IndexName(string name) => TempKey.Replace(AutoCreated.Replace(name ?? "", "$1]"), "$1$2$3]");

        private static readonly Regex AutoCreated = new Regex(@"^(\[_WA_Sys_[^\]]+)_[0-9A-F]{8}\]$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        private static readonly Regex TempKey = new Regex(@"^(\[(?:PK|UQ)__#)(?:[0-9A-F]{7}|([^\]]{1,8}))(__[0-9A-F]{8})[0-9A-F]{8}\]$", RegexOptions.CultureInvariant);

        private static HashSet<string> Union(params IEnumerable<string>[] sets)
        {
            var all = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var set in sets) all.UnionWith(set);
            return all;
        }
    }
}
