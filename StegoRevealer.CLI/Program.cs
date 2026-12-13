using StegoRevealer.Common;
using StegoRevealer.Common.ConsoleInterface;

namespace StegoRevealer.CLI;

public static class Program
{
    public static void Main(string[] args)
    {
        CommonLogger.LogInfo($"Started with command line args: {string.Join(", ", args)}");
        Environment.ExitCode = CommandLineParser.HandleCommand(args).GetAwaiter().GetResult();
    }
}
