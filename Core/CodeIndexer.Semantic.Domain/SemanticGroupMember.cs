namespace CodeIndexer.Semantic.Domain;

/// <summary>An explicit assertion that an entity belongs to a semantic group.</summary>
/// <param name="GroupId">Identifier of the group in the same semantic index.</param>
/// <param name="MemberId">Identifier in the specified member domain.</param>
/// <param name="MemberDomain">Domain containing the member entity.</param>
/// <param name="Context">Origin, evidence and confidence for the membership.</param>
public sealed record SemanticGroupMember(string GroupId, string MemberId, SemanticGroupMemberDomain MemberDomain,
    SemanticAssertionContext Context);
