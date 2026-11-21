// TEST-ONLY. Compiled into every test project (test/Directory.Build.targets), not into the library.
// MessageRedaction builds about a dozen compiled regexes on first use and has a 200 ms match timeout that returns "[redacted]". On a
// loaded machine the first, JIT-cold call can exceed it, so an assertion on MessageException.Detail saw "[redacted]" at random.
// Production keeps the timeout and the fail-closed result; the tests run the filter once, before the first test, so the first call a
// test makes is warm. The result is not asserted here: it only has to run every expression once.
using System.Runtime.CompilerServices;
using TabTabGo.Messaging.Exceptions;

namespace TabTabGo.Messaging.TestWarmup;

internal static class RedactionWarmup
{
#pragma warning disable CA2255 // A module initializer is the point: it runs once per test process, before any test.
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Run()
    {
        const string sample =
            "password=hunter2 {\"token\":\"t\",\"t\\u006fken\":\"t\"} {\\\"password\\\":\\\"p\\\",\\\"x\\\":{\\\"secret\\\":1}} " +
            "Bearer abc.def Authorization: Basic dXNlcjpwYXNz Basic dXNlcjpwYXNzd29yZA== SG.abcdefghij.klmnopqrstu " +
            "ExponentPushToken[abc] bob@example.org +971 50 123 4567 HTTP/1.1 500 8.0.400";

        for (var i = 0; i < 3; i++)
        {
            _ = new MessageException(sample).Detail;
        }
    }
}
