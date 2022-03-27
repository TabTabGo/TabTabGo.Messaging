using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TTG.Core.Data.Repository;
using TTG.Core.Services;
using TTG.Messaging.Entities;

namespace TTG.Messaging.Services.Services
{
    public class GroupService : BaseService<Group, int>, IGroupService
    {
        protected override string[] IncludeProperties => new string[] { "Members" };
        public GroupService(IDbProvider repositoryProvider, ILogger<BaseService<Group, int>> logger) : base(repositoryProvider, logger)
        {
        }
 
        protected override int GetKey(Group entity) => entity.GroupId;

        protected override Expression<Func<Group, bool>> GetKeyPredicate(int id) => (entity) => entity.GroupId == id;

        public Task AddGroupMember(int groupId, GroupMember member, CancellationToken cancellationToken = default(CancellationToken))
        {
            throw new NotImplementedException();
        }

        public Task AddGroupMembera(int groupId, IEnumerable<GroupMember> members, CancellationToken cancellationToken = default(CancellationToken))
        {
            throw new NotImplementedException();
        }

        public Task DeleteGroupMember(int groupId, int personId, CancellationToken cancellationToken = default(CancellationToken))
        {
            throw new NotImplementedException();
        }

        public Task DeleteGroupMembers(int groupId, IEnumerable<GroupMember> members, CancellationToken cancellationToken = default(CancellationToken))
        {
            throw new NotImplementedException();
        }
    }
}
