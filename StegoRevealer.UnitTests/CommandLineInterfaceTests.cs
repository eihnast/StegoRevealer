using StegoRevealer.Common.ConsoleInterface;

namespace StegoRevealer.StegoCore.ModuleTests;

[TestClass]
public class CommandLineInterfaceTests
{
    [TestMethod]
    public void HandleAnalysisCommandTest()
    {
        string fileName1 = "cli_test_1.png";
        string fileName2 = "cli_test_2.png";
        string testDataDir = Path.Combine(Helper.GetAssemblyDir(), "TestData");
        string filePath1 = Path.Combine(testDataDir, fileName1);
        string filePath2 = Path.Combine(testDataDir, fileName2);
        string[] args = { "sa", filePath1, filePath2, "--chi", "--rs", "--kzha" };

        int exitCode = CommandLineParser.HandleCommand(args).GetAwaiter().GetResult();

        Assert.AreEqual(0, exitCode);
    }
}
