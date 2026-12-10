using OfflineSql.AdoNet.SqlResult;

namespace OfflineSql.AdoNet.Entities
{
    public record Result
    {
        public ResultType ResultType { get; init; }

        public string? ErrorMessage { get; init; }

        public Conflict? Conflict { get; init; }

        public byte[] CurrentRowVersion { get; init; } = null!;

        public Result()
        {
            ResultType = ResultType.Success;
            ErrorMessage = null;
            Conflict = null;
        }

        public Result(ResultType resultType, string? errorMessage, Conflict? conflict, byte[] currentRowVersion)
        {
            ResultType = resultType;
            ErrorMessage = errorMessage;
            Conflict = conflict;
            CurrentRowVersion = currentRowVersion;
        }
    }
}
