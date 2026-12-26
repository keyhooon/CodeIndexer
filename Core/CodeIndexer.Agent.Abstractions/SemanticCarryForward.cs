// Carries prior semantic relationships, groups and memberships forward onto fresh semantic nodes.

using CodeIndexer.Semantic.Domain;

namespace CodeIndexer.Agent.Abstractions;

/// <summary>
/// Merges a previously inferred semantic index into a freshly produced node set. Prior semantic entity identifiers
/// are remapped to the current entities that describe the same source code (by <see cref="SemanticEntity.SourceEntityId"/>,
/// falling back to a unique name match), so relationships and groups accumulate across iterations instead of being
/// discarded when node identifiers change.
/// </summary>
public static class SemanticCarryForward
{
    /// <summary>
    /// Returns <paramref name="current"/> augmented with the relationships, groups and memberships of
    /// <paramref name="prior"/> that still resolve against the current entities.
    /// </summary>
    /// <param name="current">Freshly produced semantic index.</param>
    /// <param name="prior">Previously inferred semantic index, or <see langword="null"/> when none exists.</param>
    /// <returns>The merged semantic index.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="current"/> is <see langword="null"/>.</exception>
    public static SemanticIndex Merge(SemanticIndex current, SemanticIndex? prior)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (prior is null)
            return current;
        var priorEntities = prior.EnumerateEntities().ToDictionary(entity => entity.Id, StringComparer.Ordinal);
        if (priorEntities.Count == 0)
            return current;
        var currentEntities = current.EnumerateEntities().ToArray();
        var currentIds = currentEntities.Select(entity => entity.Id).ToHashSet(StringComparer.Ordinal);
        var bySource = currentEntities
            .Where(entity => entity.SourceEntityId is not null)
            .GroupBy(entity => entity.SourceEntityId!, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.First().Id, StringComparer.Ordinal);
        var byName = currentEntities
            .GroupBy(entity => entity.Name, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.First().Id, StringComparer.Ordinal);

        string? Map(string priorId)
        {
            if (currentIds.Contains(priorId))
                return priorId;
            if (!priorEntities.TryGetValue(priorId, out var priorEntity))
                return null;
            if (priorEntity.SourceEntityId is not null &&
                bySource.TryGetValue(priorEntity.SourceEntityId, out var mapped))
                return mapped;
            return byName.TryGetValue(priorEntity.Name, out var named) ? named : null;
        }

        var relationships = current.Relationships.ToList();
        foreach (var relationship in prior.Relationships)
        {
            var source = Map(relationship.SourceId);
            if (source is null)
                continue;
            var target = relationship.TargetId is null ? null : Map(relationship.TargetId);
            if (!relationships.Any(existing => existing.SourceId == source && existing.TargetId == target &&
                existing.Kind == relationship.Kind))
                relationships.Add(relationship with { SourceId = source, TargetId = target });
        }

        var groups = (current.Groups ?? []).ToList();
        var memberships = (current.GroupMembers ?? []).ToList();
        var priorGroups = prior.Groups ?? [];
        foreach (var group in priorGroups)
        {
            if (!groups.Any(existing => existing.Id == group.Id))
                groups.Add(group);
        }
        foreach (var membership in prior.GroupMembers ?? [])
        {
            if (!groups.Any(group => group.Id == membership.GroupId))
                continue;
            var memberId = membership.MemberDomain == SemanticGroupMemberDomain.Semantic
                ? Map(membership.MemberId)
                : membership.MemberId;
            if (memberId is null)
                continue;
            if (!memberships.Any(existing => existing.GroupId == membership.GroupId &&
                existing.MemberId == memberId && existing.MemberDomain == membership.MemberDomain))
                memberships.Add(membership with { MemberId = memberId });
        }

        return current with
        {
            Relationships = relationships,
            Groups = groups.Count == 0 ? current.Groups : groups,
            GroupMembers = memberships.Count == 0 ? current.GroupMembers : memberships
        };
    }
}
