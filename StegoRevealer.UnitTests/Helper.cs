namespace StegoRevealer.StegoCore.ModuleTests;

public static class Helper
{
    public static string GetAssemblyDir() =>
        Path.GetDirectoryName(typeof(Helper).Assembly.Location)
        ?? throw new InvalidOperationException("Не удалось определить каталог сборки тестов.");
}
