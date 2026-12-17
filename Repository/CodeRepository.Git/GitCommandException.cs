// Failure raised when the git executable cannot be started or exits with a non zero code.

namespace CodeRepository.Git;

/// <summary>
/// Raised when a git invocation fails. The message always contains the executed command and the
/// captured standard error, so configuration problems do not need to be reproduced with the command line.
/// </summary>
/// <param name="message">Description of the failure.</param>
public sealed class GitCommandException(string message) : Exception(message);
