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

        public abstract void ResolveSteps();

        public void Resolve(ConcurrentDictionary<Guid, ConcurrentQueue<Conflict>> conflicts)
        {
            ResolveSteps();
        }
    }
}
