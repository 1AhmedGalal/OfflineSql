using OfflineSql.AdoNet.Entities;
using System.Collections.Concurrent;

namespace OfflineSql.AdoNet.ConflictResolution
{
    internal interface IResolutionStrategy
    {
        public Result Resolve(ref ConcurrentDictionary<Guid, ConcurrentBag<Conflict>> conflicts, ref bool canExecuteSafeCommand, string connectionString);
    }
}
