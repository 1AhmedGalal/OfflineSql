using OfflineSql.AdoNet.Entities;
using System.Collections.Concurrent;

namespace OfflineSql.AdoNet.ConflictResolution
{
    /// <summary>
    /// Defines a strategy for resolving synchronization conflicts detected during offline SQL operations.
    /// </summary>
    internal interface IResolutionStrategy
    {
        /// <summary>
        /// Resolves recorded synchronization conflicts and determines whether subsequent safe commands can execute.
        /// </summary>
        /// <param name="conflicts">
        /// A thread-safe dictionary mapping entity identifiers to bags of detected <see cref="Conflict"/> instances.
        /// </param>
        /// <param name="canExecuteSafeCommand">
        /// When passed by reference, indicates whether safe commands are allowed to execute after conflict resolution.
        /// </param>
        /// <param name="connectionString">
        /// The database connection string used when resolving conflicts against the target store.
        /// </param>
        /// <returns>
        /// A <see cref="Result"/> describing the outcome of the conflict resolution process.
        /// </returns>
        public Result Resolve(ref ConcurrentDictionary<Guid, ConcurrentBag<Conflict>> conflicts, ref bool canExecuteSafeCommand, string connectionString);
    }
}