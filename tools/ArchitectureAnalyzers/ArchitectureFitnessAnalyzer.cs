using System.Collections.Immutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace OnlineGame.ArchitectureAnalyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ArchitectureFitnessAnalyzer : DiagnosticAnalyzer
{
    private const string Af01Id = "OGAF001";
    private const string Af02Id = "OGAF002";
    private const string Af05Id = "OGAF005";
    private const string Af08Id = "OGAF008";

    private static readonly ImmutableHashSet<string> CharacterInventoryMutations =
        ImmutableHashSet.Create(
            StringComparer.Ordinal,
            "RemoveItem",
            "TryAddInstance",
            "TryAddQuantity",
            "TryRemoveQuantity");

    private static readonly DiagnosticDescriptor Af01Rule = new(
        Af01Id,
        "AF01 Character must not depend on WorldItem",
        "AF01: Character must not reference WorldItem types. Reference found in {0}.{1}.",
        "Architecture",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor Af02Rule = new(
        Af02Id,
        "AF02 WorldItem must not depend on Inventory, Economy or Shop",
        "AF02: WorldItem must not reference Inventory, Economy or Shop. Reference found in {0}.{1}.",
        "Architecture",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor Af05Rule = new(
        Af05Id,
        "AF05 Shop must not mutate CharacterInventory directly",
        "AF05: Shop must not directly call CharacterInventory mutation methods. Call-site found in {0}.{1}.",
        "Architecture",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor Af08Rule = new(
        Af08Id,
        "AF08 Domain must not depend on UI or RPC adapters",
        "AF08: Domain code must not reference UI or RPC adapters. Reference found in {0}.{1}.",
        "Architecture",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(Af01Rule, Af02Rule, Af05Rule, Af08Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(startContext =>
        {
            ProjectPathMap pathMap = ProjectPathMap.Load(startContext.Options.AdditionalFiles);
            startContext.RegisterSyntaxNodeAction(
                syntaxContext => AnalyzeTypeDeclaration(syntaxContext, pathMap),
                SyntaxKind.ClassDeclaration,
                SyntaxKind.StructDeclaration,
                SyntaxKind.InterfaceDeclaration,
                SyntaxKind.RecordDeclaration,
                SyntaxKind.RecordStructDeclaration,
                SyntaxKind.EnumDeclaration,
                SyntaxKind.DelegateDeclaration);
        });
    }

    private static void AnalyzeTypeDeclaration(
        SyntaxNodeAnalysisContext context,
        ProjectPathMap pathMap)
    {
        if (context.SemanticModel.GetDeclaredSymbol(context.Node, context.CancellationToken)
            is not INamedTypeSymbol sourceType)
        {
            return;
        }

        string sourcePath = context.Node.SyntaxTree.FilePath;
        bool isCharacterSource = pathMap.IsCharacterDomainSource(sourceType, sourcePath);
        bool isWorldItemSource = pathMap.IsWorldItemDomainSource(sourceType, sourcePath);
        bool isShopSource = pathMap.IsShopSource(sourceType, sourcePath);
        bool isDomainSource = pathMap.IsDomainSource(sourceType, sourcePath);

        if (!isCharacterSource && !isWorldItemSource && !isShopSource && !isDomainSource)
        {
            return;
        }

        var reported = new HashSet<string>(StringComparer.Ordinal);
        IEnumerable<SyntaxNode> nodes = context.Node.DescendantNodesAndSelf(
            descendIntoChildren: child => !IsNestedTypeDeclaration(child, context.Node));

        foreach (SyntaxNode node in nodes)
        {
            if (node is not SimpleNameSyntax simpleName)
            {
                continue;
            }

            ISymbol? referencedSymbol = context.SemanticModel
                .GetSymbolInfo(simpleName, context.CancellationToken)
                .Symbol;

            TypeInfo typeInfo = context.SemanticModel.GetTypeInfo(
                simpleName,
                context.CancellationToken);

            var referencedTypes = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
            foreach (INamedTypeSymbol type in GetReferencedTypes(referencedSymbol))
            {
                referencedTypes.Add(type);
            }

            foreach (INamedTypeSymbol type in GetReferencedTypes(typeInfo.Type))
            {
                referencedTypes.Add(type);
            }

            foreach (INamedTypeSymbol type in GetReferencedTypes(typeInfo.ConvertedType))
            {
                referencedTypes.Add(type);
            }

            string memberName = GetMemberName(context.SemanticModel, simpleName, sourceType);

            if (isShopSource
                && referencedSymbol is IMethodSymbol invokedMethod
                && IsInvocationTarget(simpleName)
                && IsCharacterInventory(invokedMethod.ContainingType)
                && CharacterInventoryMutations.Contains(invokedMethod.Name))
            {
                ReportOnce(
                    context,
                    Af05Rule,
                    sourceType,
                    memberName,
                    simpleName,
                    reported,
                    Af05Id,
                    invokedMethod.Name);
            }

            foreach (INamedTypeSymbol referencedType in referencedTypes)
            {
                if (isCharacterSource && pathMap.IsWorldItemType(referencedType))
                {
                    ReportOnce(
                        context,
                        Af01Rule,
                        sourceType,
                        memberName,
                        simpleName,
                        reported,
                        Af01Id,
                        referencedType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
                }

                if (isWorldItemSource && pathMap.IsForbiddenWorldItemDependency(referencedType))
                {
                    ReportOnce(
                        context,
                        Af02Rule,
                        sourceType,
                        memberName,
                        simpleName,
                        reported,
                        Af02Id,
                        referencedType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
                }

                if (isDomainSource && pathMap.IsUiOrRpcAdapter(referencedType))
                {
                    ReportOnce(
                        context,
                        Af08Rule,
                        sourceType,
                        memberName,
                        simpleName,
                        reported,
                        Af08Id,
                        referencedType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
                }
            }
        }
    }

    private static bool IsNestedTypeDeclaration(SyntaxNode node, SyntaxNode currentType) =>
        node != currentType
        && (node is BaseTypeDeclarationSyntax || node is DelegateDeclarationSyntax);

    private static bool IsInvocationTarget(SimpleNameSyntax name) =>
        name.Ancestors()
            .OfType<InvocationExpressionSyntax>()
            .Any(invocation => invocation.Expression.Span.Contains(name.Span));

    private static bool IsCharacterInventory(INamedTypeSymbol type) =>
        string.Equals(type.Name, "CharacterInventory", StringComparison.Ordinal);

    private static string GetMemberName(
        SemanticModel semanticModel,
        SyntaxNode node,
        INamedTypeSymbol sourceType)
    {
        SyntaxNode? declaration = node.AncestorsAndSelf().FirstOrDefault(candidate =>
            candidate is VariableDeclaratorSyntax
            || candidate is BaseMethodDeclarationSyntax
            || candidate is PropertyDeclarationSyntax
            || candidate is EventDeclarationSyntax
            || candidate is IndexerDeclarationSyntax
            || candidate is LocalFunctionStatementSyntax
            || candidate is AccessorDeclarationSyntax);

        return declaration is null
            ? sourceType.Name
            : semanticModel.GetDeclaredSymbol(declaration)?.Name ?? sourceType.Name;
    }

    private static void ReportOnce(
        SyntaxNodeAnalysisContext context,
        DiagnosticDescriptor descriptor,
        INamedTypeSymbol sourceType,
        string memberName,
        SyntaxNode locationNode,
        HashSet<string> reported,
        string ruleId,
        string referencedIdentity)
    {
        string key = $"{ruleId}|{locationNode.SpanStart}|{referencedIdentity}";
        if (!reported.Add(key))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            descriptor,
            locationNode.GetLocation(),
            sourceType.Name,
            memberName));
    }

    private static IEnumerable<INamedTypeSymbol> GetReferencedTypes(ISymbol? symbol)
    {
        if (symbol is null)
        {
            yield break;
        }

        switch (symbol)
        {
            case IAliasSymbol alias:
                foreach (INamedTypeSymbol type in GetReferencedTypes(alias.Target))
                {
                    yield return type;
                }
                break;

            case INamedTypeSymbol namedType:
                foreach (INamedTypeSymbol type in GetReferencedTypes((ITypeSymbol)namedType))
                {
                    yield return type;
                }
                break;

            case IMethodSymbol method:
                foreach (INamedTypeSymbol type in GetReferencedTypes(method.ContainingType))
                {
                    yield return type;
                }
                foreach (INamedTypeSymbol type in GetReferencedTypes(method.ReturnType))
                {
                    yield return type;
                }
                foreach (IParameterSymbol parameter in method.Parameters)
                {
                    foreach (INamedTypeSymbol type in GetReferencedTypes(parameter.Type))
                    {
                        yield return type;
                    }
                }
                foreach (ITypeSymbol typeArgument in method.TypeArguments)
                {
                    foreach (INamedTypeSymbol type in GetReferencedTypes(typeArgument))
                    {
                        yield return type;
                    }
                }
                break;

            case IFieldSymbol field:
                foreach (INamedTypeSymbol type in GetReferencedTypes(field.ContainingType))
                {
                    yield return type;
                }
                foreach (INamedTypeSymbol type in GetReferencedTypes(field.Type))
                {
                    yield return type;
                }
                break;

            case IPropertySymbol property:
                foreach (INamedTypeSymbol type in GetReferencedTypes(property.ContainingType))
                {
                    yield return type;
                }
                foreach (INamedTypeSymbol type in GetReferencedTypes(property.Type))
                {
                    yield return type;
                }
                foreach (IParameterSymbol parameter in property.Parameters)
                {
                    foreach (INamedTypeSymbol type in GetReferencedTypes(parameter.Type))
                    {
                        yield return type;
                    }
                }
                break;

            case IEventSymbol eventSymbol:
                foreach (INamedTypeSymbol type in GetReferencedTypes(eventSymbol.ContainingType))
                {
                    yield return type;
                }
                foreach (INamedTypeSymbol type in GetReferencedTypes(eventSymbol.Type))
                {
                    yield return type;
                }
                break;

            case ILocalSymbol local:
                foreach (INamedTypeSymbol type in GetReferencedTypes(local.Type))
                {
                    yield return type;
                }
                break;

            case IParameterSymbol parameter:
                foreach (INamedTypeSymbol type in GetReferencedTypes(parameter.Type))
                {
                    yield return type;
                }
                break;

            case ITypeSymbol typeSymbol:
                foreach (INamedTypeSymbol type in GetReferencedTypes(typeSymbol))
                {
                    yield return type;
                }
                break;
        }
    }

    private static IEnumerable<INamedTypeSymbol> GetReferencedTypes(ITypeSymbol? type)
    {
        if (type is null)
        {
            yield break;
        }

        switch (type)
        {
            case INamedTypeSymbol namedType:
                yield return namedType.OriginalDefinition;

                if (namedType.ContainingType is not null)
                {
                    foreach (INamedTypeSymbol type in GetReferencedTypes(namedType.ContainingType))
                    {
                        yield return type;
                    }
                }

                foreach (ITypeSymbol argument in namedType.TypeArguments)
                {
                    foreach (INamedTypeSymbol type in GetReferencedTypes(argument))
                    {
                        yield return type;
                    }
                }
                break;

            case IArrayTypeSymbol arrayType:
                foreach (INamedTypeSymbol type in GetReferencedTypes(arrayType.ElementType))
                {
                    yield return type;
                }
                break;

            case IPointerTypeSymbol pointerType:
                foreach (INamedTypeSymbol type in GetReferencedTypes(pointerType.PointedAtType))
                {
                    yield return type;
                }
                break;

            case ITypeParameterSymbol typeParameter:
                foreach (ITypeSymbol constraint in typeParameter.ConstraintTypes)
                {
                    foreach (INamedTypeSymbol type in GetReferencedTypes(constraint))
                    {
                        yield return type;
                    }
                }
                break;
        }
    }

    private sealed class ProjectPathMap
    {
        private readonly Dictionary<string, ImmutableArray<PathPattern>> _subsystemPaths;
        private readonly Dictionary<string, ImmutableArray<PathPattern>> _domainPaths;
        private readonly ImmutableArray<PathPattern> _adapterPaths;

        private ProjectPathMap(
            Dictionary<string, ImmutableArray<PathPattern>> subsystemPaths,
            Dictionary<string, ImmutableArray<PathPattern>> domainPaths,
            ImmutableArray<PathPattern> adapterPaths)
        {
            _subsystemPaths = subsystemPaths;
            _domainPaths = domainPaths;
            _adapterPaths = adapterPaths;
        }

        public static ProjectPathMap Load(IEnumerable<AdditionalText> additionalFiles)
        {
            AdditionalText? contractFile = additionalFiles.FirstOrDefault(file =>
                string.Equals(
                    Path.GetFileName(file.Path),
                    ".agent-contract.yaml",
                    StringComparison.OrdinalIgnoreCase));

            if (contractFile?.GetText() is not { } sourceText)
            {
                throw new InvalidOperationException(
                    "ArchitectureFitnessAnalyzer requires .agent-contract.yaml as an AdditionalFile.");
            }

            using JsonDocument document = JsonDocument.Parse(sourceText.ToString());
            JsonElement root = document.RootElement;

            var subsystemPaths = new Dictionary<string, ImmutableArray<PathPattern>>(
                StringComparer.OrdinalIgnoreCase);

            if (root.TryGetProperty("subsystems", out JsonElement subsystems)
                && subsystems.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement subsystem in subsystems.EnumerateArray())
                {
                    if (!subsystem.TryGetProperty("name", out JsonElement nameElement)
                        || !subsystem.TryGetProperty("paths", out JsonElement pathsElement)
                        || pathsElement.ValueKind != JsonValueKind.Array)
                    {
                        continue;
                    }

                    string? name = nameElement.GetString();
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        continue;
                    }

                    subsystemPaths[name] = ParsePatterns(pathsElement);
                }
            }

            var domainPaths = new Dictionary<string, ImmutableArray<PathPattern>>(
                StringComparer.OrdinalIgnoreCase);

            if (root.TryGetProperty("domain_dependency_scopes", out JsonElement domainScopes)
                && domainScopes.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement scope in domainScopes.EnumerateArray())
                {
                    if (!scope.TryGetProperty("subsystem", out JsonElement nameElement)
                        || !scope.TryGetProperty("paths", out JsonElement pathsElement)
                        || pathsElement.ValueKind != JsonValueKind.Array)
                    {
                        continue;
                    }

                    string? name = nameElement.GetString();
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        domainPaths[name] = ParsePatterns(pathsElement);
                    }
                }
            }

            ImmutableArray<PathPattern> adapterPaths = ImmutableArray<PathPattern>.Empty;
            if (root.TryGetProperty("role_markers", out JsonElement roleMarkers)
                && roleMarkers.TryGetProperty("adapter", out JsonElement adapter)
                && adapter.TryGetProperty("paths", out JsonElement adapterPathElements)
                && adapterPathElements.ValueKind == JsonValueKind.Array)
            {
                adapterPaths = ParsePatterns(adapterPathElements);
            }

            return new ProjectPathMap(subsystemPaths, domainPaths, adapterPaths);
        }

        public bool IsCharacterDomainSource(INamedTypeSymbol type, string sourcePath) =>
            IsInDomain(type, sourcePath, "Character");

        public bool IsWorldItemDomainSource(INamedTypeSymbol type, string sourcePath) =>
            IsInDomain(type, sourcePath, "WorldItem");

        public bool IsShopSource(INamedTypeSymbol type, string sourcePath) =>
            type.Name is "ShopNetwork" or "ShopPurchaseCoordinator"
            || MatchesAny(GetDeclaredPaths(type, sourcePath), GetSubsystemPaths("Shop"))
            || MatchesPath(sourcePath, "scripts/shop/**");

        public bool IsDomainSource(INamedTypeSymbol type, string sourcePath) =>
            IsInDomain(type, sourcePath, "Character")
            || IsInDomain(type, sourcePath, "WorldItem")
            || IsInDomain(type, sourcePath, "Economy")
            || IsInDomain(type, sourcePath, "Match")
            || IsInDomain(type, sourcePath, "Round")
            || IsInDomain(type, sourcePath, "Bomb");

        public bool IsInDomain(INamedTypeSymbol type, string sourcePath, string domainName)
        {
            if (IsLegacyDomainType(type, domainName)
                || IsInDomainScope(type, sourcePath, domainName))
            {
                return true;
            }

            return string.Equals(domainName, "WorldItem", StringComparison.Ordinal)
                && MatchesPath(sourcePath, "scripts/world-item/**");
        }

        private static bool IsLegacyDomainType(INamedTypeSymbol type, string domainName) =>
            domainName switch
            {
                "Character" => type.Name == "CharacterInventory",
                "WorldItem" => type.Name == "WorldItemWorld",
                "Economy" => type.Name == "MatchEconomyRuntime",
                _ => false
            };

        public bool IsWorldItemType(INamedTypeSymbol type)
        {
            if (IsInDomain(type, string.Empty, "WorldItem")
                || MatchesAny(GetDeclaredPaths(type, string.Empty), GetSubsystemPaths("WorldItem")))
            {
                return true;
            }

            // Namespace is only a fallback hint when path/name identity is unavailable.
            return HasNamespaceHint(type, "Game.WorldItem");
        }

        public bool IsForbiddenWorldItemDependency(INamedTypeSymbol type)
        {
            if (type.Name is "CharacterInventory" or "MatchEconomyRuntime" or "ShopNetwork"
                or "ShopPurchaseCoordinator")
            {
                return true;
            }

            if (MatchesAny(GetDeclaredPaths(type, string.Empty), GetSubsystemPaths("Shop"))
                || MatchesPathForType(type, "scripts/shop/**"))
            {
                return true;
            }

            // Namespace is a secondary hint, not the identity source for the WorldItem owner.
            return HasNamespaceHint(type, "Game.Shop")
                || HasNamespaceHint(type, "Game.Economy");
        }

        public bool IsUiOrRpcAdapter(INamedTypeSymbol type)
        {
            string[] paths = GetDeclaredPaths(type, string.Empty).ToArray();
            if (MatchesAny(paths, GetSubsystemPaths("UI"))
                || MatchesAny(paths, _adapterPaths)
                || MatchesPathForType(type, "scripts/ui/**"))
            {
                return true;
            }

            if (type.DeclaringSyntaxReferences.Length > 0
                && (type.Name.EndsWith("View", StringComparison.Ordinal)
                    || type.Name.EndsWith("ViewController", StringComparison.Ordinal)
                    || type.Name.EndsWith("Network", StringComparison.Ordinal)
                    || type.Name.EndsWith("CompositionRoot", StringComparison.Ordinal)))
            {
                return true;
            }

            // Namespace is only a secondary hint for types whose source path is unavailable.
            return HasNamespaceHint(type, "Game.UI");
        }

        private bool IsInDomainScope(
            INamedTypeSymbol type,
            string sourcePath,
            params string[] subsystemNames)
        {
            string[] declaredPaths = GetDeclaredPaths(type, sourcePath).ToArray();
            foreach (string subsystemName in subsystemNames)
            {
                if (_domainPaths.TryGetValue(subsystemName, out ImmutableArray<PathPattern> patterns)
                    && MatchesAny(declaredPaths, patterns))
                {
                    return true;
                }
            }

            return false;
        }

        private IEnumerable<PathPattern> GetDomainPaths(string subsystemName) =>
            _domainPaths.TryGetValue(subsystemName, out ImmutableArray<PathPattern> patterns)
                ? patterns
                : ImmutableArray<PathPattern>.Empty;

        private IEnumerable<PathPattern> GetSubsystemPaths(string subsystemName) =>
            _subsystemPaths.TryGetValue(subsystemName, out ImmutableArray<PathPattern> patterns)
                ? patterns
                : ImmutableArray<PathPattern>.Empty;

        private static IEnumerable<string> GetDeclaredPaths(INamedTypeSymbol type, string fallbackPath)
        {
            foreach (SyntaxReference reference in type.DeclaringSyntaxReferences)
            {
                yield return reference.SyntaxTree.FilePath;
            }

            if (type.DeclaringSyntaxReferences.Length == 0 && !string.IsNullOrWhiteSpace(fallbackPath))
            {
                yield return fallbackPath;
            }
        }

        private static bool MatchesAny(
            IEnumerable<string> paths,
            IEnumerable<PathPattern> patterns)
        {
            foreach (string path in paths)
            {
                if (MatchesAny(path, patterns))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool MatchesAny(string path, IEnumerable<PathPattern> patterns) =>
            patterns.Any(pattern => pattern.IsMatch(path));

        private static bool MatchesPath(string path, string pattern) =>
            new PathPattern(pattern).IsMatch(path);

        private static bool MatchesPathForType(INamedTypeSymbol type, string pattern) =>
            MatchesAny(GetDeclaredPaths(type, string.Empty), new[] { new PathPattern(pattern) });

        private static bool HasNamespaceHint(INamedTypeSymbol type, string namespacePrefix)
        {
            string actualNamespace = type.ContainingNamespace?.ToDisplayString() ?? string.Empty;
            return string.Equals(actualNamespace, namespacePrefix, StringComparison.Ordinal)
                || actualNamespace.StartsWith(namespacePrefix + ".", StringComparison.Ordinal);
        }

        private static ImmutableArray<PathPattern> ParsePatterns(JsonElement paths)
        {
            var patterns = ImmutableArray.CreateBuilder<PathPattern>();
            foreach (JsonElement path in paths.EnumerateArray())
            {
                string? value = path.GetString();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    patterns.Add(new PathPattern(value));
                }
            }

            return patterns.ToImmutable();
        }
    }

    private sealed class PathPattern
    {
        private readonly Regex _regex;

        public PathPattern(string pattern)
        {
            string expression = "^" + Regex.Escape(pattern)
                .Replace("\\*\\*", ".*", StringComparison.Ordinal)
                .Replace("\\*", "[^/]*", StringComparison.Ordinal) + "$";

            _regex = new Regex(
                expression,
                RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        }

        public bool IsMatch(string path)
        {
            string normalized = NormalizePath(path);
            return _regex.IsMatch(normalized);
        }

        private static string NormalizePath(string path)
        {
            string normalized = path.Replace('\\', '/');
            int scriptsIndex = normalized.LastIndexOf("/scripts/", StringComparison.OrdinalIgnoreCase);
            if (scriptsIndex >= 0)
            {
                normalized = normalized[(scriptsIndex + 1)..];
            }

            while (normalized.StartsWith("./", StringComparison.Ordinal))
            {
                normalized = normalized[2..];
            }

            return normalized.TrimStart('/');
        }
    }
}
