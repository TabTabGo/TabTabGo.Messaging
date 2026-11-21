// TEST-ONLY. Compiled into every test project (test/Directory.Build.targets), not into the library.
// MessageRedaction builds about a dozen compiled regexes on first use and has a 200 ms match timeout that returns "[redacted]". On a
// loaded machine the first, JIT-cold call can exceed it, so an assertion on MessageException.Detail saw "[redacted]" at random.
// Production keeps the timeout and the fail-closed result; the tests run the filter once, as soon as TabTabGo.Messaging is loaded, so
// the first call a test makes is warm. The result is not asserted: the filter only has to run every expression once.
// It warms at once when the library is already loaded, and otherwise waits for the assembly load instead of touching the library in the module initializer: a coverage collector that rewrites the
// assembly when the test session starts (coverlet.MTP) would otherwise find it already loaded and record no coverage for it.
using System.Runtime.CompilerServices;

namespace TabTabGo.Messaging.TestWarmup;

internal static class RedactionWarmup
{
    private const string LibraryName = "TabTabGo.Messaging";
    private static int _started;

#pragma warning disable CA2255 // A module initializer is the point: it runs once per test process, before any test.
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Register()
    {
        AppDomain.CurrentDomain.AssemblyLoad += (_, args) => WarmOnce(args.LoadedAssembly);

        // A runner that loads the library before this initializer runs (xUnit 2 on VSTest) never raises the event for it, so warm now.
        foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies())
        {
            WarmOnce(loaded);
        }
    }

    private static void WarmOnce(System.Reflection.Assembly assembly)
    {
        if (assembly.GetName().Name == LibraryName && Interlocked.Exchange(ref _started, 1) == 0)
        {
            Warm();
        }
    }

    // Not inlined, so the library type is resolved only when this method runs, after the assembly has loaded.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Warm()
    {
        const string sample =
            "password=hunter2 {\"token\":\"t\",\"t\\u006fken\":\"t\"} {\\\"password\\\":\\\"p\\\",\\\"x\\\":{\\\"secret\\\":1}} " +
            "Bearer abc.def Authorization: Basic dXNlcjpwYXNz Basic dXNlcjpwYXNzd29yZA== SG.abcdefghij.klmnopqrstu " +
            "ExponentPushToken[abc] bob@example.org +971 50 123 4567 HTTP/1.1 500 8.0.400 " +
            "Authorization: Foo invalid abc123 Authorization: Token x1, Digest r=\"y\" {\"Authorization\":\"Token x\"} ?a=1%26sig%3Dx " +
            "<add key=\"ApiKey\" value=\"x\"/> <ns:Password Type=\"t\">p</ns:Password> <Password><![CDATA[p]]></Password> " +
            "<setting name=\"client_secret\"><value>v</value></setting> <entry k=\"password\" v=\"x\"/> 10.0.5.12 12/34/56/78 SG.abcdefgh";

        // A call that hits the timeout returns "[redacted]" and leaves later expressions cold, so repeat until one completes.
        for (var i = 0; i < 20; i++)
        {
            if (new TabTabGo.Messaging.Exceptions.MessageException(sample).Detail != "[redacted]")
            {
                return;
            }
        }
    }
}
