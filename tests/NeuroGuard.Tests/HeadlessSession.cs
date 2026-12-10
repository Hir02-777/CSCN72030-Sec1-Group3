using Avalonia.Headless;

namespace NeuroGuard.Tests;

/// <summary>
/// The one headless Avalonia session for the whole test run. Avalonia's platform and Application.Current are
/// process-wide, so every UI test class shares this session instead of starting and disposing its own.
/// </summary>
[TestClass]
public class HeadlessSession
{
    public static HeadlessUnitTestSession Current { get; private set; } = null!;

    [AssemblyInitialize]
    public static void Start(TestContext _) => Current = HeadlessUnitTestSession.StartNew(typeof(ModeSelectorViewTests));

    [AssemblyCleanup]
    public static void Stop() => Current.Dispose();
}
