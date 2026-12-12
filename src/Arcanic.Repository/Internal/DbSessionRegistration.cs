namespace Arcanic.Repository.Internal;

/// <summary>
/// Records, in the service collection, which session <c>UseDbSession</c> registered: an application has one.
/// </summary>
/// <param name="SessionType">The registered session type.</param>
internal sealed record DbSessionRegistration(Type SessionType);
