using Microsoft.Data.SqlClient;
using OfflineSql.AdoNet.Entities;
using OfflineSql.AdoNet.SqlResult;
using System;
using System.Collections.Concurrent;
using System.Linq;

namespace OfflineSql.AdoNet.ConflictResolution
{
    /// <summary>
    /// Implements a Last-Writer-Wins (LWW) strategy for resolving synchronization conflicts by applying
    /// the selected conflicting change against SQL Server.
    /// </summary>
    internal sealed class LWWResolutionStrategy : IResolutionStrategy
    {
        /// <summary>
        /// Synchronizes access to <see cref="Resolve"/> so conflict resolution runs serially.
        /// </summary>
        private readonly object _lock = new object();

        /// <summary>
        /// Resolves recorded synchronization conflicts using a Last-Writer-Wins approach and updates
        /// whether safe commands can execute.
        /// </summary>
        /// <param name="conflicts">
        /// A thread-safe dictionary mapping entity identifiers to bags of detected <see cref="Conflict"/> instances.
        /// Cleared on success, or replaced with a new empty dictionary if an unhandled exception occurs.
        /// </param>
        /// <param name="canExecuteSafeCommand">
        /// When passed by reference, set to <see langword="false"/> during resolution and restored to
        /// <see langword="true"/> when no conflicts remain or after resolution finishes or throws.
        /// </param>
        /// <param name="connectionString">
        /// The SQL Server connection string used to execute the winning conflict query.
        /// </param>
        /// <returns>
        /// A <see cref="Result"/> indicating whether all conflicts were resolved or describing why resolution failed.
        /// </returns>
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

        /// <summary>
        /// Opens a SQL Server connection, starts a transaction, and executes the winning conflict's SQL query.
        /// </summary>
        /// <param name="connectionString">The SQL Server connection string for the target database.</param>
        /// <param name="winningConflict">The <see cref="Conflict"/> whose <see cref="Conflict.Query"/> will be executed.</param>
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