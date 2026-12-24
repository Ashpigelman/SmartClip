namespace SmartClip;

internal static class Program
{
    private const string SingleInstanceMutexName = @"Local\SmartClip_SingleInstance_Mutex_v1";

    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            // Another instance is already running
            return;
        }

        bool startMinimized = args.Any(a =>
            string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));

        ApplicationConfiguration.Initialize();
        Application.Run(new SmartClipAppContext(startMinimized));
    }
}
