using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Arcanic.Repository.SourceGenerators;

/// <summary>
/// Writes a tracing decorator for every repository interface of the repositories in the project (the classes that
/// implement <c>IRepository&lt;,&gt;</c> or <c>IReadRepository&lt;,&gt;</c>, on Entity Framework Core, Dapper or by hand),
/// and registers them when the assembly loads.
/// </summary>
/// <remarks>
/// A decorator implements the interface explicitly and forwards every member to the repository. Its asynchronous
/// methods (a <c>Task</c> or <c>ValueTask</c> result) but <c>AddAsync</c> run inside a span and record their duration
/// through <c>RepositoryInstrumentation</c>; when nobody listens, they forward the call as it is. The registration, a
/// module initializer, hands each decorator to <c>RepositoryInstrumentation.RegisterDecorator</c>, so resolving the
/// interface from the container returns the decorated repository.
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class RepositoryDecoratorGenerator : IIncrementalGenerator
{
    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var repositories = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax { BaseList: not null },
                static (syntax, cancellationToken) => RepositoryModelFactory.Create(
                    syntax.SemanticModel.GetDeclaredSymbol((ClassDeclarationSyntax)syntax.Node, cancellationToken),
                    syntax.SemanticModel.Compilation,
                    cancellationToken))
            .Where(static model => model is not null)
            .Collect();

        // The generated code needs file-local types (C# 11), module initializers (.NET 5) and the instrumentation API.
        var canGenerate = context.CompilationProvider.Select(static (compilation, _) =>
            compilation is CSharpCompilation { LanguageVersion: >= LanguageVersion.CSharp11 }
            && compilation.GetTypeByMetadataName("System.Runtime.CompilerServices.ModuleInitializerAttribute") is not null
            && compilation.GetTypeByMetadataName("Arcanic.Repository.Diagnostics.RepositoryInstrumentation") is not null);

        context.RegisterSourceOutput(repositories.Combine(canGenerate), static (output, source) =>
        {
            var (models, enabled) = source;

            if (enabled && models.Length > 0)
            {
                output.AddSource("ArcanicRepositoryTracingDecorators.g.cs", Write(models.Select(static model => model!)));
            }
        });
    }

    internal static string Write(IEnumerable<RepositoryModel> models)
    {
        var version = typeof(RepositoryDecoratorGenerator).Assembly.GetName().Version?.ToString() ?? "0.0.0.0";
        var generatedCode = $"[global::System.CodeDom.Compiler.GeneratedCode(\"Arcanic.Repository.SourceGenerators\", \"{version}\")]";
        var registrations = new StringBuilder();
        var decorators = new StringBuilder();
        var names = new HashSet<string>(StringComparer.Ordinal);

        // A partial class is found once per declaration that has a base list.
        var repositories = models
            .GroupBy(model => model.TypeName, StringComparer.Ordinal)
            .Select(group => group.First())
            .OrderBy(model => model.TypeName, StringComparer.Ordinal);

        foreach (var repository in repositories)
        {
            foreach (var decorator in repository.Decorators)
            {
                var name = repository.Name + decorator.InterfaceName + "TracingDecorator";

                for (var suffix = 2; !names.Add(name); suffix++)
                {
                    name = repository.Name + decorator.InterfaceName + "TracingDecorator" + suffix;
                }

                registrations.Append($"""

                                {RepositoryModelFactory.Instrumentation}.RegisterDecorator(
                                    typeof({decorator.InterfaceTypeName}),
                                    typeof({repository.TypeName}),
                                    static repository => new {name}(({repository.TypeName})repository));
                    """);

                decorators.Append($$"""


                        {{generatedCode}}
                        file sealed class {{name}} : {{decorator.InterfaceTypeName}}
                        {
                            private readonly {{repository.TypeName}} _repository;

                            public {{name}}({{repository.TypeName}} repository) => _repository = repository;
                    """);

                foreach (var member in decorator.Members)
                {
                    decorators.Append("\n\n").Append(member);
                }

                decorators.Append("\n    }");
            }
        }

        return $$"""
            // <auto-generated/>
            #nullable enable
            #pragma warning disable CS0612, CS0618, CA2255

            namespace Arcanic.Repository.Generated
            {
                /// <summary>
                /// Registers the tracing decorators of the repositories of this assembly.
                /// </summary>
                {{generatedCode}}
                internal static class ArcanicRepositoryTracingDecorators
                {
                    [global::System.Runtime.CompilerServices.ModuleInitializer]
                    internal static void Register()
                    {{{registrations}}
                    }
                }{{decorators}}
            }

            """;
    }
}
