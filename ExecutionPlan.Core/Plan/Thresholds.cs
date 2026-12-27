namespace ExecutionPlan.Core
{
    // The one place that decides "how much is too much": derived warnings (PlanRules) and the diagram's colours. Fixed, the same for every host
    public static class Thresholds
    {
        #region Cardinality estimate

        // Actual / estimated (or the inverse) at or above this counts as a skewed estimate
        public const double SkewRatio = 10.0;
        // The skew colours of the arrows need more than this many rows (actual + estimated)
        public const double SkewMinRows = 100;
        // The derived "cardinality estimate off" warning needs more than this many rows (actual + estimated)
        public const double CardinalityWarningMinRows = 1000;

        #endregion

        #region Residual I/O

        // Rows read must exceed rows returned by this factor ...
        public const double ResidualReadFactor = 2.0;
        // ... and by at least this many rows before residual I/O is reported
        public const double ResidualMinRows = 1000;

        // A scan under a row goal read at least this many times the rows it was expected to ...
        public const double RowGoalFactor = 10.0;
        // ... and at least this many
        public const double RowGoalMinRows = 10000;
        // OFFSET skipped at least this many rows, and more than it returned
        public const double PagingMinRows = 10000;

        #endregion

        #region Parallel thread skew

        // The busiest worker thread must carry at least this multiple of the average rows per thread
        public const double ThreadSkewFactor = 2.0;
        // Thread skew is only reported when the operator produced at least this many rows in total
        public const double ThreadSkewMinRows = 10000;

        #endregion

        #region Lookups and scans

        // A Key / RID Lookup executed (actual, else estimated) at least this often gets a warning
        public const double LookupExecutions = 10000;
        // A Table Scan or Clustered Index Scan with at least this share of the statement cost ...
        public const double ScanCostPercent = 20.0;
        // ... on a table of at least this many rows (TableCardinality, else rows read) gets a warning
        public const double ScanMinTableRows = 10000;
        // ... in a statement of at least this cost
        public const double ScanMinCost = 0.5;

        #endregion

        #region Analysis rules (Analysis/PlanRules.cs)

        // A memory grant of at least this many KB (1 GB) is named with its consumers, and checked for unused memory ...
        public const long LargeGrantKb = 1048576;
        // ... which is reported when the grant is at least this multiple of the memory used
        public const double UnusedGrantFactor = 10.0;
        // Rows of at least this many bytes, in a grant of at least this many KB and this multiple of the memory used, are
        // called too wide when their data is at least this part of the grant
        public const int WideRowBytes = 1000;
        public const long WideRowsGrantKb = 10240;
        public const double WideRowsGrantFactor = 5.0;
        public const double WideRowsGrantShare = 0.1;
        // A UNION or DISTINCT without duplicates, and duplicates IGNORE_DUP_KEY threw away, count from this many rows
        public const long DuplicatesMinRows = 1000;
        // The query waited at least this many ms for its grant
        public const long GrantWaitMs = 100;
        // Compiling the plan took at least this many ms of CPU
        public const double CompileCpuMs = 1000;
        // Local variables and a serial plan are only reported for a statement of at least this cost
        public const double LocalVariablesMinCost = 1.0;
        public const double SerialPlanMinCost = 1.0;
        // A parallel plan of at least this many ms gained nothing when its CPU time is its elapsed time within this share
        public const long ParallelNoGainMs = 100;
        public const double ParallelNoGainShare = 0.1;
        // A Filter is reported unless what is below it is trivial: fewer reads and less time than these (actual) ...
        public const long LateFilterMinReads = 128;
        public const long LateFilterMinElapsedMs = 10;
        // ... or a cost under this (estimated)
        public const double LateFilterMinCost = 1.0;
        // The inner side of a Nested Loops join ran more often than this
        public const long NestedLoopsExecutions = 10000;
        // A lazy table spool with more rebinds and fewer rewinds per rebind than these says so in its Spool warning (PlanRules.Counters.cs)
        public const double LazySpoolMinRebinds = 100;
        public const double LazySpoolRewindFactor = 5;

        #endregion
    }
}
