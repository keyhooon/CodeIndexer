// Roslyn implementation of the code analyzer.
// Parses C# with a syntax tree only, so the analyzer never needs a compilation, project references or
// restore state. Declarations, structural relationships and syntax diagnostics are emitted into the domain model.

using System.Text;
using CodeIndexer.Domain.Abstractions;
using CodeIndexer.Syntax.Domain;
using CodeRepository.Domain;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CodeAnalysis;

/// <summary>
/// Extracts declarations and syntax diagnostics from C# sources.
/// Analysis is syntactic by design: base types and invocations are recorded by name, and overload or
/// reference resolution is left to consumers that own a compilation.
/// </summary>
public sealed class RoslynCodeAnalyzer : ICodeAnalyzer
{
    /// <inheritdoc />
    public bool CanAnalyze(string relativePath) => CodeLanguages.Detect(relativePath) == CodeLanguages.CSharp;

    /// <summary>
    /// Parses <paramref name="content"/> and walks it to collect declarations and relationships.
    /// Unsupported files still produce a <see cref="CodeFile"/> with an empty declaration set so the
    /// file inventory stays complete.
    /// </summary>
    /// <param name="relativePath">Repository relative path used for ids, spans and language detection.</param>
    /// <param name="content">Decoded C# source.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The domain result for the file.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="relativePath"/> is blank.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="content"/> is <see langword="null"/>.</exception>
    public async Task<CodeFile> AnalyzeAsync(string relativePath, string content,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        ArgumentNullException.ThrowIfNull(content);

        var language = CodeLanguages.Detect(relativePath);
        if (!CanAnalyze(relativePath))
            return new CodeFile(relativePath, language, [], [], []);

        var tree = CSharpSyntaxTree.ParseText(content, path: relativePath, cancellationToken: cancellationToken);
        var root = await tree.GetRootAsync(cancellationToken).ConfigureAwait(false);

        var walker = new DeclarationWalker(relativePath);
        walker.Visit(root);

        var diagnostics = tree.GetDiagnostics(cancellationToken)
            .Select(diagnostic =>
            {
                // Roslyn positions are zero based; the domain model exposes one based lines and columns.
                var position = diagnostic.Location.GetLineSpan().StartLinePosition;
                return new CodeDiagnostic(diagnostic.Id, diagnostic.Severity.ToString(), diagnostic.GetMessage(),
                    relativePath, position.Line + 1, position.Character + 1);
            })
            .ToArray();

        return new CodeFile(relativePath, language, walker.Entities, walker.Relationships, diagnostics);
    }

    /// <summary>
    /// Syntax walker that materializes declarations, scope based containment and syntactic relationships.
    /// Entity ids are file relative and derived from declaration order, which keeps them stable for a given
    /// file revision without requiring a semantic model.
    /// </summary>
    private sealed class DeclarationWalker : CSharpSyntaxWalker
    {
        private readonly string _filePath;
        private readonly HashSet<string> _interfaceNames;
        private readonly List<CodeEntity> _entities = [];
        private readonly List<CodeRelationship> _relationships = [];
        private readonly Stack<ScopeFrame> _scope = new();
        private int _ordinal;

        public DeclarationWalker(string filePath)
        {
            _filePath = filePath;
            _interfaceNames = new HashSet<string>(StringComparer.Ordinal);
        }

        public IReadOnlyList<CodeEntity> Entities => _entities;

        public IReadOnlyList<CodeRelationship> Relationships => _relationships;

        /// <summary>
        /// Collects interface names of the whole file once, before the walk, so that a base type can be
        /// classified as <see cref="CodeRelationshipKind.Implements"/> instead of
        /// <see cref="CodeRelationshipKind.Inherits"/>.
        /// </summary>
        public override void Visit(SyntaxNode? node)
        {
            if (node is null)
                return;

            if (_ordinal == 0 && node is CompilationUnitSyntax compilationUnit)
            {
                foreach (var declaration in compilationUnit.DescendantNodes().OfType<InterfaceDeclarationSyntax>())
                    _interfaceNames.Add(declaration.Identifier.ValueText);
            }

            base.Visit(node);
        }

        public override void VisitNamespaceDeclaration(NamespaceDeclarationSyntax node) =>
            VisitContainer(node, CodeEntityKind.Namespace, node.Name.ToString(), () => base.VisitNamespaceDeclaration(node));

        public override void VisitFileScopedNamespaceDeclaration(FileScopedNamespaceDeclarationSyntax node) =>
            VisitContainer(node, CodeEntityKind.Namespace, node.Name.ToString(),
                () => base.VisitFileScopedNamespaceDeclaration(node));

        public override void VisitClassDeclaration(ClassDeclarationSyntax node) =>
            VisitContainer(node, CodeEntityKind.Class, node.Identifier.ValueText, () => base.VisitClassDeclaration(node));

        public override void VisitStructDeclaration(StructDeclarationSyntax node) =>
            VisitContainer(node, CodeEntityKind.Struct, node.Identifier.ValueText, () => base.VisitStructDeclaration(node));

        public override void VisitInterfaceDeclaration(InterfaceDeclarationSyntax node) =>
            VisitContainer(node, CodeEntityKind.Interface, node.Identifier.ValueText,
                () => base.VisitInterfaceDeclaration(node));

        public override void VisitRecordDeclaration(RecordDeclarationSyntax node) =>
            VisitContainer(node, node.Kind() == SyntaxKind.RecordStructDeclaration
                    ? CodeEntityKind.RecordStruct
                    : CodeEntityKind.Record,
                node.Identifier.ValueText, () => base.VisitRecordDeclaration(node));

        public override void VisitEnumDeclaration(EnumDeclarationSyntax node) =>
            VisitContainer(node, CodeEntityKind.Enum, node.Identifier.ValueText, () => base.VisitEnumDeclaration(node));

        public override void VisitDelegateDeclaration(DelegateDeclarationSyntax node)
        {
            Register(node, CodeEntityKind.Delegate, node.Identifier.ValueText);
            base.VisitDelegateDeclaration(node);
        }

        public override void VisitMethodDeclaration(MethodDeclarationSyntax node) =>
            VisitContainer(node, CodeEntityKind.Method, node.Identifier.ValueText, () => base.VisitMethodDeclaration(node));

        public override void VisitConstructorDeclaration(ConstructorDeclarationSyntax node) =>
            VisitContainer(node, CodeEntityKind.Constructor, node.Identifier.ValueText,
                () => base.VisitConstructorDeclaration(node));

        public override void VisitDestructorDeclaration(DestructorDeclarationSyntax node) =>
            VisitContainer(node, CodeEntityKind.Destructor, node.Identifier.ValueText,
                () => base.VisitDestructorDeclaration(node));

        public override void VisitOperatorDeclaration(OperatorDeclarationSyntax node) =>
            VisitContainer(node, CodeEntityKind.Operator, $"operator {node.OperatorToken.ValueText}",
                () => base.VisitOperatorDeclaration(node));

        public override void VisitConversionOperatorDeclaration(ConversionOperatorDeclarationSyntax node) =>
            VisitContainer(node, CodeEntityKind.ConversionOperator,
                $"{node.ImplicitOrExplicitKeyword.ValueText} {Collapse(node.Type.ToString(), 120)}",
                () => base.VisitConversionOperatorDeclaration(node));

        public override void VisitLocalFunctionStatement(LocalFunctionStatementSyntax node) =>
            VisitContainer(node, CodeEntityKind.LocalFunction, node.Identifier.ValueText,
                () => base.VisitLocalFunctionStatement(node));

        public override void VisitPropertyDeclaration(PropertyDeclarationSyntax node)
        {
            Register(node, CodeEntityKind.Property, node.Identifier.ValueText);
            base.VisitPropertyDeclaration(node);
        }

        public override void VisitIndexerDeclaration(IndexerDeclarationSyntax node)
        {
            Register(node, CodeEntityKind.Indexer, "this[]");
            base.VisitIndexerDeclaration(node);
        }

        public override void VisitEventDeclaration(EventDeclarationSyntax node)
        {
            Register(node, CodeEntityKind.Event, node.Identifier.ValueText);
            base.VisitEventDeclaration(node);
        }

        public override void VisitEventFieldDeclaration(EventFieldDeclarationSyntax node)
        {
            foreach (var variable in node.Declaration.Variables)
                Register(node, CodeEntityKind.Event, variable.Identifier.ValueText);
            base.VisitEventFieldDeclaration(node);
        }

        public override void VisitFieldDeclaration(FieldDeclarationSyntax node)
        {
            foreach (var variable in node.Declaration.Variables)
            {
                var id = Register(node, CodeEntityKind.Field, variable.Identifier.ValueText);
                AddRelationship(id, CodeRelationshipKind.References, Collapse(node.Declaration.Type.ToString(), 120));
            }

            base.VisitFieldDeclaration(node);
        }

        public override void VisitEnumMemberDeclaration(EnumMemberDeclarationSyntax node)
        {
            Register(node, CodeEntityKind.EnumMember, node.Identifier.ValueText);
            base.VisitEnumMemberDeclaration(node);
        }

        private void VisitContainer(SyntaxNode node, CodeEntityKind kind, string name, Action visitChildren)
        {
            // The scope stack is what turns a flat declaration list into a hierarchy: every child registered while
            // the frame is pushed gets the frame id as parent and inherits its qualified name prefix.
            var id = Register(node, kind, name);
            _scope.Push(new ScopeFrame(id, name));
            visitChildren();
            _scope.Pop();
        }

        private string Register(SyntaxNode node, CodeEntityKind kind, string name)
        {
            // Ids stay readable and deterministic: file path plus the declaration ordinal within the file.
            var id = $"{_filePath}#{_ordinal++}";
            var span = ToSpan(node);
            var parentId = _scope.Count > 0 ? _scope.Peek().Id : null;
            var qualifiedName = _scope.Count == 0
                ? name
                : string.Join('.', _scope.Reverse().Select(frame => frame.Name).Append(name));
            var modifiers = GetModifiers(node);

            _entities.Add(new CodeEntity(id, kind, name, qualifiedName, parentId, BuildSignature(node), _filePath, span,
                modifiers, CodeTag.Empty));

            if (parentId is not null)
                AddRelationship(parentId, CodeRelationshipKind.Contains, name, id);

            if (node is TypeDeclarationSyntax typeDeclaration)
                RegisterBaseTypes(id, typeDeclaration);

            if (modifiers.Contains("override", StringComparer.Ordinal))
                AddRelationship(id, CodeRelationshipKind.Overrides, name);

            if (kind is CodeEntityKind.Method or CodeEntityKind.LocalFunction or CodeEntityKind.Constructor or
                CodeEntityKind.Destructor or CodeEntityKind.Operator or CodeEntityKind.ConversionOperator)
                RegisterInvocations(node, id);

            return id;
        }

        private void RegisterBaseTypes(string sourceId, TypeDeclarationSyntax declaration)
        {
            // Base lists are tapped in source order, so a class that lists an interface first reports it first.
            if (declaration.BaseList is null)
                return;

            foreach (var baseType in declaration.BaseList.Types)
            {
                var name = Collapse(baseType.Type.ToString(), 200);
                if (name.Length == 0)
                    continue;

                var kind = _interfaceNames.Contains(name)
                    ? CodeRelationshipKind.Implements
                    : CodeRelationshipKind.Inherits;
                AddRelationship(sourceId, kind, name);
            }
        }

        private void RegisterInvocations(SyntaxNode node, string sourceId)
        {
            // The predicate receives the starting node as well, so it must accept the current node; otherwise
            // local functions seeded here would report nothing. Nested local functions are skipped because they
            // are registered separately and must own their own invocations.
            var descendants = node.DescendantNodes(
                descendIntoChildren: child => child == node || child is not LocalFunctionStatementSyntax);
            foreach (var descendant in descendants)
            {
                switch (descendant)
                {
                    case InvocationExpressionSyntax invocation when GetInvokedName(invocation) is { Length: > 0 } name:
                        AddRelationship(sourceId, CodeRelationshipKind.Calls, name);
                        break;
                    case ObjectCreationExpressionSyntax creation:
                        AddRelationship(sourceId, CodeRelationshipKind.Creates,
                            Collapse(creation.Type.ToString(), 200));
                        break;
                }
            }
        }

        private static string? GetInvokedName(InvocationExpressionSyntax invocation) => invocation.Expression switch
        {
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            GenericNameSyntax generic => generic.Identifier.ValueText,
            MemberAccessExpressionSyntax { Name: IdentifierNameSyntax identifier } => identifier.Identifier.ValueText,
            MemberAccessExpressionSyntax { Name: GenericNameSyntax generic } => generic.Identifier.ValueText,
            _ => null
        };

        private void AddRelationship(string sourceId, CodeRelationshipKind kind, string targetName, string? targetId = null)
        {
            if (string.IsNullOrWhiteSpace(targetName))
                return;
            _relationships.Add(new CodeRelationship(sourceId, kind, targetName, targetId));
        }

        private CodeSpan ToSpan(SyntaxNode node)
        {
            var span = node.GetLocation().GetLineSpan();
            return new CodeSpan(_filePath, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1,
                span.EndLinePosition.Line + 1, span.EndLinePosition.Character + 1);
        }

        private static string BuildSignature(SyntaxNode node)
        {
            // Signatures are derived from declaration headers with bodies removed, so they stay short and
            // useful for display, logging and embedding without leaking implementation bodies.
            var text = node switch
            {
                BaseMethodDeclarationSyntax method => method.WithBody(null).WithExpressionBody(null).ToString(),
                LocalFunctionStatementSyntax local => local.WithBody(null).WithExpressionBody(null).ToString(),
                _ => node.ToString()
            };

            var openBrace = text.IndexOf('{');
            if (openBrace >= 0)
                text = text[..openBrace];

            var length = node is BaseTypeDeclarationSyntax ? 300 : 400;
            return Collapse(text, length);
        }

        private static IReadOnlyList<string> GetModifiers(SyntaxNode node) => node switch
        {
            BaseTypeDeclarationSyntax declaration => declaration.Modifiers.Select(token => token.ValueText).ToArray(),
            DelegateDeclarationSyntax declaration => declaration.Modifiers.Select(token => token.ValueText).ToArray(),
            BaseMethodDeclarationSyntax declaration => declaration.Modifiers.Select(token => token.ValueText).ToArray(),
            LocalFunctionStatementSyntax declaration => declaration.Modifiers.Select(token => token.ValueText).ToArray(),
            PropertyDeclarationSyntax declaration => declaration.Modifiers.Select(token => token.ValueText).ToArray(),
            IndexerDeclarationSyntax declaration => declaration.Modifiers.Select(token => token.ValueText).ToArray(),
            FieldDeclarationSyntax declaration => declaration.Modifiers.Select(token => token.ValueText).ToArray(),
            EventDeclarationSyntax declaration => declaration.Modifiers.Select(token => token.ValueText).ToArray(),
            EventFieldDeclarationSyntax declaration => declaration.Modifiers.Select(token => token.ValueText).ToArray(),
            _ => []
        };

        private static string Collapse(string text, int maxLength)
        {
            // Whitespace is collapsed to a single space and long signatures are truncated with an ellipsis,
            // because the result is used in graph labels and embedding documents.
            var builder = new StringBuilder(Math.Min(text.Length, maxLength));
            var previousWasWhitespace = false;

            foreach (var character in text)
            {
                if (char.IsWhiteSpace(character))
                {
                    if (previousWasWhitespace || builder.Length == 0)
                        continue;
                    builder.Append(' ');
                    previousWasWhitespace = true;
                    continue;
                }

                builder.Append(character);
                previousWasWhitespace = false;
            }

            var collapsed = builder.ToString().Trim();
            return collapsed.Length <= maxLength ? collapsed : string.Concat(collapsed.AsSpan(0, maxLength), "...");
        }

        /// <summary>
        /// Frame of the current declaration scope: identity of the container and its name prefix.
        /// </summary>
        private readonly record struct ScopeFrame(string Id, string Name);
    }
}
