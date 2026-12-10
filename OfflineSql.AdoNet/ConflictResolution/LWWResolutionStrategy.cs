using Microsoft.Data.SqlClient; // or System.Data.SqlClient depending on your project
using OfflineSql.AdoNet.Entities;
using OfflineSql.AdoNet.SqlResult;
using System;
using System.Collections.Concurrent;
using System.Linq;

namespace OfflineSql.AdoNet.ConflictResolution
{
    internal sealed class LWWResolutionStrategy : IResolutionStrategy
    {
        private readonly object _lock = new object();

        public Result Resolve(ref ConcurrentDictionary<Guid, ConcurrentBag<Conflict>> conflicts, ref bool canExecuteSafeCommand, string connectionString)
        {
            lock (_lock)
            {
                canExecuteSafeCommand = false;

                if (conflicts is null || conflicts.IsEmpty)
                {
                    canExecuteSafeCommand = true;
                    return new Result
                    {
                        ResultType = ResultType.Success,
                        ErrorMessage = null,
                        Conflict = null
                    };
                }

                try
                {
                    foreach (var entry in conflicts)
                    {
                        Guid entityId = entry.Key;
                        ConcurrentBag<Conflict> entityConflicts = entry.Value;

                        if (entityConflicts is null || entityConflicts.IsEmpty)
                        {
                            continue;
                        }

                        Conflict? winningConflict = entityConflicts.FirstOrDefault();

                        if (winningConflict is null)
                        {
                            continue;
                        }

                        if (string.IsNullOrWhiteSpace(winningConflict.Query))
                        {
                            return new Result
                            {
                                ResultType = ResultType.Failed, 
                                ErrorMessage = $"Missing change query for conflicting entity {entityId}.",
                                Conflict = winningConflict
                            };
                        }

                        ExecuteWinningChange(connectionString, winningConflict);
                    }

                    conflicts.Clear();
                    canExecuteSafeCommand = true;

                    return new Result
                    {
                        ResultType = ResultType.Success,
                        ErrorMessage = null,
                        Conflict = null
                    };
                }
                catch (Exception ex)
                {
                    canExecuteSafeCommand = true;
                    conflicts = new ConcurrentDictionary<Guid, ConcurrentBag<Conflict>>();
                    return new Result
                    {
                        ResultType = ResultType.Failed, 
                        ErrorMessage = $"LWW conflict resolution failed: {ex.Message}",
                        Conflict = null
                    };
                }
            }
        }

        private void ExecuteWinningChange(string connectionString, Conflict winningConflict)
        {
            using var connection = new SqlConnection(connectionString);
            connection.Open();

            using var transaction = connection.BeginTransaction();
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = winningConflict.Query;

            command.ExecuteNonQuery();
            transaction.Commit();
        }
    }
}