using System;
using System.IO;
using System.Text;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

/// <summary>
/// Сохранение версий в .csproj без изменения форматирования файла
/// </summary>
public class SaveProjectVersion : Task
{
    [Required]
    public string ProjectFile { get; set; }

    [Required]
    public ITaskItem[] Fields { get; set; }

    public override bool Execute()
    {
        // У разных проектов файлы могут быть как с BOM, так и без него
        string project;
        Encoding encoding;
        using (var reader = new StreamReader(ProjectFile, new UTF8Encoding(false, true)))
        {
            project = reader.ReadToEnd();
            encoding = reader.CurrentEncoding;
        }

        // Заменяем только три значения, прочитанные MSBuild в начале сборки
        foreach (var field in Fields)
        {
            var name = field.ItemSpec;
            var oldTag = $"<{name}>{field.GetMetadata("OldValue")}</{name}>";
            var newTag = $"<{name}>{field.GetMetadata("NewValue")}</{name}>";
            var index = project.IndexOf(oldTag, StringComparison.Ordinal);

            if (index < 0 || index != project.LastIndexOf(oldTag, StringComparison.Ordinal))
            {
                Log.LogError($"Не удалось однозначно определить {name} в {ProjectFile}");
                return false;
            }

            project = project.Replace(oldTag, newTag);
        }

        // Пока другие проекты читают .csproj, файл должен оставаться целым
        var tempFile = ProjectFile + "." + Path.GetRandomFileName();
        try
        {
            File.WriteAllText(tempFile, project, encoding);
            File.Replace(tempFile, ProjectFile, null);
        }
        finally
        {
            File.Delete(tempFile);
        }

        return true;
    }
}
