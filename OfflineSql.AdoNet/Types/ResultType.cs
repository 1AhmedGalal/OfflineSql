namespace OfflineSql.AdoNet.SqlResult
{
    /// <summary>
    /// Specifies the outcome status of an <see cref="Entities.Result"/> returned by an offline SQL operation
    /// or conflict resolution pass.
    /// </summary>
    public enum ResultType
    {
        /// <summary>
        /// The operation or conflict resolution pass completed without errors or unresolved conflicts.
        /// </summary>
        Success = 0,

        /// <summary>
        /// The operation or conflict resolution pass encountered an error or invalid state.
        /// </summary>
        Failed = 1,

        /// <summary>
        /// The operation detected a synchronization conflict and recorded a <see cref="Entities.Conflict"/> entry.
        /// </summary>
        Conflict = 2,
    }
}