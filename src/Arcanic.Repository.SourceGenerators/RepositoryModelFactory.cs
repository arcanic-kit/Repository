using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Arcanic.Repository.SourceGenerators;

/// <summary>
/// Reads a repository class and writes the members of its decorators.
/// </summary>
internal static class RepositoryModelFactory
{
    internal const string Instrumentation = "global::Arcanic.Repository.Diagnostics.RepositoryInstrumentation";

    private const string Inner = "this._repository";

    private static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <summary>
    /// The model of <paramref name="type"/>, or <see langword="null"/> when it's not a repository the generator can
    /// decorate: a class derived from <c>EfCoreRepository</c> or <c>EfCoreReadRepository</c> that is concrete,
    /// non-generic and accessible from the rest of its assembly.
    /// </summary>
    public static RepositoryModel? Create(INamedTypeSymbol? type, Compilation compilation, CancellationToken cancellationToken)
    {
        if (type is not { TypeKind: TypeKind.Class, IsAbstract: false, IsStatic: false }
            || IsGeneric(type)
            || !compilation.IsSymbolAccessibleWithin(type, compilation.Assembly))
        {
            return null;
        }

        var baseRepository = FindBaseRepository(type);

        if (baseRepository is null)
        {
            return null;
        }

        var repositories = type.AllInterfaces.Where(IsRepositoryInterface).ToArray();
        var repository = new RepositoryContext(
            type.ToDisplayString(TypeFormat),
            baseRepository.TypeArguments[1].ToDisplayString(TypeFormat),
            IsRead: baseRepository.Name == "EfCoreReadRepository");
        var decorators = new List<DecoratorModel>();

        foreach (var candidate in type.AllInterfaces)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // The interfaces the repository is registered as: those that are, or extend, a closed IRepository<,> or
            // IReadRepository<,>.
            var isRepository = repositories.Contains(candidate, SymbolEqualityComparer.Default)
                || candidate.AllInterfaces.Any(inherited => repositories.Contains(inherited, SymbolEqualityComparer.Default));

            if (!isRepository || !compilation.IsSymbolAccessibleWithin(candidate, compilation.Assembly))
            {
                continue;
            }

            if (WriteMembers(candidate, repository) is { } members)
            {
                decorators.Add(new DecoratorModel(candidate.ToDisplayString(TypeFormat), candidate.Name, new EquatableArray<string>(members)));
            }
        }

        return decorators.Count == 0
            ? null
            : new RepositoryModel(repository.TypeName, type.Name, new EquatableArray<DecoratorModel>([.. decorators]));
    }

    private static bool IsGeneric(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.IsGenericType)
            {
                return true;
            }
        }

        return false;
    }

    private static INamedTypeSymbol? FindBaseRepository(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: "EfCoreRepository" or "EfCoreReadRepository", Arity: 3 } && IsInArcanicRepository(current))
            {
                return current;
            }
        }

        return null;
    }

    private static bool IsRepositoryInterface(INamedTypeSymbol type) =>
        type is { Name: "IRepository" or "IReadRepository", Arity: 2 } && IsInArcanicRepository(type);

    private static bool IsInArcanicRepository(INamedTypeSymbol type) =>
        type.ContainingNamespace is { Name: "Repository", ContainingNamespace: { Name: "Arcanic", ContainingNamespace.IsGlobalNamespace: true } };

    /// <summary>
    /// Explicit implementations of every abstract member of <paramref name="decorated"/> and the interfaces it extends,
    /// or <see langword="null"/> when one of them can't be forwarded (a static abstract member, an init accessor, a
    /// pointer).
    /// </summary>
    private static string[]? WriteMembers(INamedTypeSymbol decorated, RepositoryContext repository)
    {
        var members = new List<string>();

        foreach (var declaringInterface in new[] { decorated }.Concat(decorated.AllInterfaces))
        {
            foreach (var member in declaringInterface.GetMembers())
            {
                if (member.IsStatic)
                {
                    if (member.IsAbstract)
                    {
                        return null;
                    }

                    continue;
                }

                // Members with a default implementation keep it.
                if (!member.IsAbstract)
                {
                    continue;
                }

                var written = member switch
                {
                    IMethodSymbol { MethodKind: MethodKind.Ordinary } method => WriteMethod(method, repository),
                    IMethodSymbol => string.Empty, // accessors, written with their property or event
                    IPropertySymbol property => WriteProperty(property),
                    IEventSymbol @event => WriteEvent(@event),
                    _ => string.Empty,
                };

                if (written is null)
                {
                    return null;
                }

                if (written.Length > 0)
                {
                    members.Add(written);
                }
            }
        }

        return [.. members];
    }

    private static string? WriteMethod(IMethodSymbol method, RepositoryContext repository)
    {
        if (HasPointer(method.ReturnType) || method.Parameters.Any(parameter => HasPointer(parameter.Type)))
        {
            return null;
        }

        var interfaceName = method.ContainingType.ToDisplayString(TypeFormat);
        var name = Escape(method.Name);
        var typeParameters = method.TypeParameters.Length == 0
            ? string.Empty
            : "<" + string.Join(", ", method.TypeParameters.Select(typeParameter => Escape(typeParameter.Name))) + ">";
        var constraints = string.Concat(method.TypeParameters.Select(WriteConstraint));
        var returnType = method.ReturnType.ToDisplayString(TypeFormat);
        var refKind = method.ReturnsByRefReadonly ? "ref readonly " : method.ReturnsByRef ? "ref " : string.Empty;
        var parameters = string.Join(", ", method.Parameters.Select(WriteParameter));
        var arguments = string.Join(", ", method.Parameters.Select(WriteArgument));
        var signature = $"{refKind}{returnType} {interfaceName}.{name}{typeParameters}({parameters}){constraints}";

        if (!IsTraced(method, out var hasResult))
        {
            var forward = method.ReturnsByRef || method.ReturnsByRefReadonly ? "ref " : string.Empty;
            return $"""
                        {signature}
                            => {forward}(({interfaceName}){Inner}).{name}{typeParameters}({arguments});
                """;
        }

        var cancellationToken = method.Parameters.FirstOrDefault(parameter => IsCancellationToken(parameter.Type)) is { } token
            ? Escape(token.Name)
            : "default";
        var traceParameters = string.Concat(method.Parameters.Select(parameter => ", " + WriteParameter(parameter)));
        var traceArguments = string.Concat(method.Parameters.Select(parameter => ", " + Escape(parameter.Name)));
        var awaitCall = $"await (({interfaceName})__repository).{name}{typeParameters}({arguments}).ConfigureAwait(false);";

        return $$"""
                    {{signature}}
                    {
                        if (!{{Instrumentation}}.IsEnabled)
                        {
                            return (({{interfaceName}}){{Inner}}).{{name}}{{typeParameters}}({{arguments}});
                        }

                        return __Trace({{Inner}}{{traceArguments}});

                        static async {{returnType}} __Trace({{repository.TypeName}} __repository{{traceParameters}})
                        {
                            var __operation = {{Instrumentation}}.StartOperation(typeof({{repository.TypeName}}), typeof({{repository.AggregateTypeName}}), {{(repository.IsRead ? "true" : "false")}}, "{{method.Name}}", {{cancellationToken}});

                            try
                            {
                                {{(hasResult ? "var __result = " + awaitCall : awaitCall)}}
                                __operation.Complete();{{(hasResult ? "\n                    return __result;" : string.Empty)}}
                            }
                            catch (global::System.Exception __exception)
                            {
                                __operation.Complete(__exception);
                                throw;
                            }
                        }
                    }
            """;
    }

    private static string? WriteProperty(IPropertySymbol property)
    {
        if (property.SetMethod is { IsInitOnly: true } || HasPointer(property.Type) || property.Parameters.Any(parameter => HasPointer(parameter.Type)))
        {
            return null;
        }

        var interfaceName = property.ContainingType.ToDisplayString(TypeFormat);
        var type = property.Type.ToDisplayString(TypeFormat);
        var target = $"(({interfaceName}){Inner})";
        string declaration, access;

        if (property.IsIndexer)
        {
            declaration = $"this[{string.Join(", ", property.Parameters.Select(WriteParameter))}]";
            access = $"{target}[{string.Join(", ", property.Parameters.Select(WriteArgument))}]";
        }
        else
        {
            declaration = Escape(property.Name);
            access = $"{target}.{Escape(property.Name)}";
        }

        if (property.ReturnsByRef || property.ReturnsByRefReadonly)
        {
            var refKind = property.ReturnsByRefReadonly ? "ref readonly " : "ref ";
            return $"""
                        {refKind}{type} {interfaceName}.{declaration} => ref {access};
                """;
        }

        var accessors = new StringBuilder();

        if (property.GetMethod is not null)
        {
            accessors.Append($"\n            get => {access};");
        }

        if (property.SetMethod is not null)
        {
            accessors.Append($"\n            set => {access} = value;");
        }

        return $$"""
                    {{type}} {{interfaceName}}.{{declaration}}
                    {{{accessors}}
                    }
            """;
    }

    private static string? WriteEvent(IEventSymbol @event)
    {
        var interfaceName = @event.ContainingType.ToDisplayString(TypeFormat);
        var name = Escape(@event.Name);
        var access = $"(({interfaceName}){Inner}).{name}";

        return $$"""
                    event {{@event.Type.ToDisplayString(TypeFormat)}} {{interfaceName}}.{{name}}
                    {
                        add => {{access}} += value;
                        remove => {{access}} -= value;
                    }
            """;
    }

    /// <summary>
    /// Whether <paramref name="method"/> runs inside a span: it returns a <c>Task</c> or a <c>ValueTask</c>, can be
    /// awaited from an async method (no <c>ref</c>, <c>out</c> or <c>in</c> parameter, no <c>ref struct</c>), and isn't
    /// <c>IRepository&lt;,&gt;.AddAsync</c>, which only stages the aggregate.
    /// </summary>
    private static bool IsTraced(IMethodSymbol method, out bool hasResult)
    {
        hasResult = false;

        if (method.ReturnsByRef
            || method.ReturnsByRefReadonly
            || method.ReturnType is not INamedTypeSymbol { Name: "Task" or "ValueTask", Arity: 0 or 1 } returnType
            || returnType.ContainingNamespace.ToDisplayString() != "System.Threading.Tasks"
            || method.Parameters.Any(parameter => parameter.RefKind != RefKind.None || parameter.Type.IsRefLikeType)
            || (method.Name == "AddAsync" && method.ContainingType is { Name: "IRepository", Arity: 2 } && IsInArcanicRepository(method.ContainingType)))
        {
            return false;
        }

        hasResult = returnType.Arity == 1;
        return true;
    }

    private static bool IsCancellationToken(ITypeSymbol type) =>
        type is INamedTypeSymbol { Name: "CancellationToken", Arity: 0 } && type.ContainingNamespace.ToDisplayString() == "System.Threading";

    private static bool HasPointer(ITypeSymbol type) => type switch
    {
        IPointerTypeSymbol or IFunctionPointerTypeSymbol => true,
        IArrayTypeSymbol array => HasPointer(array.ElementType),
        _ => false,
    };

    // Constraints of an explicit implementation are inherited; only class or struct may be repeated, and default
    // makes T? mean a nullable T rather than Nullable<T>.
    private static string WriteConstraint(ITypeParameterSymbol typeParameter)
    {
        var constraint = typeParameter.IsReferenceType ? "class" : typeParameter.IsValueType ? "struct" : "default";
        return $" where {Escape(typeParameter.Name)} : {constraint}";
    }

    private static string WriteParameter(IParameterSymbol parameter)
    {
        var scoped = parameter.ScopedKind != ScopedKind.None ? "scoped " : string.Empty;
        var refKind = parameter.RefKind switch
        {
            RefKind.Ref => "ref ",
            RefKind.Out => "out ",
            RefKind.In => "in ",
            RefKind.RefReadOnlyParameter => "ref readonly ",
            _ => string.Empty,
        };

        return $"{scoped}{refKind}{parameter.Type.ToDisplayString(TypeFormat)} {Escape(parameter.Name)}";
    }

    private static string WriteArgument(IParameterSymbol parameter)
    {
        var refKind = parameter.RefKind switch
        {
            RefKind.Ref => "ref ",
            RefKind.Out => "out ",
            RefKind.In or RefKind.RefReadOnlyParameter => "in ",
            _ => string.Empty,
        };

        return refKind + Escape(parameter.Name);
    }

    private static string Escape(string identifier) =>
        SyntaxFacts.GetKeywordKind(identifier) != SyntaxKind.None ? "@" + identifier : identifier;

    private sealed record RepositoryContext(string TypeName, string AggregateTypeName, bool IsRead);
}
