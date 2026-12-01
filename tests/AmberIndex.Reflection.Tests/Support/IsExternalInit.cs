// The compiler-required type for init accessors and records on net48, which lacks it.
#if !NET
namespace System.Runtime.CompilerServices;

internal static class IsExternalInit
{
}
#endif
