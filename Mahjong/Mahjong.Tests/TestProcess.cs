using System.Diagnostics;

static class TestProcess
{
    public static void Stop(Process host)
    {
#if NETFRAMEWORK
        // Closing the host also closes its kill-on-close jobs for the four seats.
        host.Kill();
#else
        host.Kill(entireProcessTree: true);
#endif
    }
}
