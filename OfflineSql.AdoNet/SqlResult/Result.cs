namespace OfflineSql.AdoNet.SqlResult
{
    public class Result
    {
        public bool Success { get; set; }
        public string? ErrorMessage { get; set; }

        public Result()
        {
            Success = true;
            ErrorMessage = null;
        }

        public Result(bool success, string? errorMessage, object? result)
        {
            Success = success;
            ErrorMessage = errorMessage;
        }
    }
}
