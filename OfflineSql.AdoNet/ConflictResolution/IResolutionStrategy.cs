using OfflineSql.AdoNet.Entities;
using System.Collections.Concurrent;

namespace OfflineSql.AdoNet.ConflictResolution
{
    internal interface IResolutionStrategy
    {
        public void Resolve(ConcurrentDictionary<Guid, ConcurrentQueue<Conflict>> conflicts);
    }
}
