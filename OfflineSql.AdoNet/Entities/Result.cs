using OfflineSql.AdoNet.SqlResult;

namespace OfflineSql.AdoNet.Entities
{
    /// <summary>
    /// Represents the outcome of an <see cref="OfflineSql"/> operation or conflict resolution pass,
    /// including status, error details, conflict information, and the resulting row version.
    /// </summary>
    public record Result
    {
        /// <summary>
        /// Gets the execution status of the operation.
        /// </summary>
        public ResultType ResultType { get; init; }

        /// <summary>
        /// Gets an error or diagnostic message when the operation fails or encounters a conflict,
        /// or <see langword="null"/> when no message applies.
        /// </summary>
        public string? ErrorMessage { get; init; }

        /// <summary>
        /// Gets the recorded <see cref="Entities.Conflict"/> when <see cref="ResultType"/> indicates a conflict,
        /// or <see langword="null"/> otherwise.
        /// </summary>
        public Conflict? Conflict { get; init; }

        /// <summary>
        /// Gets the <c>OfflineSqlRowVersion</c> byte array returned or observed by the operation.
        /// </summary>
        public byte[] CurrentRowVersion { get; init; } = null!;

        /// <summary>
        /// Initializes a new instance of the <see cref="Result"/> record with default success values
        /// (<see cref="ResultType.Success"/>, <see langword="null"/> error and conflict, and <see langword="null"/> row version).
        /// </summary>
        public Result()
        {
            ResultType = ResultType.Success;
            ErrorMessage = null;
            Conflict = null;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="Result"/> record with explicit outcome values.
        /// </summary>
        /// <param name="resultType">The execution status of the operation.</param>
        /// <param name="errorMessage">An optional error or conflict description.</param>
        /// <param name="conflict">An optional <see cref="Entities.Conflict"/> instance describing a detected conflict.</param>
        /// <param name="currentRowVersion">The <c>OfflineSqlRowVersion</c> byte array associated with the operation.</param>
        public Result(ResultType resultType, string? errorMessage, Conflict? conflict, byte[] currentRowVersion)
        {
            ResultType = resultType;
            ErrorMessage = errorMessage;
            Conflict = conflict;
            CurrentRowVersion = currentRowVersion;
        }
    }
}