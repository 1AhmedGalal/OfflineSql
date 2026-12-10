using OfflineSql.AdoNet.Entities;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OfflineSql.AdoNet.ConflictResolution
{
    internal sealed class UserPromptingResolutionStrategy : IResolutionStrategy
    {
        public void Resolve(ConcurrentDictionary<Guid, ConcurrentQueue<Conflict>> conflicts)
        {

        }
    }
}
