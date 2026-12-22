using System.Text.Json;

namespace OrangePdc;

// Optional instrumentation: one JSON line per actual application event.
// Off for normal CLI/benchmark runs; the browser launcher explicitly enables it.
static class DemoEvents
{
    static readonly bool Enabled = Environment.GetEnvironmentVariable("PDC_LIVE_EVENTS") == "1";
    static readonly object OutputLock = new();

    public static void Emit(Func<object> makeEvent)
    {
        if (!Enabled) return;
        var line = "PDC_EVENT " + JsonSerializer.Serialize(makeEvent());
        lock (OutputLock)
        {
            Console.WriteLine(line);
            Console.Out.Flush();
        }
    }
}
