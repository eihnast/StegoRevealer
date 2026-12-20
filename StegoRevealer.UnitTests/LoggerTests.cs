using StegoRevealer.Common;
using System.Text.RegularExpressions;

namespace StegoRevealer.StegoCore.ModuleTests;

[TestClass]
public class LoggerTests
{
    [TestMethod]
    public void SeparateLogsInCommonDirectoryTest()
    {
        string logsDir = Path.Combine(Path.GetTempPath(), "StegoRevealer");
        Assert.AreEqual(logsDir, Tools.GetOrCreateLogsDirPath());

        var firstLogger = new Common.Logger(fileSuffix: "API");
        var secondLogger = new Common.Logger(fileSuffix: "API");
        string firstPath = Path.Combine(logsDir, firstLogger.LogName);
        string secondPath = Path.Combine(logsDir, secondLogger.LogName);

        try
        {
            using (firstLogger)
            using (secondLogger)
            {
                Assert.IsTrue(firstLogger.CanLog && secondLogger.CanLog);
                Assert.AreNotEqual(firstPath, secondPath);
                var namePattern = new Regex(@"^sr_log_API_\d{8}_\d{2}(-\d{2}){5}\.log$");
                StringAssert.Matches(firstLogger.LogName, namePattern);
                StringAssert.Matches(secondLogger.LogName, namePattern);

                firstLogger.Log("First", Constants.LogMessageType.Info);
                secondLogger.Log("Second", Constants.LogMessageType.Info);
            }

            StringAssert.EndsWith(File.ReadLines(firstPath).Single(), "First");
            StringAssert.EndsWith(File.ReadLines(secondPath).Single(), "Second");
        }
        finally
        {
            if (File.Exists(firstPath))
                File.Delete(firstPath);
            if (File.Exists(secondPath))
                File.Delete(secondPath);
        }
    }
}
