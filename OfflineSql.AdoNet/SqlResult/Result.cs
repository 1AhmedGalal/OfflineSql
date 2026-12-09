using OfflineSql.AdoNet.ConflictResolution;

namespace OfflineSql.AdoNet.SqlResult
{
    public class Result
    {
        public ResultType ResultType { get; set; }

        public string? ErrorMessage { get; set; }

        public Conflict? Conflict { get; set; }

        public byte[] CurrentRowVersion { get; set; } = null!;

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
