namespace CodeIndexing.Agent;

internal sealed record AgentOutput(AgentEntity[]? Entities, AgentRelationship[]? Relationships, AgentGroup[]? Groups);
internal sealed record AgentEntity(string? Id, string? Name, string? SourceEntityId, string? Responsibility, string? Usage);
internal sealed record AgentRelationship(string? SourceId, string? TargetId, string? Kind);
internal sealed record AgentGroup(string? Id, string? Name, string? Description, string[]? EntityIds);
