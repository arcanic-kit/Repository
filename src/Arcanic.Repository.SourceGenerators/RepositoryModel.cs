namespace Arcanic.Repository.SourceGenerators;

/// <summary>
/// A repository class and the decorators to generate for its interfaces.
/// </summary>
/// <param name="TypeName">The class, fully qualified (<c>global::Shop.ProductRepository</c>).</param>
/// <param name="Name">The class name, for the decorators' names.</param>
/// <param name="Decorators">One decorator per repository interface the class implements.</param>
internal sealed record RepositoryModel(string TypeName, string Name, EquatableArray<DecoratorModel> Decorators);

/// <summary>
/// The decorator of one repository interface.
/// </summary>
/// <param name="InterfaceTypeName">The interface, fully qualified.</param>
/// <param name="InterfaceName">The interface name, for the decorator's name.</param>
/// <param name="Members">The decorator's members, already written: explicit implementations of every abstract member.</param>
internal sealed record DecoratorModel(string InterfaceTypeName, string InterfaceName, EquatableArray<string> Members);
