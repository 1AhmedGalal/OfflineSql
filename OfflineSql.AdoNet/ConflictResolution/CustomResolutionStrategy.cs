using OfflineSql.AdoNet.Entities;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using OfflineSql.AdoNet.SqlResult;

namespace OfflineSql.AdoNet.ConflictResolution
{
    /// <summary>
    /// Implements <see cref="IResolutionStrategy"/> by delegating conflict resolution to a caller-supplied callback function.
    /// </summary>
    internal class CustomResolutionStrategy : IResolutionStrategy
    {
        /// <summary>
        /// Synchronizes access to <see cref="Resolve"/> so conflict resolution runs serially.
        /// </summary>
        private readonly object _lock = new object();

        /// <summary>
        /// The custom delegate invoked to resolve detected synchronization conflicts.
        /// </summary>
        private readonly Func<ConcurrentDictionary<Guid, ConcurrentBag<Conflict>>, Result> _resolveFunc;

        /// <summary>
        /// Initializes a new instance of the <see cref="CustomResolutionStrategy"/> class with the specified resolution delegate.
        /// </summary>
        /// <param name="resolveFunc">
        /// A delegate that receives the dictionary of entity conflicts and returns a <see cref="Result"/> describing the outcome.
        /// </param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="resolveFunc"/> is <see langword="null"/>.</exception>
        internal CustomResolutionStrategy(Func<ConcurrentDictionary<Guid, ConcurrentBag<Conflict>>, Result> resolveFunc)
        {
            _resolveFunc = resolveFunc ?? throw new ArgumentNullException(nameof(resolveFunc));
        }

        /// <summary>
        /// Resolves recorded synchronization conflicts using the configured callback and restores
        /// <paramref name="canExecuteSafeCommand"/> upon completion.
        /// </summary>
        /// <param name="conflicts">
        /// A thread-safe dictionary mapping entity identifiers to bags of detected <see cref="Conflict"/> instances.
        /// </param>
        /// <param name="canExecuteSafeCommand">
        /// When passed by reference, set to <see langword="false"/> while resolution runs and set to
        /// <see langword="true"/> when no conflicts exist or after the custom delegate completes.
        /// </param>
        /// <param name="connectionString">
        /// The database connection string passed to the strategy; not used directly by <see cref="CustomResolutionStrategy"/>.
        /// </param>
        /// <returns>
        /// A <see cref="Result"/> indicating success when no conflicts exist, or the <see cref="Result"/> returned by <c>_resolveFunc</c>.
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

                Result result = _resolveFunc(conflicts);
                canExecuteSafeCommand = true;

                return result;
            }
        }
    }
}