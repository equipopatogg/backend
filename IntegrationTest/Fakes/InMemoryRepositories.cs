using System.Collections.Concurrent;
using MongoDB.Bson;
using Pactogg.Api.Infrastructure.Audit;
using Pactogg.Api.Infrastructure.Moderation;
using Pactogg.Api.Infrastructure.Storage;
using Pactogg.Api.Modules.Auth.Abstractions;
using Pactogg.Api.Modules.Auth.Domain;
using Pactogg.Api.Modules.Contracts.Abstractions;
using Pactogg.Api.Modules.Contracts.Domain;
using Pactogg.Api.Modules.Evidence.Abstractions;
using Pactogg.Api.Modules.Groups.Abstractions;
using Pactogg.Api.Modules.Groups.Domain;
using Pactogg.Api.Modules.Points.Abstractions;
using Pactogg.Api.Modules.Points.Domain;
using Pactogg.Api.Modules.Votes.Abstractions;
using Pactogg.Api.Modules.Votes.Domain;
using Pactogg.Api.Modules.Commitments.Abstractions;
using Pactogg.Api.Modules.Commitments.Domain;
using Pactogg.Api.Modules.Notifications.Abstractions;
using Pactogg.Api.Modules.Notifications.Domain;
using Pactogg.Api.Modules.Tournaments.Abstractions;
using Pactogg.Api.Modules.Tournaments.Domain;
using EvidenceEntity = Pactogg.Api.Modules.Evidence.Domain.Evidence;

namespace IntegrationTest.Fakes;

public sealed class InMemoryUserRepository : IUserRepository
{
    private readonly ConcurrentDictionary<ObjectId, User> _users = new();

    public IReadOnlyList<User> All() => _users.Values.ToList();

    public async Task<UserStats?> ApplyStatsAsync(ObjectId id, StatsDelta delta, DateTime now, CancellationToken cancellationToken)
    {
        var user = await GetByIdAsync(id, cancellationToken);
        if (user is null)
        {
            return null;
        }

        lock (user)
        {
            user.Stats.Expired += delta.Expired;
            user.Stats.CommitmentsOnTime += delta.CommitmentsOnTime;
            user.Stats.CommitmentsOverdue += delta.CommitmentsOverdue;
            user.Stats.AlignedVotes += delta.AlignedVotes;
            user.Stats.WordIndex = Pactogg.Api.Modules.Reputation.WordIndexCalculator.Compute(user.Stats);
            user.UpdatedAt = now;
            return user.Stats;
        }
    }

    public Task AnonymizeAsync(ObjectId id, DateTime now, CancellationToken cancellationToken)
    {
        if (_users.TryGetValue(id, out var u))
        {
            u.Email = $"eliminado-{id}@pactogg.invalid"; u.PasswordHash = string.Empty; u.GoogleSub = null;
            u.Nickname = "Usuario eliminado"; u.NicknameLower = $"eliminado:{id}"; u.AvatarId = "default"; u.AvatarKey = null; u.AvatarUrl = null;
            u.Status = "deleted"; u.DeletedAt = now; u.UpdatedAt = now;
        }

        return Task.CompletedTask;
    }

    public Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        Task.FromResult(_users.Values.FirstOrDefault(x => x.Email == normalizedEmail && x.DeletedAt is null));

    public Task<User?> GetByIdAsync(ObjectId id, CancellationToken cancellationToken) =>
        Task.FromResult(_users.GetValueOrDefault(id));

    public Task<User?> GetByNicknameAsync(string nicknameLower, CancellationToken cancellationToken) =>
        Task.FromResult(_users.Values.FirstOrDefault(x => x.NicknameLower == nicknameLower && x.DeletedAt is null));

    public Task<User?> GetByGoogleSubAsync(string googleSub, CancellationToken cancellationToken) =>
        Task.FromResult(_users.Values.FirstOrDefault(x => x.GoogleSub == googleSub && x.DeletedAt is null));

    public Task LinkGoogleAsync(ObjectId id, string googleSub, DateTime at, CancellationToken cancellationToken)
    {
        if (_users.TryGetValue(id, out var user))
        {
            user.GoogleSub = googleSub;
            user.EmailVerified = true;
            user.UpdatedAt = at;
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<User>> ListByIdsAsync(IReadOnlyCollection<ObjectId> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<User>>(_users.Values.Where(x => ids.Contains(x.Id)).ToList());

    public Task SetEmailVerifiedAsync(ObjectId id, DateTime at, CancellationToken cancellationToken)
    {
        if (_users.TryGetValue(id, out var user))
        {
            user.EmailVerified = true;
            user.UpdatedAt = at;
        }

        return Task.CompletedTask;
    }

    public Task UpdatePasswordAsync(ObjectId id, string passwordHash, DateTime at, CancellationToken cancellationToken)
    {
        if (_users.TryGetValue(id, out var user))
        {
            user.PasswordHash = passwordHash;
            user.PasswordChangedAt = at;
            user.UpdatedAt = at;
        }

        return Task.CompletedTask;
    }

    public Task UpdateConsentAsync(ObjectId id, string version, DateTime at, CancellationToken cancellationToken)
    {
        if (_users.TryGetValue(id, out var user))
        {
            user.Consent = new ConsentRecord { Version = version, AcceptedAt = at };
        }

        return Task.CompletedTask;
    }

    public Task<User?> UpdateNotificationPreferencesAsync(ObjectId id, NotificationPreferences preferences, DateTime at, CancellationToken cancellationToken)
    {
        if (!_users.TryGetValue(id, out var user))
        {
            return Task.FromResult<User?>(null);
        }

        user.NotificationPreferences = preferences;
        return Task.FromResult<User?>(user);
    }

    public Task<User?> SetAvatarPhotoAsync(ObjectId id, string key, string url, DateTime at, CancellationToken cancellationToken)
    {
        lock (_users)
        {
            if (!_users.TryGetValue(id, out var user))
            {
                return Task.FromResult<User?>(null);
            }

            user.AvatarId = "photo";
            user.AvatarKey = key;
            user.AvatarUrl = url;
            user.UpdatedAt = at;
            return Task.FromResult<User?>(user);
        }
    }

    public Task<User?> UpdateProfileAsync(ObjectId id, string? nickname, string? avatarId, DateTime at, CancellationToken cancellationToken)
    {
        lock (_users)
        {
            if (!_users.TryGetValue(id, out var user))
            {
                return Task.FromResult<User?>(null);
            }

            if (nickname is not null)
            {
                var lower = nickname.ToLowerInvariant();
                if (_users.Values.Any(x => x.Id != id && x.NicknameLower == lower))
                {
                    throw Pactogg.Api.Common.ApiException.Conflict("NICKNAME_ALREADY_EXISTS", "El apodo ya está en uso.");
                }

                user.Nickname = nickname;
                user.NicknameLower = lower;
            }

            if (avatarId is not null)
            {
                user.AvatarId = avatarId;
                user.AvatarKey = null;
                user.AvatarUrl = null;
            }

            user.UpdatedAt = at;
            return Task.FromResult<User?>(user);
        }
    }

    public Task CreateAsync(User user, CancellationToken cancellationToken)
    {
        if (_users.Values.Any(x => x.Email == user.Email))
        {
            throw Pactogg.Api.Common.ApiException.Conflict("EMAIL_ALREADY_EXISTS", "Ya existe una cuenta con ese correo.");
        }

        if (_users.Values.Any(x => x.NicknameLower == user.NicknameLower))
        {
            throw Pactogg.Api.Common.ApiException.Conflict("NICKNAME_ALREADY_EXISTS", "El apodo ya está en uso.");
        }

        _users[user.Id] = user;
        return Task.CompletedTask;
    }

    public Task UpdateLastLoginAsync(ObjectId id, DateTime at, CancellationToken cancellationToken)
    {
        if (_users.TryGetValue(id, out var user))
        {
            user.LastLoginAt = at;
            user.UpdatedAt = at;
        }

        return Task.CompletedTask;
    }
}

public sealed class InMemoryRefreshTokenRepository : IRefreshTokenRepository
{
    private readonly ConcurrentDictionary<ObjectId, RefreshToken> _tokens = new();

    public Task CreateAsync(RefreshToken token, CancellationToken cancellationToken)
    {
        _tokens[token.Id] = token;
        return Task.CompletedTask;
    }

    public Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        Task.FromResult(_tokens.Values.FirstOrDefault(x => x.TokenHash == tokenHash));

    public Task RevokeAsync(ObjectId id, DateTime at, CancellationToken cancellationToken)
    {
        if (_tokens.TryGetValue(id, out var token))
        {
            token.RevokedAt = at;
        }

        return Task.CompletedTask;
    }

    public Task MarkRotatedAsync(ObjectId id, DateTime at, CancellationToken cancellationToken)
    {
        var token = _tokens.Values.FirstOrDefault(x => x.Id == id);
        if (token is not null && token.RevokedAt is null)
        {
            token.RevokedAt = at;
            token.Rotated = true;
        }

        return Task.CompletedTask;
    }

    public Task RevokeAllForUserAsync(ObjectId userId, DateTime at, CancellationToken cancellationToken)
    {
        foreach (var token in _tokens.Values.Where(x => x.UserId == userId))
        {
            token.RevokedAt = at;
        }

        return Task.CompletedTask;
    }
}

public sealed class InMemoryGroupRepository : IGroupRepository
{
    private readonly ConcurrentDictionary<ObjectId, Group> _groups = new();

    public int Count => _groups.Count;

    public Task<Group?> GetByIdAsync(ObjectId id, CancellationToken cancellationToken) =>
        Task.FromResult(_groups.TryGetValue(id, out var g) && g.DeletedAt is null ? g : null);

    public Task<Group?> UpdateAsync(ObjectId id, string name, GroupSettings settings, DateTime now, CancellationToken cancellationToken)
    {
        if (!_groups.TryGetValue(id, out var g) || g.DeletedAt is not null) return Task.FromResult<Group?>(null);
        g.Name = name; g.Settings = settings; g.UpdatedAt = now;
        return Task.FromResult<Group?>(g);
    }

    public Task<Group?> SetInviteAsync(ObjectId id, string inviteCode, bool active, DateTime now, CancellationToken cancellationToken)
    {
        if (!_groups.TryGetValue(id, out var g) || g.DeletedAt is not null) return Task.FromResult<Group?>(null);
        g.InviteCode = inviteCode; g.InviteActive = active; g.UpdatedAt = now;
        return Task.FromResult<Group?>(g);
    }

    public Task SetOwnerAsync(ObjectId id, ObjectId ownerId, DateTime now, CancellationToken cancellationToken)
    {
        if (_groups.TryGetValue(id, out var g)) { g.OwnerId = ownerId; g.UpdatedAt = now; }
        return Task.CompletedTask;
    }

    public Task SoftDeleteAsync(ObjectId id, DateTime now, CancellationToken cancellationToken)
    {
        if (_groups.TryGetValue(id, out var g)) { g.DeletedAt = now; g.InviteActive = false; g.MemberCount = 0; g.UpdatedAt = now; }
        return Task.CompletedTask;
    }

    public Task CreateAsync(Group group, CancellationToken cancellationToken)
    {
        _groups[group.Id] = group;
        return Task.CompletedTask;
    }

    public Task<bool> InviteCodeExistsAsync(string inviteCode, CancellationToken cancellationToken) =>
        Task.FromResult(_groups.Values.Any(x => x.InviteCode == inviteCode));

    public Task<Group?> GetByInviteCodeAsync(string inviteCode, CancellationToken cancellationToken) =>
        Task.FromResult(_groups.Values.FirstOrDefault(x => x.InviteCode == inviteCode && x.InviteActive && x.DeletedAt is null));

    public Task<(IReadOnlyList<Group> Items, bool HasMore)> ListByIdsAsync(
        IReadOnlyCollection<ObjectId> ids,
        string? nameContains,
        int limit,
        ObjectId? cursor,
        CancellationToken cancellationToken)
    {
        var query = _groups.Values.Where(x => ids.Contains(x.Id) && x.DeletedAt is null);
        if (!string.IsNullOrWhiteSpace(nameContains))
        {
            query = query.Where(x => x.Name.Contains(nameContains, StringComparison.OrdinalIgnoreCase));
        }

        if (cursor.HasValue)
        {
            query = query.Where(x => x.Id < cursor.Value);
        }

        var items = query.OrderByDescending(x => x.Id).Take(limit + 1).ToList();
        return Task.FromResult<(IReadOnlyList<Group>, bool)>((items.Take(limit).ToList(), items.Count > limit));
    }

    public Task<Group?> TryIncrementMemberCountAsync(ObjectId id, int maxMembers, DateTime at, CancellationToken cancellationToken)
    {
        lock (_groups)
        {
            if (!_groups.TryGetValue(id, out var group) || group.MemberCount >= maxMembers)
            {
                return Task.FromResult<Group?>(null);
            }

            group.MemberCount++;
            group.UpdatedAt = at;
            return Task.FromResult<Group?>(group);
        }
    }

    public Task DecrementMemberCountAsync(ObjectId id, CancellationToken cancellationToken)
    {
        lock (_groups)
        {
            if (_groups.TryGetValue(id, out var group) && group.MemberCount > 0)
            {
                group.MemberCount--;
            }
        }

        return Task.CompletedTask;
    }

    public Task DeleteAsync(ObjectId id, CancellationToken cancellationToken)
    {
        _groups.TryRemove(id, out _);
        return Task.CompletedTask;
    }
}

public sealed class InMemoryGroupMemberRepository : IGroupMemberRepository
{
    private readonly ConcurrentDictionary<ObjectId, GroupMember> _members = new();

    public Task<GroupMember?> GetAsync(ObjectId groupId, ObjectId userId, CancellationToken cancellationToken) =>
        Task.FromResult(_members.Values.FirstOrDefault(x => x.GroupId == groupId && x.UserId == userId && x.Status == "active"));

    public Task<int> CountActiveGroupsAsync(ObjectId userId, CancellationToken cancellationToken) =>
        Task.FromResult(_members.Values.Count(x => x.UserId == userId && x.Status == "active"));

    public Task<IReadOnlyList<ObjectId>> ListActiveGroupIdsAsync(ObjectId userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ObjectId>>(_members.Values
            .Where(x => x.UserId == userId && x.Status == "active")
            .Select(x => x.GroupId)
            .Distinct()
            .ToList());

    public Task<IReadOnlyList<GroupMember>> ListForUserAsync(ObjectId userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<GroupMember>>(_members.Values.Where(x => x.UserId == userId && x.Status == "active").ToList());

    public Task<(IReadOnlyList<GroupMember> Items, bool HasMore)> ListByGroupAsync(
        ObjectId groupId,
        string? nickPrefix,
        int limit,
        ObjectId? cursor,
        CancellationToken cancellationToken)
    {
        var query = _members.Values.Where(x => x.GroupId == groupId && x.Status == "active");
        if (!string.IsNullOrWhiteSpace(nickPrefix))
        {
            query = query.Where(x => x.NickLower.StartsWith(nickPrefix, StringComparison.Ordinal));
        }

        if (cursor.HasValue)
        {
            query = query.Where(x => x.Id > cursor.Value);
        }

        var items = query.OrderBy(x => x.Id).Take(limit + 1).ToList();
        return Task.FromResult<(IReadOnlyList<GroupMember>, bool)>((items.Take(limit).ToList(), items.Count > limit));
    }

    public Task CreateAsync(GroupMember member, CancellationToken cancellationToken)
    {
        lock (_members)
        {
            if (_members.Values.Any(x => x.GroupId == member.GroupId && x.UserId == member.UserId))
            {
                throw Pactogg.Api.Common.ApiException.Conflict("ALREADY_MEMBER", "Ya perteneces a este grupo.");
            }

            _members[member.Id] = member;
        }

        return Task.CompletedTask;
    }

    public Task UpdateNickLowerAsync(ObjectId userId, string nickLower, CancellationToken cancellationToken)
    {
        foreach (var member in _members.Values.Where(x => x.UserId == userId))
        {
            member.NickLower = nickLower;
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<GroupMember>> ListRankingAsync(ObjectId groupId, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<GroupMember>>(_members.Values
            .Where(x => x.GroupId == groupId && x.Status == "active")
            .OrderByDescending(x => x.PointsBalance)
            .ThenBy(x => x.JoinedAt)
            .Take(limit)
            .ToList());

    public GroupMember? Find(ObjectId groupId, ObjectId userId) =>
        _members.Values.FirstOrDefault(x => x.GroupId == groupId && x.UserId == userId);

    public Task<GroupMember?> GetAnyAsync(ObjectId groupId, ObjectId userId, CancellationToken cancellationToken) =>
        Task.FromResult(Find(groupId, userId));

    public Task<GroupMember?> SetStatusAsync(ObjectId groupId, ObjectId userId, string status, DateTime now, CancellationToken cancellationToken)
    {
        var m = Find(groupId, userId);
        if (m is null) return Task.FromResult<GroupMember?>(null);
        m.Status = status; m.UpdatedAt = now;
        if (status == "active") { m.JoinedAt = now; m.Role = "member"; }
        return Task.FromResult<GroupMember?>(m);
    }

    public Task<GroupMember?> SetRoleAsync(ObjectId groupId, ObjectId userId, string role, DateTime now, CancellationToken cancellationToken)
    {
        var m = Find(groupId, userId);
        if (m is null || m.Status != "active") return Task.FromResult<GroupMember?>(null);
        m.Role = role; m.UpdatedAt = now;
        return Task.FromResult<GroupMember?>(m);
    }

    public Task DeactivateAllAsync(ObjectId groupId, DateTime now, CancellationToken cancellationToken)
    {
        foreach (var m in _members.Values.Where(x => x.GroupId == groupId && x.Status == "active")) { m.Status = "left"; m.UpdatedAt = now; }
        return Task.CompletedTask;
    }

    /// <summary>Solo para pruebas: fija el saldo de un miembro.</summary>
    public void SetBalance(ObjectId groupId, ObjectId userId, int balance)
    {
        var member = _members.Values.First(x => x.GroupId == groupId && x.UserId == userId);
        member.PointsBalance = balance;
    }
}

public sealed class InMemoryContractRepository : IContractRepository
{
    private readonly ConcurrentDictionary<ObjectId, Contract> _contracts = new();
    private readonly InMemoryGroupMemberRepository _members;
    private readonly InMemoryUserRepository _users;
    private readonly InMemoryCommitmentRepository _commitments;
    private readonly InMemoryPointsLedgerRepository _ledger;

    public InMemoryContractRepository(
        InMemoryGroupMemberRepository members,
        InMemoryUserRepository users,
        InMemoryCommitmentRepository commitments,
        InMemoryPointsLedgerRepository ledger)
    {
        _members = members;
        _users = users;
        _commitments = commitments;
        _ledger = ledger;
    }

    public ConcurrentBag<PointsLedgerEntry> Ledger => _ledger.Entries;

    public Task<Contract?> TryRegisterVoteAsync(ObjectId id, ObjectId jurorId, bool legit, DateTime now, CancellationToken cancellationToken)
    {
        lock (_contracts)
        {
            if (!_contracts.TryGetValue(id, out var contract)
                || contract.Status != "voting"
                || !contract.Jurors.Contains(jurorId)
                || contract.Voters.Contains(jurorId))
            {
                return Task.FromResult<Contract?>(null);
            }

            contract.Voters.Add(jurorId);
            if (legit)
            {
                contract.LegitVotes++;
            }
            else
            {
                contract.CheatVotes++;
            }

            contract.Version++;
            contract.UpdatedAt = now;
            return Task.FromResult<Contract?>(contract);
        }
    }

    public Task<(IReadOnlyList<Contract> Items, bool HasMore)> ListPendingVotesAsync(ObjectId jurorId, int limit, ObjectId? cursor, CancellationToken cancellationToken)
    {
        var items = _contracts.Values
            .Where(x => x.Status == "voting" && x.Jurors.Contains(jurorId) && !x.Voters.Contains(jurorId))
            .Where(x => !cursor.HasValue || x.Id < cursor.Value)
            .OrderByDescending(x => x.Id)
            .Take(limit + 1)
            .ToList();
        return Task.FromResult<(IReadOnlyList<Contract>, bool)>((items.Take(limit).ToList(), items.Count > limit));
    }

    public Task<(IReadOnlyList<Contract> Items, bool HasMore)> ListShameAsync(ObjectId groupId, int limit, ObjectId? cursor, CancellationToken cancellationToken)
    {
        var items = _contracts.Values
            .Where(x => x.GroupId == groupId && x.DeletedAt == null && (x.Status == "cheating" || x.Status == "expired"))
            .Where(x => !cursor.HasValue || x.Id < cursor.Value)
            .OrderByDescending(x => x.Id)
            .Take(limit + 1)
            .ToList();
        return Task.FromResult<(IReadOnlyList<Contract>, bool)>((items.Take(limit).ToList(), items.Count > limit));
    }

    public Task<(IReadOnlyList<Contract> Items, bool HasMore)> ListFulfilledAsync(ObjectId groupId, int limit, ObjectId? cursor, CancellationToken cancellationToken)
    {
        var items = _contracts.Values
            .Where(x => x.GroupId == groupId && x.DeletedAt == null && x.Status == "fulfilled")
            .Where(x => !cursor.HasValue || x.Id < cursor.Value)
            .OrderByDescending(x => x.Id)
            .Take(limit + 1)
            .ToList();
        return Task.FromResult<(IReadOnlyList<Contract>, bool)>((items.Take(limit).ToList(), items.Count > limit));
    }

    public async Task<Contract?> ResolveAsync(ObjectId id, string outcome, string resolvedBy, DateTime now, CancellationToken cancellationToken)
    {
        Contract contract;
        lock (_contracts)
        {
            if (!_contracts.TryGetValue(id, out var found) || found.Status != "voting")
            {
                return null;
            }

            contract = found;
            contract.Status = outcome;
            contract.ResolvedBy = resolvedBy;
            contract.ResolvedAt = now;
            contract.UpdatedAt = now;
            contract.Version++;
        }

        var fulfilled = outcome == "fulfilled";
        if (contract.AcceptedBy is ObjectId acceptor && contract.BondRequired > 0)
        {
            if (fulfilled)
            {
                Credit(contract, acceptor, contract.BondRequired, "bond_release", now);
                Credit(contract, acceptor, contract.BondRequired, "reward", now);
            }
            else
            {
                Credit(contract, contract.ChallengerId, contract.BondRequired, "bond_forfeit", now);
            }
        }

        var executor = contract.ExecutorId ?? contract.AcceptedBy ?? contract.TargetId;
        if (executor is ObjectId executorId)
        {
            if (fulfilled && executorId != contract.ChallengerId)
            {
                _commitments.Add(new Commitment
                {
                    Id = ObjectId.GenerateNewId(),
                    GroupId = contract.GroupId,
                    ContractId = contract.Id,
                    DebtorId = contract.ChallengerId,
                    CreditorId = executorId,
                    Description = contract.Reward,
                    Game = contract.Game,
                    Status = "pending",
                    CreatedAt = now,
                    UpdatedAt = now
                });
            }

            var user = await _users.GetByIdAsync(executorId, cancellationToken);
            if (user is not null)
            {
                if (fulfilled)
                {
                    user.Stats.Completed++;
                    user.Stats.Streak++;
                }
                else
                {
                    user.Stats.Cheated++;
                    user.Stats.Streak = 0;
                }
            }
        }

        return contract;
    }

    private void Credit(Contract contract, ObjectId userId, int amount, string type, DateTime now)
    {
        var member = _members.Find(contract.GroupId, userId);
        if (member is null)
        {
            return;
        }

        member.PointsBalance += amount;
        _ledger.Entries.Add(new PointsLedgerEntry
        {
            Id = ObjectId.GenerateNewId(),
            GroupId = contract.GroupId,
            UserId = userId,
            Type = type,
            Amount = amount,
            RefType = "contract",
            RefId = contract.Id,
            BalanceAfter = member.PointsBalance,
            CreatedAt = now
        });
    }

    public Task<IReadOnlyList<Contract>> ListPastDeadlineAsync(DateTime now, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Contract>>(_contracts.Values
            .Where(x => (x.Status == "open" || x.Status == "in_progress") && x.Deadline <= now)
            .Take(limit).ToList());

    public Task<IReadOnlyList<Contract>> ListVotingDueAsync(DateTime now, DateTime reminderThreshold, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Contract>>(_contracts.Values
            .Where(x => x.Status == "voting"
                && (x.VotingEndsAt <= now || x.AdminDeadlineAt <= now || (x.VotingEndsAt <= reminderThreshold && !x.VoteReminderSent)))
            .Take(limit).ToList());

    public Task<Contract?> TryExpireAsync(ObjectId id, DateTime now, CancellationToken cancellationToken)
    {
        Contract contract;
        lock (_contracts)
        {
            if (!_contracts.TryGetValue(id, out var found) || (found.Status != "open" && found.Status != "in_progress") || found.Deadline > now)
            {
                return Task.FromResult<Contract?>(null);
            }

            contract = found;
            contract.Status = "expired";
            contract.ClosedReason = "deadline_without_evidence";
            contract.ResolvedBy = "system";
            contract.ResolvedAt = now;
            contract.UpdatedAt = now;
            contract.Version++;
        }

        if (contract is { AcceptedBy: ObjectId acceptor, BondRequired: > 0 })
        {
            Credit(contract, contract.ChallengerId, contract.BondRequired, "bond_forfeit", now);
            var user = _users.GetByIdAsync(acceptor, cancellationToken).Result;
            if (user is not null)
            {
                user.Stats.Streak = 0;
            }
        }

        return Task.FromResult<Contract?>(contract);
    }

    public Task<Contract?> TryExtendVotingAsync(ObjectId id, DateTime newEnd, DateTime now, CancellationToken cancellationToken) =>
        Mutate(id, x => x.Status == "voting" && !x.VotingExtended, x =>
        {
            x.VotingExtended = true;
            x.VotingEndsAt = newEnd;
            x.VoteReminderSent = false;
            x.UpdatedAt = now;
        });

    public Task<Contract?> TryStartAdminPhaseAsync(ObjectId id, DateTime adminDeadline, DateTime now, CancellationToken cancellationToken) =>
        Mutate(id, x => x.Status == "voting" && x.AdminDeadlineAt == null, x =>
        {
            x.AdminDeadlineAt = adminDeadline;
            x.UpdatedAt = now;
        });

    public Task<Contract?> TryAddExtraJurorAsync(ObjectId id, ObjectId jurorId, DateTime now, CancellationToken cancellationToken) =>
        Mutate(id, x => x.Status == "voting" && !x.ExtraJurorAssigned, x =>
        {
            if (!x.Jurors.Contains(jurorId))
            {
                x.Jurors.Add(jurorId);
            }

            x.ExtraJurorAssigned = true;
            x.VotingEndsAt = now.AddHours(24);
            x.UpdatedAt = now;
        });

    public Task MarkReminderSentAsync(ObjectId id, CancellationToken cancellationToken)
    {
        if (_contracts.TryGetValue(id, out var contract))
        {
            contract.VoteReminderSent = true;
        }

        return Task.CompletedTask;
    }

    public async Task<Contract?> TryCancelVotingWithRefundAsync(ObjectId id, string reason, DateTime now, CancellationToken cancellationToken)
    {
        var contract = await Mutate(id, x => x.Status == "voting", x =>
        {
            x.Status = "cancelled";
            x.ClosedReason = reason;
            x.ResolvedBy = "system";
            x.ResolvedAt = now;
            x.UpdatedAt = now;
        });

        if (contract is { AcceptedBy: ObjectId acceptor, BondRequired: > 0 })
        {
            Credit(contract, acceptor, contract.BondRequired, "bond_release", now);
        }

        return contract;
    }

    public Task<IReadOnlyList<Contract>> ListActiveAsync(ObjectId groupId, ObjectId? userId, CancellationToken cancellationToken)
    {
        string[] active = ["open", "in_progress", "voting"];
        var items = _contracts.Values.Where(x => x.GroupId == groupId && active.Contains(x.Status)
            && (userId == null || x.ChallengerId == userId || x.AcceptedBy == userId || x.TargetId == userId)).ToList();
        return Task.FromResult<IReadOnlyList<Contract>>(items);
    }

    public async Task<Contract?> TryCancelByAdminAsync(ObjectId id, DateTime now, CancellationToken cancellationToken)
    {
        var contract = await Mutate(id, x => x.Status is "open" or "in_progress", x =>
        {
            x.Status = "cancelled";
            x.ClosedReason = "cancelled_by_admin";
            x.ResolvedBy = "admin";
            x.ResolvedAt = now;
            x.UpdatedAt = now;
        });

        if (contract is { AcceptedBy: ObjectId acceptor, BondRequired: > 0 })
        {
            Credit(contract, acceptor, contract.BondRequired, "bond_release", now);
        }

        return contract;
    }

    public async Task<Contract?> TryCancelActiveWithRefundAsync(ObjectId id, string reason, DateTime now, CancellationToken cancellationToken)
    {
        var contract = await Mutate(id, x => x.Status is "open" or "in_progress" or "voting", x =>
        {
            x.Status = "cancelled";
            x.ClosedReason = reason;
            x.ResolvedBy = "system";
            x.ResolvedAt = now;
            x.UpdatedAt = now;
        });

        if (contract is { AcceptedBy: ObjectId acceptor, BondRequired: > 0 })
        {
            Credit(contract, acceptor, contract.BondRequired, "bond_release", now);
        }

        return contract;
    }

    public Task<Contract?> TryUpdateOpenAsync(ObjectId id, int expectedVersion, string game, string condition, string reward, DateTime deadline, int bond, DateTime now, CancellationToken cancellationToken) =>
        Mutate(id, x => x.Status == "open" && x.Version == expectedVersion && x.AcceptedBy == null, x =>
        {
            x.Game = game;
            x.Condition = condition;
            x.Reward = reward;
            x.Deadline = deadline;
            x.BondRequired = bond;
            x.UpdatedAt = now;
        });

    public Task<Contract?> TryCancelOpenAsync(ObjectId id, int expectedVersion, DateTime now, CancellationToken cancellationToken) =>
        Mutate(id, x => x.Status == "open" && x.Version == expectedVersion && x.AcceptedBy == null, x =>
        {
            x.Status = "cancelled";
            x.ClosedReason = "cancelled_by_challenger";
            x.ResolvedAt = now;
            x.UpdatedAt = now;
        });

    public Task<Contract?> TryRevertToInProgressAsync(ObjectId id, DateTime now, CancellationToken cancellationToken) =>
        Mutate(id, x => x.Status == "voting" && x.Voters.Count == 0 && x.AdminDeadlineAt == null && x.EvidenceCount <= 0, x =>
        {
            x.Status = "in_progress";
            x.Jurors = [];
            x.VotingStartedAt = null;
            x.VotingEndsAt = null;
            x.VotingExtended = false;
            x.ExtraJurorAssigned = false;
            x.VoteReminderSent = false;
            x.UpdatedAt = now;
        });

    private Task<Contract?> Mutate(ObjectId id, Func<Contract, bool> when, Action<Contract> apply)
    {
        lock (_contracts)
        {
            if (!_contracts.TryGetValue(id, out var found) || !when(found))
            {
                return Task.FromResult<Contract?>(null);
            }

            apply(found);
            found.Version++;
            return Task.FromResult<Contract?>(found);
        }
    }

    public Task<(IReadOnlyList<Contract> Items, bool HasMore)> ListForGroupAsync(
        ObjectId groupId,
        ContractListFilter filter,
        int limit,
        ObjectId? cursor,
        CancellationToken cancellationToken)
    {
        var query = _contracts.Values.Where(x => x.GroupId == groupId && x.DeletedAt == null);
        if (!string.IsNullOrWhiteSpace(filter.Status))
        {
            query = query.Where(x => x.Status == filter.Status);
        }

        if (filter.Mine.HasValue)
        {
            var me = filter.Mine.Value;
            query = query.Where(x => x.ChallengerId == me || x.TargetId == me || x.AcceptedBy == me);
        }

        if (!string.IsNullOrWhiteSpace(filter.Game))
        {
            query = query.Where(x => string.Equals(x.Game, filter.Game, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(filter.Query))
        {
            var q = filter.Query;
            query = query.Where(x => x.Condition.Contains(q, StringComparison.OrdinalIgnoreCase)
                || x.Reward.Contains(q, StringComparison.OrdinalIgnoreCase)
                || x.Game.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        if (cursor.HasValue)
        {
            query = query.Where(x => x.Id < cursor.Value);
        }

        var items = query.OrderByDescending(x => x.Id).Take(limit + 1).ToList();
        return Task.FromResult<(IReadOnlyList<Contract>, bool)>((items.Take(limit).ToList(), items.Count > limit));
    }

    public async Task<AcceptContractResult> AcceptWithBondAsync(
        ObjectId contractId,
        int expectedVersion,
        ObjectId userId,
        DateTime now,
        CancellationToken cancellationToken)
    {
        if (!_contracts.TryGetValue(contractId, out var contract))
        {
            return new AcceptContractResult(AcceptContractOutcome.StateChanged, null, 0);
        }

        var member = await _members.GetAsync(contract.GroupId, userId, cancellationToken);
        lock (_contracts)
        {
            if (contract.Status != "open" || contract.Version != expectedVersion)
            {
                return new AcceptContractResult(AcceptContractOutcome.StateChanged, null, 0);
            }

            if (member is null || member.PointsBalance < contract.BondRequired)
            {
                return new AcceptContractResult(AcceptContractOutcome.InsufficientPoints, null, 0);
            }

            member.PointsBalance -= contract.BondRequired;
            contract.Status = "in_progress";
            contract.AcceptedBy = userId;
            contract.AcceptedAt = now;
            contract.UpdatedAt = now;
            contract.Version++;
            Ledger.Add(new PointsLedgerEntry
            {
                Id = ObjectId.GenerateNewId(),
                GroupId = contract.GroupId,
                UserId = userId,
                Type = "bond_lock",
                Amount = -contract.BondRequired,
                RefType = "contract",
                RefId = contract.Id,
                BalanceAfter = member.PointsBalance,
                CreatedAt = now
            });
            return new AcceptContractResult(AcceptContractOutcome.Accepted, contract, member.PointsBalance);
        }
    }

    public Task<Contract?> TryRejectAsync(ObjectId contractId, int expectedVersion, ObjectId userId, DateTime now, CancellationToken cancellationToken)
    {
        lock (_contracts)
        {
            if (!_contracts.TryGetValue(contractId, out var contract) || contract.Status != "open" || contract.Version != expectedVersion)
            {
                return Task.FromResult<Contract?>(null);
            }

            contract.Status = "cancelled";
            contract.RejectedBy = userId;
            contract.ClosedReason = "rejected";
            contract.UpdatedAt = now;
            contract.Version++;
            return Task.FromResult<Contract?>(contract);
        }
    }

    public Task CreateAsync(Contract contract, CancellationToken cancellationToken)
    {
        _contracts[contract.Id] = contract;
        return Task.CompletedTask;
    }

    public Task<Contract?> GetByIdAsync(ObjectId id, CancellationToken cancellationToken) =>
        Task.FromResult(_contracts.GetValueOrDefault(id) is { DeletedAt: null } found ? found : null);

    public Task<Contract?> TryDeleteFinishedAsync(ObjectId id, ObjectId deletedBy, DateTime now, CancellationToken cancellationToken) =>
        Mutate(id, x => x.DeletedAt == null && Pactogg.Api.Modules.Contracts.ContractRules.FinalStatuses.Contains(x.Status), x =>
        {
            x.DeletedAt = now;
            x.DeletedBy = deletedBy;
            x.UpdatedAt = now;
        });

    public Task<Contract?> TryAttachEvidenceAsync(
        ObjectId id,
        ObjectId userId,
        DateTime now,
        int maxEvidence,
        CancellationToken cancellationToken)
    {
        if (!_contracts.TryGetValue(id, out var contract)
            || contract.EvidenceCount >= maxEvidence
            || contract.Status is not ("open" or "accepted" or "in_progress" or "evidence_pending" or "voting"))
        {
            return Task.FromResult<Contract?>(null);
        }

        contract.EvidenceCount++;
        contract.UpdatedAt = now;
        return Task.FromResult<Contract?>(contract);
    }

    public Task DecrementEvidenceAsync(ObjectId id, CancellationToken cancellationToken)
    {
        if (_contracts.TryGetValue(id, out var contract) && contract.EvidenceCount > 0)
        {
            contract.EvidenceCount--;
        }

        return Task.CompletedTask;
    }

    public Task MarkVotingAsync(ObjectId id, ObjectId executorId, IReadOnlyList<ObjectId> jurors, DateTime votingEndsAt, CancellationToken cancellationToken)
    {
        lock (_contracts)
        {
            if (_contracts.TryGetValue(id, out var contract) && contract.Status != "voting")
            {
                contract.Status = "voting";
                contract.ExecutorId = executorId;
                contract.Jurors = jurors.ToList();
                contract.Voters = [];
                contract.VotingStartedAt = DateTime.UtcNow;
                contract.VotingEndsAt = votingEndsAt;
                contract.UpdatedAt = DateTime.UtcNow;
                contract.Version++;
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>Solo para pruebas.</summary>
    public Contract Get(ObjectId id) => _contracts[id];
}

public sealed class InMemoryEvidenceRepository : IEvidenceRepository
{
    private readonly ConcurrentDictionary<ObjectId, EvidenceEntity> _evidence = new();

    public IReadOnlyList<EvidenceEntity> All() => _evidence.Values.ToList();

    public Task<IReadOnlyList<EvidenceEntity>> ListPhotosByUserAsync(ObjectId userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EvidenceEntity>>(_evidence.Values.Where(x => x.UserId == userId && x.Type == "photo" && x.Moderation.Status != "removed").ToList());

    public Task<EvidenceEntity?> GetByIdAsync(ObjectId id, CancellationToken cancellationToken) =>
        Task.FromResult(_evidence.GetValueOrDefault(id));

    public Task<EvidenceEntity?> MarkRemovedAsync(ObjectId id, DateTime now, CancellationToken cancellationToken)
    {
        if (!_evidence.TryGetValue(id, out var e) || e.Moderation.Status == "removed") return Task.FromResult<EvidenceEntity?>(null);
        var before = new EvidenceEntity { Id = e.Id, ContractId = e.ContractId, UserId = e.UserId, Type = e.Type, ObjectKey = e.ObjectKey, Url = e.Url };
        e.Moderation.Status = "removed"; e.Moderation.ModeratedAt = now; e.SavedInFame = false;
        return Task.FromResult<EvidenceEntity?>(before);
    }

    public Task CreateAsync(EvidenceEntity evidence, CancellationToken cancellationToken)
    {
        _evidence[evidence.Id] = evidence;
        return Task.CompletedTask;
    }

    public Task<int> CountByContractAsync(ObjectId contractId, CancellationToken cancellationToken) =>
        Task.FromResult(_evidence.Values.Count(x => x.ContractId == contractId && x.Moderation.Status == "approved"));

    private static EvidenceEntity Copy(EvidenceEntity e) => new()
    {
        Id = e.Id, ContractId = e.ContractId, UserId = e.UserId, Type = e.Type, ObjectKey = e.ObjectKey, Url = e.Url,
        Provider = e.Provider, SizeBytes = e.SizeBytes, SavedInFame = e.SavedInFame, ExpiresAt = e.ExpiresAt, CreatedAt = e.CreatedAt,
        Moderation = new() { Status = e.Moderation.Status, Labels = [.. e.Moderation.Labels], ModeratedAt = e.Moderation.ModeratedAt }
    };

    public Task<EvidenceEntity?> ReplaceContentAsync(ObjectId id, string type, string? url, string? provider, string? objectKey, long? sizeBytes, DateTime? expiresAt, DateTime now, CancellationToken cancellationToken)
    {
        lock (_evidence)
        {
            if (!_evidence.TryGetValue(id, out var e) || e.Moderation.Status != "approved") return Task.FromResult<EvidenceEntity?>(null);
            var before = Copy(e);
            e.Type = type; e.Url = url; e.Provider = provider; e.ObjectKey = objectKey; e.SizeBytes = sizeBytes; e.ExpiresAt = expiresAt;
            e.Moderation.ModeratedAt = now; e.CreatedAt = now;
            return Task.FromResult<EvidenceEntity?>(before);
        }
    }

    public Task<EvidenceEntity?> DeleteAsync(ObjectId id, CancellationToken cancellationToken)
    {
        lock (_evidence)
        {
            if (!_evidence.TryGetValue(id, out var e) || e.Moderation.Status != "approved") return Task.FromResult<EvidenceEntity?>(null);
            _evidence.TryRemove(id, out _);
            return Task.FromResult<EvidenceEntity?>(e);
        }
    }

    public Task<EvidenceEntity?> SaveInFameAsync(ObjectId id, string objectKey, CancellationToken cancellationToken)
    {
        lock (_evidence)
        {
            if (!_evidence.TryGetValue(id, out var e) || e.Moderation.Status != "approved") return Task.FromResult<EvidenceEntity?>(null);
            e.SavedInFame = true; e.ObjectKey = objectKey; e.ExpiresAt = null;
            return Task.FromResult<EvidenceEntity?>(Copy(e));
        }
    }

    public Task<IReadOnlyList<EvidenceEntity>> ListExpiredPhotosAsync(DateTime now, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EvidenceEntity>>(_evidence.Values
            .Where(x => x.Type == "photo" && x.Moderation.Status == "approved" && !x.SavedInFame && x.ExpiresAt != null && x.ExpiresAt <= now)
            .Take(limit).ToList());

    public Task MarkExpiredAsync(ObjectId id, DateTime now, CancellationToken cancellationToken)
    {
        if (_evidence.TryGetValue(id, out var e) && e.Moderation.Status == "approved" && !e.SavedInFame)
        {
            e.Moderation.Status = "expired"; e.Moderation.ModeratedAt = now;
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<EvidenceEntity>> ListByContractIdsAsync(
        IReadOnlyCollection<ObjectId> contractIds,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EvidenceEntity>>(_evidence.Values
            .Where(x => contractIds.Contains(x.ContractId))
            .OrderBy(x => x.CreatedAt)
            .ToList());
}

public sealed class InMemoryTournamentRepository : ITournamentRepository
{
    private readonly ConcurrentDictionary<ObjectId, Tournament> _tournaments = new();
    private readonly InMemoryGroupMemberRepository? _members;
    private readonly InMemoryPointsLedgerRepository? _ledger;
    private readonly InMemoryMatchRepository? _matches;

    public InMemoryTournamentRepository()
    {
    }

    public InMemoryTournamentRepository(InMemoryGroupMemberRepository members, InMemoryPointsLedgerRepository ledger, InMemoryMatchRepository matches)
    {
        _members = members;
        _ledger = ledger;
        _matches = matches;
    }

    public void Add(Tournament tournament) => _tournaments[tournament.Id] = tournament;

    public Tournament Get(ObjectId id) => _tournaments[id];

    public Task<(IReadOnlyList<Tournament> Items, bool HasMore)> ListForGroupsAsync(
        IReadOnlyCollection<ObjectId> groupIds,
        string? status,
        string? game,
        ObjectId? groupId,
        int limit,
        ObjectId? cursor,
        CancellationToken cancellationToken)
    {
        var query = _tournaments.Values.Where(x => groupIds.Contains(x.GroupId) || x.Participants.Any(groupIds.Contains));
        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(x => x.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(game))
        {
            query = query.Where(x => x.Game == game);
        }

        if (groupId.HasValue)
        {
            query = query.Where(x => x.GroupId == groupId.Value || x.Participants.Contains(groupId.Value));
        }

        if (cursor.HasValue)
        {
            query = query.Where(x => x.Id < cursor.Value);
        }

        var items = query.OrderByDescending(x => x.Id).Take(limit + 1).ToList();
        return Task.FromResult<(IReadOnlyList<Tournament>, bool)>((items.Take(limit).ToList(), items.Count > limit));
    }

    public Task<Tournament?> GetByIdAsync(ObjectId id, CancellationToken cancellationToken) =>
        Task.FromResult(_tournaments.TryGetValue(id, out var t) ? Clone(t) : null);

    public Task<Tournament?> GetByCodeAsync(string code, CancellationToken cancellationToken) =>
        Task.FromResult(_tournaments.Values.Where(x => x.Code == code).Select(Clone).FirstOrDefault());

    public Task<bool> CodeExistsAsync(string code, CancellationToken cancellationToken) =>
        Task.FromResult(_tournaments.Values.Any(x => x.Code == code));

    public Task<bool> HasActiveForOrganizerGroupAsync(ObjectId groupId, CancellationToken cancellationToken) =>
        Task.FromResult(_tournaments.Values.Any(x => x.GroupId == groupId && x.Status is "open" or "in_progress"));

    public Task<TournamentWriteResult> CreateAsync(Tournament tournament, DateTime now, CancellationToken cancellationToken)
    {
        lock (_tournaments)
        {
            if (tournament.EntryPoints > 0 && !Debit(tournament.GroupId, tournament.OrganizerId, tournament.EntryPoints, tournament.Id, now))
            {
                return Task.FromResult(new TournamentWriteResult(TournamentWriteOutcome.InsufficientPoints, null));
            }

            _tournaments[tournament.Id] = Clone(tournament);
            return Task.FromResult(new TournamentWriteResult(TournamentWriteOutcome.Ok, Clone(tournament)));
        }
    }

    public Task<TournamentWriteResult> JoinAsync(ObjectId id, int expectedMaxGroups, TournamentEntry entry, DateTime now, CancellationToken cancellationToken)
    {
        var (amount, groupId, payerId) = (entry.Amount, entry.GroupId, entry.PaidBy);
        lock (_tournaments)
        {
            if (!_tournaments.TryGetValue(id, out var t) || t.Status != "open" || t.MaxGroups != expectedMaxGroups || t.EntryPoints != amount
                || t.Participants.Contains(groupId) || t.Participants.Count >= expectedMaxGroups
                || t.Entries.Any(e => e.Status == "active" && e.Players.Intersect(entry.Players).Any()))
            {
                return Task.FromResult(new TournamentWriteResult(TournamentWriteOutcome.StateChanged, null));
            }

            if (amount > 0 && !Debit(groupId, payerId, amount, id, now))
            {
                return Task.FromResult(new TournamentWriteResult(TournamentWriteOutcome.InsufficientPoints, null));
            }

            t.Participants.Add(groupId);
            t.Entries.Add(new TournamentEntry { GroupId = groupId, PaidBy = payerId, Amount = amount, Status = "active", JoinedAt = now, Players = entry.Players.ToList() });
            t.PrizePool += amount;
            t.UpdatedAt = now;
            return Task.FromResult(new TournamentWriteResult(TournamentWriteOutcome.Ok, Clone(t)));
        }
    }

    public Task<Tournament?> LeaveAsync(ObjectId id, ObjectId groupId, DateTime now, CancellationToken cancellationToken)
    {
        lock (_tournaments)
        {
            if (!_tournaments.TryGetValue(id, out var t) || t.Status != "open" || t.GroupId == groupId || !t.Participants.Contains(groupId))
            {
                return Task.FromResult<Tournament?>(null);
            }

            var entry = t.Entries.FirstOrDefault(e => e.GroupId == groupId && e.Status == "active");
            if (entry is null)
            {
                return Task.FromResult<Tournament?>(null);
            }

            t.Participants.Remove(groupId);
            entry.Status = "refunded";
            t.PrizePool -= entry.Amount;
            t.UpdatedAt = now;
            if (entry.Amount > 0)
            {
                Credit(entry.GroupId, entry.PaidBy, entry.Amount, id, now);
            }

            return Task.FromResult<Tournament?>(Clone(t));
        }
    }

    public Task<Tournament?> UpdateAsync(ObjectId id, string game, DateTime scheduledAt, int maxGroups, DateTime now, CancellationToken cancellationToken)
    {
        lock (_tournaments)
        {
            if (!_tournaments.TryGetValue(id, out var t) || t.Status != "open" || t.Participants.Count > maxGroups)
            {
                return Task.FromResult<Tournament?>(null);
            }

            t.Game = game;
            t.ScheduledAt = scheduledAt;
            t.MaxGroups = maxGroups;
            t.UpdatedAt = now;
            return Task.FromResult<Tournament?>(Clone(t));
        }
    }

    public Task<Tournament?> CancelAsync(ObjectId id, string reason, DateTime now, CancellationToken cancellationToken)
    {
        lock (_tournaments)
        {
            if (!_tournaments.TryGetValue(id, out var t) || t.Status is not ("open" or "in_progress"))
            {
                return Task.FromResult<Tournament?>(null);
            }

            foreach (var entry in t.Entries.Where(e => e.Status == "active"))
            {
                entry.Status = "refunded";
                if (entry.Amount > 0)
                {
                    Credit(entry.GroupId, entry.PaidBy, entry.Amount, id, now);
                }
            }

            t.Status = "cancelled";
            t.CancelledAt = now;
            t.CancelReason = reason;
            t.PrizePool = 0;
            t.UpdatedAt = now;
            _matches?.CancelOpen(id, now);
            return Task.FromResult<Tournament?>(Clone(t));
        }
    }

    public Task<Tournament?> FinishAsync(ObjectId id, ObjectId winnerGroupId, IReadOnlyList<(ObjectId UserId, int Amount)> prizes, DateTime now, CancellationToken cancellationToken)
    {
        lock (_tournaments)
        {
            if (!_tournaments.TryGetValue(id, out var t) || t.Status != "in_progress")
            {
                return Task.FromResult<Tournament?>(null);
            }

            t.Status = "finished";
            t.WinnerGroupId = winnerGroupId;
            t.FinishedAt = now;
            t.UpdatedAt = now;
            foreach (var (userId, amount) in prizes.Where(x => x.Amount > 0))
            {
                Credit(winnerGroupId, userId, amount, id, now, "tournament_prize");
            }

            return Task.FromResult<Tournament?>(Clone(t));
        }
    }

    public Task<IReadOnlyList<Tournament>> ListActiveForGroupAsync(ObjectId groupId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Tournament>>(_tournaments.Values.Where(x => x.Participants.Contains(groupId) && x.Status is "open" or "in_progress").Select(Clone).ToList());

    public Task<Tournament?> StartAsync(ObjectId id, IReadOnlyList<ObjectId> expectedParticipants, IReadOnlyList<Match> matches, DateTime now, CancellationToken cancellationToken)
    {
        lock (_tournaments)
        {
            if (!_tournaments.TryGetValue(id, out var t) || t.Status != "open" || !t.Participants.SequenceEqual(expectedParticipants))
            {
                return Task.FromResult<Tournament?>(null);
            }

            t.Status = "in_progress";
            t.StartedAt = now;
            t.UpdatedAt = now;
            foreach (var match in matches)
            {
                _matches?.Add(match);
            }

            return Task.FromResult<Tournament?>(Clone(t));
        }
    }

    private bool Debit(ObjectId groupId, ObjectId userId, int amount, ObjectId tournamentId, DateTime now)
    {
        var member = _members?.Find(groupId, userId);
        if (member is null || member.Status != "active" || member.PointsBalance < amount)
        {
            return false;
        }

        member.PointsBalance -= amount;
        member.UpdatedAt = now;
        AddLedger(groupId, userId, -amount, member.PointsBalance, tournamentId, now);
        return true;
    }

    private void Credit(ObjectId groupId, ObjectId userId, int amount, ObjectId tournamentId, DateTime now, string type = "tournament_entry")
    {
        var member = _members?.Find(groupId, userId);
        if (member is null)
        {
            return;
        }

        member.PointsBalance += amount;
        member.UpdatedAt = now;
        AddLedger(groupId, userId, amount, member.PointsBalance, tournamentId, now, type);
    }

    private void AddLedger(ObjectId groupId, ObjectId userId, int amount, int balanceAfter, ObjectId tournamentId, DateTime now, string type = "tournament_entry") =>
        _ledger?.Entries.Add(new PointsLedgerEntry
        {
            Id = ObjectId.GenerateNewId(),
            GroupId = groupId,
            UserId = userId,
            Type = type,
            Amount = amount,
            RefType = "tournament",
            RefId = tournamentId,
            BalanceAfter = balanceAfter,
            CreatedAt = now
        });

    private static Tournament Clone(Tournament t) => new()
    {
        Id = t.Id, GroupId = t.GroupId, OrganizerId = t.OrganizerId, Code = t.Code, MaxGroups = t.MaxGroups, TeamSize = t.TeamSize, Game = t.Game, Format = t.Format,
        EntryPoints = t.EntryPoints, PrizePool = t.PrizePool, ScheduledAt = t.ScheduledAt, Participants = [.. t.Participants],
        Entries = t.Entries.Select(e => new TournamentEntry { GroupId = e.GroupId, PaidBy = e.PaidBy, Amount = e.Amount, Status = e.Status, JoinedAt = e.JoinedAt, Players = [.. e.Players] }).ToList(),
        Status = t.Status, WinnerGroupId = t.WinnerGroupId, StartedAt = t.StartedAt, FinishedAt = t.FinishedAt, CancelledAt = t.CancelledAt,
        CancelReason = t.CancelReason, CreatedAt = t.CreatedAt, UpdatedAt = t.UpdatedAt
    };
}

public sealed class InMemoryMatchRepository : IMatchRepository
{
    private readonly List<Match> _matches = [];

    public void Add(Match match)
    {
        lock (_matches)
        {
            _matches.Add(match);
        }
    }

    public IReadOnlyList<Match> ForTournament(ObjectId tournamentId)
    {
        lock (_matches)
        {
            return _matches.Where(x => x.TournamentId == tournamentId).OrderBy(x => x.Round).ThenBy(x => x.Position).ToList();
        }
    }

    public void CancelOpen(ObjectId tournamentId, DateTime now)
    {
        lock (_matches)
        {
            foreach (var match in _matches.Where(x => x.TournamentId == tournamentId && x.Status is not ("confirmed" or "bye")))
            {
                match.Status = "cancelled";
                match.UpdatedAt = now;
            }
        }
    }

    public Task<IReadOnlyList<Match>> ListForTournamentIdsAsync(
        IReadOnlyCollection<ObjectId> tournamentIds,
        CancellationToken cancellationToken)
    {
        lock (_matches)
        {
            return Task.FromResult<IReadOnlyList<Match>>(_matches
                .Where(x => tournamentIds.Contains(x.TournamentId))
                .OrderBy(x => x.Round)
                .ThenBy(x => x.Position)
                .ToList());
        }
    }

    public Task<Match?> GetByIdAsync(ObjectId id, CancellationToken cancellationToken)
    {
        lock (_matches)
        {
            return Task.FromResult(_matches.FirstOrDefault(x => x.Id == id));
        }
    }

    private Task<Match?> Mutate(ObjectId id, Func<Match, bool> when, Action<Match> apply)
    {
        lock (_matches)
        {
            var match = _matches.FirstOrDefault(x => x.Id == id);
            if (match is null || !when(match))
            {
                return Task.FromResult<Match?>(null);
            }

            apply(match);
            return Task.FromResult<Match?>(match);
        }
    }

    public Task<Match?> TryReportAsync(ObjectId id, int p1Score, int p2Score, ObjectId winnerGroupId, ObjectId reporterId, ObjectId reporterGroupId, bool reporterIsP1, string screenshotKey, DateTime now, CancellationToken cancellationToken) =>
        Mutate(id, x => x.Status == "pending" && x.P1GroupId != null && x.P2GroupId != null, x =>
        {
            x.Status = "reported"; x.P1Score = p1Score; x.P2Score = p2Score; x.WinnerGroupId = winnerGroupId;
            x.ReportedBy = reporterId; x.ReportedByGroupId = reporterGroupId; x.ReportedAt = now; x.ScreenshotKey = screenshotKey; x.UpdatedAt = now;
            var reps = reporterIsP1 ? x.P1Representatives : x.P2Representatives;
            if (!reps.Contains(reporterId)) reps.Add(reporterId);
        });

    public Task<Match?> TryDisputeAsync(ObjectId id, ObjectId userId, bool userIsP1, string reason, DateTime now, CancellationToken cancellationToken) =>
        Mutate(id, x => x.Status == "reported", x =>
        {
            x.Status = "disputed"; x.DisputeReason = reason; x.DisputedBy = userId; x.DisputedAt = now; x.UpdatedAt = now;
            var reps = userIsP1 ? x.P1Representatives : x.P2Representatives;
            if (!reps.Contains(userId)) reps.Add(userId);
        });

    public Task<Match?> TryConfirmAsync(ObjectId id, IReadOnlyCollection<string> fromStatuses, ObjectId winnerGroupId, bool clearScores, ObjectId? confirmerId, bool confirmerIsP1, ObjectId? resolvedBy, string resolution, DateTime now, CancellationToken cancellationToken) =>
        Mutate(id, x => fromStatuses.Contains(x.Status), x =>
        {
            x.Status = "confirmed"; x.WinnerGroupId = winnerGroupId; x.ConfirmedAt = now; x.Resolution = resolution; x.ResolvedBy = resolvedBy; x.UpdatedAt = now;
            if (clearScores) { x.P1Score = null; x.P2Score = null; }
            if (confirmerId is ObjectId c)
            {
                var reps = confirmerIsP1 ? x.P1Representatives : x.P2Representatives;
                if (!reps.Contains(c)) reps.Add(c);
            }
        });

    public Task PlaceWinnerAsync(ObjectId nextMatchId, bool asP1, ObjectId groupId, DateTime now, CancellationToken cancellationToken)
    {
        lock (_matches)
        {
            var next = _matches.FirstOrDefault(x => x.Id == nextMatchId);
            if (next is not null)
            {
                if (asP1) next.P1GroupId = groupId; else next.P2GroupId = groupId;
                next.UpdatedAt = now;
            }
        }

        return Task.CompletedTask;
    }

    public Task<Match?> FindNextForGroupsAsync(IReadOnlyCollection<ObjectId> groupIds, CancellationToken cancellationToken)
    {
        lock (_matches)
        {
            return Task.FromResult(_matches
                .Where(x => x.Status == "pending" && x.P1GroupId is not null && x.P2GroupId is not null
                    && (groupIds.Contains(x.P1GroupId.Value) || groupIds.Contains(x.P2GroupId.Value)))
                .OrderBy(x => x.Round)
                .ThenBy(x => x.Id)
                .FirstOrDefault());
        }
    }
}

public sealed class FakeAuditService : IAuditService, IAuditReader
{
    private readonly List<AuditEvent> _events = [];

    public Task AppendAsync(
        string action,
        ObjectId? actorId,
        string entityType,
        ObjectId? entityId,
        ObjectId? groupId,
        object? payload,
        CancellationToken cancellationToken)
    {
        lock (_events)
        {
            _events.Add(new AuditEvent
            {
                Id = ObjectId.GenerateNewId(),
                Action = action,
                ActorId = actorId,
                EntityType = entityType,
                EntityId = entityId,
                GroupId = groupId,
                Payload = payload is null ? "{}" : System.Text.Json.JsonSerializer.Serialize(payload),
                CreatedAt = DateTime.UtcNow
            });
        }

        return Task.CompletedTask;
    }

    public Task<(IReadOnlyList<AuditEvent> Items, bool HasMore)> ListByGroupAsync(
        ObjectId groupId,
        string? entityType,
        ObjectId? entityId,
        int limit,
        ObjectId? cursor,
        CancellationToken cancellationToken)
    {
        lock (_events)
        {
            var query = _events.Where(x => x.GroupId == groupId
                && (entityType == null || x.EntityType == entityType)
                && (entityId == null || x.EntityId == entityId)
                && (cursor == null || x.Id < cursor))
                .OrderByDescending(x => x.Id)
                .Take(limit + 1)
                .ToList();
            var hasMore = query.Count > limit;
            return Task.FromResult<(IReadOnlyList<AuditEvent>, bool)>((hasMore ? query.Take(limit).ToList() : query, hasMore));
        }
    }
}

public sealed class FakeModerationService : IModerationService
{
    public bool RejectImages { get; set; }

    public Task<ModerationResult> ModerateImageAsync(byte[] image, CancellationToken cancellationToken) =>
        Task.FromResult(RejectImages ? ModerationResult.Reject("test") : ModerationResult.Allow());

    public Task<ModerationResult> ModerateTextAsync(string text, CancellationToken cancellationToken) =>
        Task.FromResult(text.Contains("reject", StringComparison.OrdinalIgnoreCase)
            ? ModerationResult.Reject("test")
            : ModerationResult.Allow());
}

public sealed class FakeObjectStorage : IObjectStorage
{
    private readonly ConcurrentDictionary<string, byte[]> _objects = new();
    private int _putCount;

    public int PutCount => Volatile.Read(ref _putCount);

    public bool Exists(string objectKey) => _objects.ContainsKey(objectKey);

    public IReadOnlyCollection<string> Keys => _objects.Keys.ToList();

    public Task DeleteAsync(string objectKey, CancellationToken cancellationToken)
    {
        _objects.TryRemove(objectKey, out _);
        return Task.CompletedTask;
    }

    public Task CopyAsync(string sourceKey, string destinationKey, CancellationToken cancellationToken)
    {
        if (_objects.TryGetValue(sourceKey, out var content))
        {
            _objects[destinationKey] = content;
        }

        return Task.CompletedTask;
    }

    public Task<string> PutAsync(byte[] content, string contentType, string objectKey, CancellationToken cancellationToken)
    {
        _objects[objectKey] = content;
        Interlocked.Increment(ref _putCount);
        return Task.FromResult(objectKey);
    }

    public Task<string?> GetReadUrlAsync(string objectKey, TimeSpan ttl, CancellationToken cancellationToken) =>
        Task.FromResult<string?>(_objects.ContainsKey(objectKey) ? $"https://cdn.example/{objectKey}" : null);
}

public sealed class InMemoryPointsLedgerRepository : IPointsLedgerRepository
{
    public ConcurrentBag<PointsLedgerEntry> Entries { get; } = new();

    public Task<PointsLedgerEntry?> GetByIdAsync(ObjectId id, CancellationToken cancellationToken) =>
        Task.FromResult(Entries.FirstOrDefault(x => x.Id == id));

    public Task<(IReadOnlyList<PointsLedgerEntry> Items, bool HasMore)> ListAsync(
        ObjectId groupId,
        ObjectId userId,
        string? type,
        int limit,
        ObjectId? cursor,
        CancellationToken cancellationToken)
    {
        var items = Entries
            .Where(x => x.GroupId == groupId && x.UserId == userId)
            .Where(x => string.IsNullOrWhiteSpace(type) || x.Type == type)
            .Where(x => !cursor.HasValue || x.Id < cursor.Value)
            .OrderByDescending(x => x.Id)
            .Take(limit + 1)
            .ToList();
        return Task.FromResult<(IReadOnlyList<PointsLedgerEntry>, bool)>((items.Take(limit).ToList(), items.Count > limit));
    }
}

public sealed class InMemoryVoteRepository : IVoteRepository
{
    private readonly ConcurrentDictionary<(ObjectId, ObjectId), Vote> _votes = new();

    public Task<Vote?> GetByIdAsync(ObjectId id, CancellationToken cancellationToken) =>
        Task.FromResult(_votes.Values.FirstOrDefault(x => x.Id == id));

    public Task ClearCommentsByJurorAsync(ObjectId jurorId, CancellationToken cancellationToken)
    {
        foreach (var v in _votes.Values.Where(x => x.JurorId == jurorId)) v.Comment = null;
        return Task.CompletedTask;
    }

    public Task ClearCommentAsync(ObjectId id, CancellationToken cancellationToken)
    {
        var vote = _votes.Values.FirstOrDefault(x => x.Id == id);
        if (vote is not null) vote.Comment = null;
        return Task.CompletedTask;
    }

    public Task CreateAsync(Vote vote, CancellationToken cancellationToken)
    {
        if (!_votes.TryAdd((vote.ContractId, vote.JurorId), vote))
        {
            throw Pactogg.Api.Common.ApiException.Conflict("ALREADY_VOTED", "Ya votaste en este reto.");
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Vote>> ListByContractAsync(ObjectId contractId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Vote>>(_votes.Values.Where(x => x.ContractId == contractId).OrderBy(x => x.CreatedAt).ToList());
}

public sealed class InMemoryCommitmentRepository : ICommitmentRepository
{
    private readonly ConcurrentDictionary<ObjectId, Commitment> _items = new();

    public void Add(Commitment commitment) => _items[commitment.Id] = commitment;

    public Task<IReadOnlyList<Commitment>> ListOverdueCandidatesAsync(DateTime createdBefore, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Commitment>>(_items.Values.Where(x => x.Status == "pending" && x.OverdueAt == null && x.CreatedAt <= createdBefore).Take(limit).ToList());

    public Task<Commitment?> TryMarkOverdueAsync(ObjectId id, DateTime now, CancellationToken cancellationToken)
    {
        lock (_items)
        {
            if (!_items.TryGetValue(id, out var c) || c.Status != "pending" || c.OverdueAt != null) return Task.FromResult<Commitment?>(null);
            c.OverdueAt = now; c.UpdatedAt = now;
            return Task.FromResult<Commitment?>(c);
        }
    }

    public Task CloseOpenForUserAsync(ObjectId userId, DateTime now, CancellationToken cancellationToken)
    {
        foreach (var c in _items.Values.Where(x => (x.Status == "pending" || x.Status == "completion_requested") && (x.DebtorId == userId || x.CreditorId == userId))) { c.Status = "cancelled"; c.UpdatedAt = now; }
        return Task.CompletedTask;
    }

    public Task<int> CountOpenAsync(ObjectId groupId, ObjectId userId, bool asDebtor, CancellationToken cancellationToken) =>
        Task.FromResult(_items.Values.Count(x => x.GroupId == groupId && (x.Status == "pending" || x.Status == "completion_requested")
            && (asDebtor ? x.DebtorId == userId : x.CreditorId == userId)));

    public IReadOnlyList<Commitment> All => _items.Values.ToList();

    public Task<Commitment?> GetByIdAsync(ObjectId id, CancellationToken cancellationToken) =>
        Task.FromResult(_items.GetValueOrDefault(id));

    public Task<(IReadOnlyList<Commitment> Items, bool HasMore)> ListAsync(
        ObjectId groupId,
        ObjectId userId,
        bool asDebtor,
        string? status,
        int limit,
        ObjectId? cursor,
        CancellationToken cancellationToken)
    {
        var items = _items.Values
            .Where(x => x.GroupId == groupId && (asDebtor ? x.DebtorId == userId : x.CreditorId == userId))
            .Where(x => string.IsNullOrWhiteSpace(status) || x.Status == status)
            .Where(x => !cursor.HasValue || x.Id < cursor.Value)
            .OrderByDescending(x => x.Id)
            .Take(limit + 1)
            .ToList();
        return Task.FromResult<(IReadOnlyList<Commitment>, bool)>((items.Take(limit).ToList(), items.Count > limit));
    }

    public Task<Commitment?> TryTransitionAsync(ObjectId id, IReadOnlyCollection<string> fromStatuses, string toStatus, DateTime now, CancellationToken cancellationToken)
    {
        lock (_items)
        {
            if (!_items.TryGetValue(id, out var item) || !fromStatuses.Contains(item.Status))
            {
                return Task.FromResult<Commitment?>(null);
            }

            item.Status = toStatus;
            item.UpdatedAt = now;
            if (toStatus == "completed")
            {
                item.CompletedAt = now;
            }
            else if (toStatus == "completion_requested")
            {
                item.RequestedAt = now;
            }

            return Task.FromResult<Commitment?>(item);
        }
    }
}

public sealed class InMemoryNotificationRepository : INotificationRepository
{
    public Task DeleteAllForUserAsync(ObjectId userId, CancellationToken cancellationToken)
    {
        foreach (var n in _items.Values.Where(x => x.UserId == userId).ToList()) _items.TryRemove(n.Id, out _);
        return Task.CompletedTask;
    }

    private readonly ConcurrentDictionary<ObjectId, Notification> _items = new();

    public IReadOnlyList<Notification> For(ObjectId userId) => _items.Values.Where(x => x.UserId == userId).ToList();

    public Task<IReadOnlyList<Notification>> CreateManyAsync(IReadOnlyList<Notification> notifications, CancellationToken cancellationToken)
    {
        var inserted = new List<Notification>();
        lock (_items)
        {
            foreach (var notification in notifications)
            {
                if (notification.DedupeKey is not null && _items.Values.Any(x => x.DedupeKey == notification.DedupeKey))
                {
                    continue;
                }

                _items[notification.Id] = notification;
                inserted.Add(notification);
            }
        }

        return Task.FromResult<IReadOnlyList<Notification>>(inserted);
    }

    public Task<(IReadOnlyList<Notification> Items, bool HasMore)> ListAsync(ObjectId userId, bool unreadOnly, int limit, ObjectId? cursor, CancellationToken cancellationToken)
    {
        var items = _items.Values
            .Where(x => x.UserId == userId && (!unreadOnly || x.ReadAt is null))
            .Where(x => !cursor.HasValue || x.Id < cursor.Value)
            .OrderByDescending(x => x.Id)
            .Take(limit + 1)
            .ToList();
        return Task.FromResult<(IReadOnlyList<Notification>, bool)>((items.Take(limit).ToList(), items.Count > limit));
    }

    public Task<long> CountUnreadAsync(ObjectId userId, CancellationToken cancellationToken) =>
        Task.FromResult((long)_items.Values.Count(x => x.UserId == userId && x.ReadAt is null));

    public Task<bool> DeleteAsync(ObjectId id, ObjectId userId, CancellationToken cancellationToken)
    {
        lock (_items)
        {
            return Task.FromResult(_items.TryGetValue(id, out var item) && item.UserId == userId && _items.TryRemove(id, out _));
        }
    }

    public Task<Notification?> MarkReadAsync(ObjectId id, ObjectId userId, DateTime at, CancellationToken cancellationToken)
    {
        if (!_items.TryGetValue(id, out var item) || item.UserId != userId)
        {
            return Task.FromResult<Notification?>(null);
        }

        item.ReadAt ??= at;
        return Task.FromResult<Notification?>(item);
    }

    public Task<long> MarkAllReadAsync(ObjectId userId, DateTime at, CancellationToken cancellationToken)
    {
        long count = 0;
        foreach (var item in _items.Values.Where(x => x.UserId == userId && x.ReadAt is null))
        {
            item.ReadAt = at;
            count++;
        }

        return Task.FromResult(count);
    }
}

/// <summary>Token de prueba: "google|sub|correo|verified" (verified = true/false).</summary>
public sealed class FakeGoogleTokenValidator : Pactogg.Api.Infrastructure.Security.IGoogleTokenValidator
{
    public Task<Pactogg.Api.Infrastructure.Security.GoogleIdentity?> ValidateAsync(string idToken, CancellationToken cancellationToken)
    {
        var parts = idToken.Split('|');
        if (parts.Length != 4 || parts[0] != "google" || parts[3] != "true")
        {
            return Task.FromResult<Pactogg.Api.Infrastructure.Security.GoogleIdentity?>(null);
        }

        return Task.FromResult<Pactogg.Api.Infrastructure.Security.GoogleIdentity?>(
            new Pactogg.Api.Infrastructure.Security.GoogleIdentity(parts[1], parts[2], "Jugador"));
    }
}

public sealed class InMemoryDeviceRepository : Pactogg.Api.Modules.Devices.IDeviceRepository
{
    private readonly ConcurrentDictionary<string, Pactogg.Api.Modules.Devices.Device> _items = new();

    public Task<Pactogg.Api.Modules.Devices.Device> UpsertAsync(ObjectId userId, string fcmToken, string platform, string? appVersion, DateTime now, CancellationToken cancellationToken)
    {
        var device = _items.AddOrUpdate(
            fcmToken,
            _ => new Pactogg.Api.Modules.Devices.Device { Id = ObjectId.GenerateNewId(), UserId = userId, FcmToken = fcmToken, Platform = platform, AppVersion = appVersion, CreatedAt = now, UpdatedAt = now },
            (_, existing) =>
            {
                existing.UserId = userId;
                existing.Platform = platform;
                existing.AppVersion = appVersion;
                existing.UpdatedAt = now;
                return existing;
            });
        return Task.FromResult(device);
    }

    public Task<long> DeleteAsync(ObjectId userId, string? fcmToken, CancellationToken cancellationToken)
    {
        var removed = 0L;
        foreach (var item in _items.Values.Where(x => x.UserId == userId && (fcmToken == null || x.FcmToken == fcmToken)).ToList())
        {
            if (_items.TryRemove(item.FcmToken, out _))
            {
                removed++;
            }
        }

        return Task.FromResult(removed);
    }

    public Task<IReadOnlyList<Pactogg.Api.Modules.Devices.Device>> ListByUsersAsync(IReadOnlyCollection<ObjectId> userIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Pactogg.Api.Modules.Devices.Device>>(_items.Values.Where(x => userIds.Contains(x.UserId)).ToList());

    public Task DeleteTokensAsync(IReadOnlyCollection<string> fcmTokens, CancellationToken cancellationToken)
    {
        foreach (var token in fcmTokens)
        {
            _items.TryRemove(token, out _);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Guarda los correos en memoria para que las pruebas lean el token enviado.</summary>
public sealed class FakeEmailSender : Pactogg.Api.Infrastructure.Email.IEmailSender
{
    public ConcurrentQueue<Pactogg.Api.Infrastructure.Email.EmailMessage> Sent { get; } = new();

    public Task<bool> SendAsync(Pactogg.Api.Infrastructure.Email.EmailMessage message, CancellationToken cancellationToken)
    {
        Sent.Enqueue(message);
        return Task.FromResult(true);
    }

    /// <summary>Último token enviado a ese correo: se toma del enlace (?token=...) del texto plano.</summary>
    public string? LastTokenFor(string email, string subjectContains) =>
        Sent.Reverse()
            .Where(x => string.Equals(x.To, email, StringComparison.OrdinalIgnoreCase) && x.Subject.Contains(subjectContains, StringComparison.Ordinal))
            .Select(x => System.Text.RegularExpressions.Regex.Match(x.TextBody, "[?&]token=([A-Za-z0-9_%-]+)"))
            .Where(m => m.Success)
            .Select(m => Uri.UnescapeDataString(m.Groups[1].Value))
            .FirstOrDefault();
}

public sealed class FakePushSender : Pactogg.Api.Infrastructure.Push.IPushSender
{
    public ConcurrentQueue<(string Token, Pactogg.Api.Infrastructure.Push.PushMessage Message)> Sent { get; } = new();
    public HashSet<string> Unregistered { get; } = [];

    public bool IsConfigured => true;

    public Task<Pactogg.Api.Infrastructure.Push.PushResult> SendAsync(IReadOnlyCollection<string> tokens, Pactogg.Api.Infrastructure.Push.PushMessage message, CancellationToken cancellationToken)
    {
        var invalid = tokens.Where(Unregistered.Contains).ToList();
        foreach (var token in tokens.Except(invalid))
        {
            Sent.Enqueue((token, message));
        }

        return Task.FromResult(new Pactogg.Api.Infrastructure.Push.PushResult(tokens.Count - invalid.Count, invalid));
    }
}

public sealed class InMemoryReportRepository : Pactogg.Api.Modules.Reports.IReportRepository
{
    private readonly ConcurrentDictionary<ObjectId, Pactogg.Api.Modules.Reports.Report> _items = new();

    public Task<bool> TryCreateAsync(Pactogg.Api.Modules.Reports.Report report, CancellationToken cancellationToken)
    {
        lock (_items)
        {
            if (_items.Values.Any(x => x.ReporterId == report.ReporterId && x.TargetType == report.TargetType && x.TargetId == report.TargetId)) return Task.FromResult(false);
            _items[report.Id] = report;
            return Task.FromResult(true);
        }
    }

    public Task<Pactogg.Api.Modules.Reports.Report?> GetByIdAsync(ObjectId id, CancellationToken cancellationToken) => Task.FromResult(_items.GetValueOrDefault(id));

    public Task<(IReadOnlyList<Pactogg.Api.Modules.Reports.Report> Items, bool HasMore)> ListByGroupAsync(ObjectId groupId, string? status, int limit, ObjectId? cursor, CancellationToken cancellationToken)
    {
        var q = _items.Values.Where(x => x.GroupId == groupId && (status == null || x.Status == status) && (cursor == null || x.Id < cursor)).OrderByDescending(x => x.Id).Take(limit + 1).ToList();
        return Task.FromResult<(IReadOnlyList<Pactogg.Api.Modules.Reports.Report>, bool)>((q.Take(limit).ToList(), q.Count > limit));
    }

    public Task<Pactogg.Api.Modules.Reports.Report?> TryResolveAsync(ObjectId id, string status, ObjectId by, DateTime now, CancellationToken cancellationToken)
    {
        if (!_items.TryGetValue(id, out var r) || r.Status != "open") return Task.FromResult<Pactogg.Api.Modules.Reports.Report?>(null);
        r.Status = status; r.ResolvedBy = by; r.ResolvedAt = now;
        return Task.FromResult<Pactogg.Api.Modules.Reports.Report?>(r);
    }

    public Task ResolveSameTargetAsync(ObjectId groupId, string targetType, ObjectId targetId, string status, ObjectId by, DateTime now, CancellationToken cancellationToken)
    {
        foreach (var r in _items.Values.Where(x => x.GroupId == groupId && x.TargetType == targetType && x.TargetId == targetId && x.Status == "open")) { r.Status = status; r.ResolvedBy = by; r.ResolvedAt = now; }
        return Task.CompletedTask;
    }
}

public sealed class InMemoryBlockRepository : Pactogg.Api.Modules.Reports.IBlockRepository
{
    private readonly ConcurrentDictionary<(ObjectId, ObjectId), Pactogg.Api.Modules.Reports.UserBlock> _items = new();

    public Task<bool> TryBlockAsync(Pactogg.Api.Modules.Reports.UserBlock block, CancellationToken cancellationToken) => Task.FromResult(_items.TryAdd((block.BlockerId, block.BlockedId), block));

    public Task<bool> UnblockAsync(ObjectId blockerId, ObjectId blockedId, CancellationToken cancellationToken) => Task.FromResult(_items.TryRemove((blockerId, blockedId), out _));

    public Task<bool> IsBlockedAsync(ObjectId blockerId, ObjectId blockedId, CancellationToken cancellationToken) => Task.FromResult(_items.ContainsKey((blockerId, blockedId)));

    public Task<IReadOnlyList<ObjectId>> ListBlockedAsync(ObjectId blockerId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ObjectId>>(_items.Keys.Where(k => k.Item1 == blockerId).Select(k => k.Item2).ToList());

    public Task DeleteAllForUserAsync(ObjectId userId, CancellationToken cancellationToken)
    {
        foreach (var key in _items.Keys.Where(k => k.Item1 == userId || k.Item2 == userId).ToList()) _items.TryRemove(key, out _);
        return Task.CompletedTask;
    }
}

public sealed class InMemoryAchievementRepository : Pactogg.Api.Modules.Reputation.IAchievementRepository
{
    private readonly ConcurrentDictionary<string, Pactogg.Api.Modules.Reputation.Achievement> _items = new();

    public IReadOnlyList<Pactogg.Api.Modules.Reputation.Achievement> All => _items.Values.ToList();

    public Task<bool> TryAwardAsync(Pactogg.Api.Modules.Reputation.Achievement achievement, CancellationToken cancellationToken) =>
        Task.FromResult(_items.TryAdd($"{achievement.UserId}:{achievement.Code}:{achievement.SourceKey}", achievement));

    public Task<IReadOnlyList<Pactogg.Api.Modules.Reputation.Achievement>> ListByUserAsync(ObjectId userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Pactogg.Api.Modules.Reputation.Achievement>>(_items.Values.Where(x => x.UserId == userId).OrderByDescending(x => x.EarnedAt).ToList());
}

/// <summary>Proveedor de IA falso para spec 005: guarda lo que se le envió y responde lo que la prueba programe.</summary>
public sealed class FakeDraftProvider : Pactogg.Api.Infrastructure.Ai.IContractDraftProvider
{
    private readonly ConcurrentQueue<string> _responses = new();

    public bool IsConfigured { get; set; } = true;
    public TimeSpan Delay { get; set; } = TimeSpan.Zero;
    public bool Throw { get; set; }
    public string Default { get; set; } = "{\"rival\":null,\"game\":\"Valorant\",\"condition\":\"Ganar una partida\",\"reward\":\"Unos tacos\"}";
    public int Calls => Volatile.Read(ref _calls);
    public string? LastSystemPrompt { get; private set; }
    public string? LastUserData { get; private set; }
    private int _calls;

    public void Enqueue(params string[] responses)
    {
        foreach (var response in responses)
        {
            _responses.Enqueue(response);
        }
    }

    public void Reset()
    {
        _responses.Clear();
        IsConfigured = true;
        Delay = TimeSpan.Zero;
        Throw = false;
        Interlocked.Exchange(ref _calls, 0);
    }

    public async Task<string> CompleteAsync(string systemPrompt, string userData, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        LastSystemPrompt = systemPrompt;
        LastUserData = userData;
        if (Delay > TimeSpan.Zero)
        {
            await Task.Delay(Delay, cancellationToken);
        }

        if (Throw)
        {
            throw new HttpRequestException("proveedor caído");
        }

        return _responses.TryDequeue(out var response) ? response : Default;
    }
}
