// SHARED FILE: byte-identical on the v8, v10 and v11 lines (next to RedactionParityTests.cs).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using TabTabGo.Messaging.Exceptions;

namespace TabTabGo.Messaging.Tests;

/// <summary>
/// The filter must give the same answer under every culture, also when its expressions were first built under that culture: the Turkish and Azeri upper-case I
/// does not match a case-insensitive i unless the expression is culture-invariant. A second copy of TabTabGo.Messaging is loaded into its own load context, so its
/// static constructor (which builds and warms every expression) runs for the first time on a thread whose culture is already set.
/// </summary>
public class RedactionCultureTests
{
    private sealed class IsolatedRedactor : AssemblyLoadContext
    {
        private readonly ConstructorInfo _constructor;
        private readonly PropertyInfo _detail;

        public IsolatedRedactor(string path)
            : base(isCollectible: true)
        {
            var type = LoadFromAssemblyPath(path).GetType("TabTabGo.Messaging.Exceptions.MessageException")!;
            _constructor = type.GetConstructor(new[] { typeof(string), typeof(string) })!;
            _detail = type.GetProperty("Detail")!;
        }

        public string Redact(string text) => (string)_detail.GetValue(_constructor.Invoke(new object[] { text, string.Empty }))!;
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("az-Latn-AZ")]
    [InlineData("ar-SA")]
    public void Redact_GivesTheSameAnswerUnderEveryCulture_AlsoWhenTheExpressionsAreBuiltUnderIt(string cultureName)
    {
        var inputs = RedactionParityTests.AllCases.Select(c => c.Input).Concat(RedactionFuzzTests.SampleInputs()).ToList();
        var original = CultureInfo.CurrentCulture;
        var originalUi = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
            var expected = inputs.Select(MessageRedaction.Redact).ToList();
            for (var i = 0; i < RedactionParityTests.AllCases.Length; i++)
            {
                Assert.Equal(RedactionParityTests.AllCases[i].Expected, expected[i]);
            }

            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(cultureName);
            var isolated = new IsolatedRedactor(typeof(MessageException).Assembly.Location);
            try
            {
                var different = new List<string>();
                for (var i = 0; i < inputs.Count; i++)
                {
                    var actual = isolated.Redact(inputs[i]);
                    if (actual != expected[i])
                    {
                        different.Add(inputs[i] + "   =>   " + actual + "   (expected " + expected[i] + ")");
                    }
                }

                Assert.True(different.Count == 0, $"{different.Count} of {inputs.Count} differ under {cultureName}:\n" + string.Join("\n", different.Take(15)));
            }
            finally
            {
                isolated.Unload();
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
            CultureInfo.CurrentUICulture = originalUi;
        }
    }
}
