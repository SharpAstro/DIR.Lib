#if NETSTANDARD2_0
namespace System.Runtime.CompilerServices
{
    // Lets records and init-only members compile on netstandard2.0.
    internal static class IsExternalInit { }
}
#endif
