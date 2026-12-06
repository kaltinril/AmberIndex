using System;
using System.Threading.Tasks;
using Avalonia.Headless;
using Xunit;

namespace AmberIndex.Editor.Tests.Support;

/// <summary>
/// Runs a test on Avalonia's headless UI thread with a new App (the session's default per-test isolation). This is what
/// Avalonia.Headless.XUnit's [AvaloniaFact] does, called directly: that package is built against xunit.v3 3.2 and fails
/// test discovery under the repository's xunit.v3 4 (a MissingMethodException in TestIntrospectionHelper).
/// </summary>
internal static class Headless
{
    private static HeadlessUnitTestSession Session => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(Headless).Assembly);

    public static Task Run(Action test) => Session.Dispatch(test, TestContext.Current.CancellationToken);

    public static Task Run(Func<Task> test) => Session.Dispatch(
        async () =>
        {
            await test();
            return true;
        },
        TestContext.Current.CancellationToken);
}
