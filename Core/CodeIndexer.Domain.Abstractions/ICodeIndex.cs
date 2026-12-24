namespace CodeIndexer.Domain.Abstractions;

/// <summary>Metadata common to syntax and semantic index snapshots.</summary>
public interface ICodeIndex
{
    /// <summary>Repository and revision described by the index.</summary>
    RepositoryDescriptor Repository { get; }

    /// <summary>Time when this index was produced.</summary>
    DateTimeOffset CreatedAtUtc { get; }
}
