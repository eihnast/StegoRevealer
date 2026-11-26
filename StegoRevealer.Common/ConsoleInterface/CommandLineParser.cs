using StegoRevealer.Common.ConsoleInterface.Processors;
using System.CommandLine;
using System.CommandLine.Parsing;

namespace StegoRevealer.Common.ConsoleInterface;

public static class CommandLineParser
{
    public static async Task<int> HandleCommand(string[] args)
    {
        var rootCommand = new RootCommand("Stego Revealer");

        var saCommand = new Command("sa", "Стегоанализ");
        rootCommand.Subcommands.Add(saCommand);

        var filenamesArgument = new Argument<string[]>(name: "filenames") { Description = "Пути к анализируемым изображениям", Arity = ArgumentArity.OneOrMore };
        saCommand.Arguments.Add(filenamesArgument);

        var chiMethodOption = new Option<bool>(name: "--chi") { Description = "Выполнить стегоанализ методом оценки по критерию Хи-квадрат", DefaultValueFactory = res => false, Arity = ArgumentArity.Zero };
        chiMethodOption.Aliases.Add("-c");
        saCommand.Options.Add(chiMethodOption);
        var rsMethodOption = new Option<bool>(name: "--rs") { Description = "Выполнить стегоанализ методом Regular-Singular", DefaultValueFactory = res => false, Arity = ArgumentArity.Zero };
        rsMethodOption.Aliases.Add("-r");
        saCommand.Options.Add(rsMethodOption);
        var kzhaMethodOption = new Option<bool>(name: "--kzha") { Description = "Выполнить стегоанализ реверсивным методом анализа скрытия по Коха-Жао", DefaultValueFactory = res => false, Arity = ArgumentArity.Zero };
        kzhaMethodOption.Aliases.Add("-k");
        saCommand.Options.Add(kzhaMethodOption);
        var allMethodsOption = new Option<bool>(name: "--all") { Description = "Выполнить Хи-квадрат, RS, анализ Коха-Жао, расчёт статистик и комплексную оценку (также по умолчанию)", Arity = ArgumentArity.Zero };
        saCommand.Options.Add(allMethodsOption);

        saCommand.SetAction((parseResult, cancellationToken) =>
        {
            // Параметры выбора метода являются флагами. Без проверки библиотека
            // разбирает, например, --rs=false как включённый --rs и отдельный путь false.
            foreach (string argument in args)
            {
                if (argument == "--")
                    break;
                if (!argument.StartsWith('-'))
                    continue;
                int separator = argument.AsSpan().IndexOfAny('=', ':');
                if (separator > 0)
                {
                    Console.Error.WriteLine($"Флаг '{argument[..separator]}' указывается без значения.");
                    return Task.FromResult(1);
                }
            }

            // Вариативный список путей иначе принимает опечатку в опции за имя файла.
            // После -- имена с дефисом считаются путями.
            foreach (var token in parseResult.Tokens)
            {
                if (token.Type == TokenType.DoubleDash)
                    break;
                if (token.Type == TokenType.Argument && token.Value.Length > 1 && token.Value[0] == '-')
                {
                    Console.Error.WriteLine($"Неизвестная опция '{token.Value}'. Допустимые опции: sa --help.");
                    return Task.FromResult(1);
                }
            }

            return ExecuteSaCommandAsync(parseResult.GetRequiredValue(filenamesArgument), parseResult.GetValue(chiMethodOption),
                parseResult.GetValue(rsMethodOption), parseResult.GetValue(kzhaMethodOption), parseResult.GetValue(allMethodsOption),
                cancellationToken);
        });

        try
        {
            var parseResult = rootCommand.Parse(args);
            return await parseResult.InvokeAsync(new InvocationConfiguration { EnableDefaultExceptionHandler = false });
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Стегоанализ отменён.");
            return 130;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("При выполнении команды возникла ошибка: " + ex.Message);
            CommonLogger.LogError(ex.ToString());
            return 1;
        }

    }

    private static async Task<int> ExecuteSaCommandAsync(string[] filenames, bool chiMethodOptionValue, bool rsMethodOptionValue,
        bool kzhaMethodOptionValue, bool allMethodsOptionValue, CancellationToken cancellationToken)
    {
        if (!chiMethodOptionValue && !rsMethodOptionValue && !kzhaMethodOptionValue && !allMethodsOptionValue)
            allMethodsOptionValue = true;

        CommonLogger.LogInfo("Starting steganalysis");
        int exitCode = 0;
        foreach (string filename in filenames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var processor = new SteganalysisProcessor(filename, chiMethodOptionValue, rsMethodOptionValue,
                kzhaMethodOptionValue, allMethodsOptionValue);
            try
            {
                if (!await processor.ExecuteAsync(cancellationToken))
                    exitCode = 1;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Console.Error.WriteLine($"Не удалось проанализировать '{filename}'. {ex.Message}");
                CommonLogger.LogError(ex.ToString());
                exitCode = 1;
            }
        }

        CommonLogger.LogInfo("Ending steganalysis");
        return exitCode;
    }
}
