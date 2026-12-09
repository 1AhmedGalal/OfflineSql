using OfflineSql.AdoNet.ConflictResolution;

namespace OfflineSql.AdoNet.SqlResult
{
    public class Result
    {
        public ResultType ResultType { get; set; }

        public string? ErrorMessage { get; set; }

        public Conflict? Conflict { get; set; }

        public Result()
        {
            ResultType = ResultType.Success;
            ErrorMessage = null;
            Conflict = null;
        }

        public Result(ResultType resultType, string? errorMessage, Conflict? conflict)
        {
            ResultType = resultType;
            ErrorMessage = errorMessage;
            Conflict = conflict;
        }
    }
}
