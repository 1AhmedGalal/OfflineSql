namespace OfflineSql.AdoNet.Types
{
    /// <summary>
    /// Specifies the conflict resolution strategy used when reconciling offline SQL synchronization conflicts.
    /// </summary>
    public enum ResolutionStrategyType
    {
        /// <summary>
        /// Resolves conflicts using a Last-Writer-Wins (LWW) policy against the database.
        /// </summary>
        LWW = 0,

        /// <summary>
        /// Delegates conflict resolution to a caller-supplied custom callback function.
        /// </summary>
        Custom = 1,
    }
}