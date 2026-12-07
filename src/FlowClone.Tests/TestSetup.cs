using System.Runtime.CompilerServices;
using FlowClone.Diagnostics;

namespace FlowClone.Tests;

internal static class TestSetup
{
    [ModuleInitializer]
    internal static void Initialize() => SafeLog.Enabled = false;
}
