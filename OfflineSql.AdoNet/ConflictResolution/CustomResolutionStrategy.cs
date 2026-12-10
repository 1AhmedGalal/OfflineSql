using OfflineSql.AdoNet.Entities;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OfflineSql.AdoNet.ConflictResolution
{
    public abstract class CustomResolutionStrategy : IResolutionStrategy
    {

        public abstract void ResolveSteps(ref ConcurrentDictionary<Guid, ConcurrentBag<Conflict>> conflicts);

        public Result Resolve(ref ConcurrentDictionary<Guid, ConcurrentBag<Conflict>> conflicts, ref bool canExecuteSafeCommand, string connectionString)
        {
            ResolveSteps(ref conflicts);

            return new Result();
        }
    }
}
